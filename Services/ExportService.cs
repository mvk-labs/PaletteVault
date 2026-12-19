using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PaletteVault.Models;
using Microsoft.Win32;

namespace PaletteVault.Services;

public static class ExportService
{
    private static readonly Regex PalettePngRegex = new(
        @"^[0-9A-F]{6}-[0-9A-F]{6}-[0-9A-F]{6}-[0-9A-F]{6}\.png$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static RenderTargetBitmap RenderPaletteBitmap(string code)
    {
        var colors = Enumerable.Range(0, 4)
            .Select(i => code.Substring(i * 6, 6).ToUpperInvariant())
            .ToArray();

        const int width = 800;
        const int height = 940;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));

            var frameRect = new Rect(48, 48, width - 96, 720);
            var clip = new RectangleGeometry(frameRect, 32, 32);
            dc.PushClip(clip);

            double[] ratios = { 0.34, 0.27, 0.21, 0.18 };
            double y = frameRect.Top;
            for (int i = 0; i < 4; i++)
            {
                double bandH = i == 3 ? (frameRect.Bottom - y) : frameRect.Height * ratios[i];
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + colors[i]));
                dc.DrawRectangle(brush, null, new Rect(frameRect.Left, y, frameRect.Width, bandH + 1));
                y += bandH;
            }
            dc.Pop();

            dc.DrawRoundedRectangle(
                null,
                new Pen(new SolidColorBrush(Color.FromRgb(230, 232, 236)), 2),
                frameRect, 32, 32);

            var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            double startX = 48;
            double colW = (width - 96) / 4.0;
            for (int i = 0; i < 4; i++)
            {
                var dotBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + colors[i]));
                double cx = startX + i * colW + colW / 2.0;
                dc.DrawEllipse(dotBrush, new Pen(new SolidColorBrush(Color.FromRgb(220, 224, 230)), 1.5), new Point(cx, 822), 18, 18);

                var ft = new FormattedText(
                    "#" + colors[i],
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    22,
                    new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    1.0);
                dc.DrawText(ft, new Point(cx - ft.Width / 2.0, 854));
            }

            var footerFt = new FormattedText(
                "PaletteVault",
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                15,
                new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                1.0);
            dc.DrawText(footerFt, new Point((width - footerFt.Width) / 2.0, 902));
        }

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        return rtb;
    }

    private static void SaveBitmapAsPng(RenderTargetBitmap rtb, string filePath)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        RetryIo(() =>
        {
            var tmp = filePath + ".tmp";
            using (var fs = File.Create(tmp))
            {
                encoder.Save(fs);
            }
            File.Move(tmp, filePath, overwrite: true);
        });
    }

    internal static void RetryIo(Action action, int maxAttempts = 3)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (IOException) when (attempt < maxAttempts)
            {
                Thread.Sleep(60 * attempt);
            }
        }
    }

    public static void RenderPalettePngToFile(string code, string filePath)
    {
        void RenderCore()
        {
            var rtb = RenderPaletteBitmap(code);
            SaveBitmapAsPng(rtb, filePath);
        }

        if (Application.Current?.Dispatcher is { } disp)
        {
            if (disp.CheckAccess()) RenderCore();
            else disp.Invoke(RenderCore);
            return;
        }

        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            RenderCore();
            return;
        }

        Exception? threadEx = null;
        var staThread = new Thread(() =>
        {
            try { RenderCore(); }
            catch (Exception ex) { threadEx = ex; }
        });
        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        staThread.Join();
        if (threadEx is not null) throw threadEx;
    }

    public static (int Folders, int Palettes) SyncLibraryToDirectory(
        LocalLibraryStore library,
        string rootDir,
        bool cleanRemovedFolders = true)
    {
        Directory.CreateDirectory(rootDir);
        const string singlePalettesDirName = "Tek Tek Paletler";
        var singlePalettesRoot = Path.Combine(rootDir, singlePalettesDirName);
        Directory.CreateDirectory(singlePalettesRoot);

        // Remove any legacy root-level palette PNGs or old "Klasörler" container from rootDir
        foreach (var rootPng in Directory.GetFiles(rootDir, "*.png"))
        {
            if (PalettePngRegex.IsMatch(Path.GetFileName(rootPng)))
            {
                try { File.Delete(rootPng); } catch { }
            }
        }
        var legacyContainer = Path.Combine(rootDir, "Klasörler");
        if (Directory.Exists(legacyContainer))
        {
            CleanupObsoleteSubfolders(legacyContainer, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            if (Directory.GetFileSystemEntries(legacyContainer).Length == 0)
            {
                try { Directory.Delete(legacyContainer, recursive: false); } catch { }
            }
        }

        // 1. Sync category folders directly inside rootDir (e.g. rootDir\Mavi vb\, rootDir\Genel\)
        var allFolders = library.Folders
            .Concat(library.SavedPalettes.Select(p => p.Folder))
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var activeFolderDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            singlePalettesDirName
        };
        var activeSinglePaletteDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int totalPalettes = 0;

        foreach (var folderName in allFolders)
        {
            var baseSafe = SanitizeName(folderName);
            var safeFolder = baseSafe;
            int suffix = 2;
            while (activeFolderDirs.Contains(safeFolder))
            {
                safeFolder = $"{baseSafe}_{suffix++}";
            }
            var folderPath = Path.Combine(rootDir, safeFolder);
            activeFolderDirs.Add(safeFolder);
            Directory.CreateDirectory(folderPath);

            var items = library.SavedPalettes
                .Where(p => string.Equals(p.Folder, folderName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var expectedPngs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            sb.AppendLine($"Klasör: {folderName}");
            sb.AppendLine($"Palet Sayısı: {items.Count}");
            sb.AppendLine(new string('-', 56));
            sb.AppendLine();

            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var code = StorageService.NormalizeCode(item.Code);
                if (code.Length != 24) continue;

                var colors = Enumerable.Range(0, 4)
                    .Select(k => code.Substring(k * 6, 6).ToUpperInvariant())
                    .ToArray();

                var pngName = $"{colors[0]}-{colors[1]}-{colors[2]}-{colors[3]}.png";
                var folderPngPath = Path.Combine(folderPath, pngName);
                expectedPngs.Add(pngName);

                if (!File.Exists(folderPngPath))
                {
                    RenderPalettePngToFile(code, folderPngPath);
                }
                totalPalettes++;

                sb.AppendLine($"[{i + 1}] #{colors[0]}  #{colors[1]}  #{colors[2]}  #{colors[3]}");
                sb.AppendLine($"    Dosya : {pngName}");
                sb.AppendLine($"    Link  : https://colorhunt.co/palette/{code}");
                if (!string.IsNullOrWhiteSpace(item.Note))
                    sb.AppendLine($"    Not   : {item.Note}");
                sb.AppendLine();

                // 2. Create individual folder for each PNG/palette inside rootDir\Tek Tek Paletler\
                var singleDirName = BuildPaletteFolderName(safeFolder, colors, item.Note);
                var uniqueSingleName = singleDirName;
                int sSuffix = 2;
                while (activeSinglePaletteDirs.Contains(uniqueSingleName))
                {
                    uniqueSingleName = $"{singleDirName}_{sSuffix++}";
                }
                activeSinglePaletteDirs.Add(uniqueSingleName);

                var singlePath = Path.Combine(singlePalettesRoot, uniqueSingleName);
                Directory.CreateDirectory(singlePath);

                var singlePngPath = Path.Combine(singlePath, pngName);
                if (!File.Exists(singlePngPath))
                {
                    RetryIo(() => File.Copy(folderPngPath, singlePngPath, overwrite: true));
                }

                // Remove any mismatched managed PNG inside singlePath
                foreach (var oldPng in Directory.GetFiles(singlePath, "*.png"))
                {
                    var fn = Path.GetFileName(oldPng);
                    if (PalettePngRegex.IsMatch(fn) && !string.Equals(fn, pngName, StringComparison.OrdinalIgnoreCase))
                    {
                        SafeDeleteFile(oldPng);
                    }
                }

                var singleTxt = BuildSinglePaletteTxt(folderName, code, colors, pngName, item.Note);
                var singleTxtPath = Path.Combine(singlePath, "renk-kodlari.txt");
                if (!File.Exists(singleTxtPath) || File.ReadAllText(singleTxtPath, Encoding.UTF8) != singleTxt)
                {
                    RetryIo(() => File.WriteAllText(singleTxtPath, singleTxt, Encoding.UTF8));
                }
            }

            // Remove only managed palette PNGs that were removed/moved out of this category folder
            foreach (var existingFile in Directory.GetFiles(folderPath, "*.png"))
            {
                var fileName = Path.GetFileName(existingFile);
                if (PalettePngRegex.IsMatch(fileName) && !expectedPngs.Contains(fileName))
                {
                    SafeDeleteFile(existingFile);
                }
            }

            var txtPath = Path.Combine(folderPath, "renk-kodlari.txt");
            var newTxt = sb.ToString();
            if (!File.Exists(txtPath) || File.ReadAllText(txtPath, Encoding.UTF8) != newTxt)
            {
                RetryIo(() => File.WriteAllText(txtPath, newTxt, Encoding.UTF8));
            }
        }

        if (cleanRemovedFolders)
        {
            CleanupObsoleteSubfolders(rootDir, activeFolderDirs);
            CleanupObsoleteSubfolders(singlePalettesRoot, activeSinglePaletteDirs);
        }

        return (allFolders.Count, totalPalettes);
    }

    private static string BuildPaletteFolderName(string safeCategory, string[] colors, string note)
    {
        var colorNames = colors.Select(GetTurkishColorName).Distinct().Take(2);
        var colorDesc = string.Join("-", colorNames);
        var hexPart = string.Join("-", colors);

        var notePart = "";
        if (!string.IsNullOrWhiteSpace(note))
        {
            var cleanNote = SanitizeName(note);
            if (cleanNote.Length > 22) cleanNote = cleanNote[..22].TrimEnd('.', ' ', '-');
            if (!string.IsNullOrWhiteSpace(cleanNote)) notePart = $" {cleanNote} -";
        }

        return SanitizeName($"[{safeCategory}]{notePart} {colorDesc} ({hexPart})");
    }

    private static string BuildSinglePaletteTxt(string folderName, string code, string[] colors, string pngName, string note)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Klasör    : {folderName}");
        sb.AppendLine($"Renkler   : {string.Join(", ", colors.Select(GetTurkishColorName))}");
        if (!string.IsNullOrWhiteSpace(note))
            sb.AppendLine($"Not       : {note}");
        sb.AppendLine($"Dosya     : {pngName}");
        sb.AppendLine($"Link      : https://colorhunt.co/palette/{code}");
        sb.AppendLine(new string('-', 56));
        sb.AppendLine("HEX & RGB:");
        for (int i = 0; i < 4; i++)
        {
            var (r, g, b) = ParseRgb(colors[i]);
            sb.AppendLine($"  {i + 1}. #{colors[i]}   rgb({r}, {g}, {b})   [{GetTurkishColorName(colors[i])}]");
        }
        sb.AppendLine();
        sb.AppendLine("CSS Değişkenleri:");
        sb.AppendLine(":root {");
        for (int i = 0; i < 4; i++)
            sb.AppendLine($"  --color-{i + 1}: #{colors[i].ToLowerInvariant()};");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static (int R, int G, int B) ParseRgb(string hex6)
    {
        int r = Convert.ToInt32(hex6[..2], 16);
        int g = Convert.ToInt32(hex6.Substring(2, 2), 16);
        int b = Convert.ToInt32(hex6.Substring(4, 2), 16);
        return (r, g, b);
    }

    private static string GetTurkishColorName(string hex6)
    {
        var (rInt, gInt, bInt) = ParseRgb(hex6);
        double r = rInt / 255.0, g = gInt / 255.0, b = bInt / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2.0;
        double d = max - min;
        double s = d == 0 ? 0 : d / (1.0 - Math.Abs(2.0 * l - 1.0));

        if (s < 0.14)
        {
            if (l < 0.16) return "Siyah";
            if (l < 0.36) return "Koyu Gri";
            if (l < 0.72) return "Gri";
            if (l < 0.90) return "Açık Gri";
            return "Beyaz";
        }

        double h = 0;
        if (d > 0)
        {
            if (max == r) h = 60.0 * (((g - b) / d) % 6.0);
            else if (max == g) h = 60.0 * (((b - r) / d) + 2.0);
            else h = 60.0 * (((r - g) / d) + 4.0);
            if (h < 0) h += 360.0;
        }

        if (h < 15 || h >= 345) return l < 0.35 ? "Bordo" : l > 0.74 ? "Açık Pembe" : "Kırmızı";
        if (h < 38) return s < 0.48 && l < 0.52 ? "Kahverengi" : l > 0.75 ? "Şeftali" : "Turuncu";
        if (h < 64) return l > 0.80 ? "Krem" : l < 0.45 ? "Hardal" : "Sarı";
        if (h < 155) return l < 0.32 ? "Koyu Yeşil" : l > 0.72 ? "Nane Yeşili" : "Yeşil";
        if (h < 195) return l < 0.35 ? "Koyu Turkuaz" : "Turkuaz";
        if (h < 245) return l < 0.25 ? "Lacivert" : l > 0.74 ? "Açık Mavi" : "Mavi";
        if (h < 290) return l < 0.32 ? "Koyu Mor" : l > 0.74 ? "Lavanta" : "Mor";
        return l < 0.38 ? "Mürdüm" : "Pembe";
    }

    private static void SafeDeleteFile(string filePath)
    {
        try
        {
            RetryIo(() =>
            {
                if (!File.Exists(filePath)) return;
                var attrs = File.GetAttributes(filePath);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(filePath, attrs & ~FileAttributes.ReadOnly);
                File.Delete(filePath);
            });
        }
        catch { }
    }

    private static void SafeDeleteDirectory(string dirPath)
    {
        try
        {
            RetryIo(() =>
            {
                if (!Directory.Exists(dirPath)) return;
                var attrs = File.GetAttributes(dirPath);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(dirPath, attrs & ~FileAttributes.ReadOnly);
                Directory.Delete(dirPath, recursive: false);
            });
        }
        catch { }
    }

    private static void CleanupObsoleteSubfolders(string parentDir, HashSet<string> keepNames)
    {
        if (!Directory.Exists(parentDir)) return;

        foreach (var subDir in Directory.GetDirectories(parentDir))
        {
            var dirName = Path.GetFileName(subDir);
            if (keepNames.Contains(dirName)) continue;

            if (Directory.GetFileSystemEntries(subDir).Length == 0)
            {
                SafeDeleteDirectory(subDir);
                continue;
            }

            var txtFile = Path.Combine(subDir, "renk-kodlari.txt");
            if (!File.Exists(txtFile)) continue;

            SafeDeleteFile(txtFile);
            foreach (var png in Directory.GetFiles(subDir, "*.png"))
            {
                if (PalettePngRegex.IsMatch(Path.GetFileName(png)))
                {
                    SafeDeleteFile(png);
                }
            }

            if (Directory.GetFileSystemEntries(subDir).Length == 0)
            {
                SafeDeleteDirectory(subDir);
            }
        }
    }

    public static (bool Ok, string Message) ExportPalettePng(string code)
    {
        code = StorageService.NormalizeCode(code);
        if (code.Length != 24)
            return (false, "Geçersiz palet kodu.");

        var dlg = new SaveFileDialog
        {
            Title = "Paleti PNG Olarak Kaydet",
            Filter = "PNG Görsel (*.png)|*.png",
            FileName = $"PaletteVault-{code[..12]}.png"
        };

        if (dlg.ShowDialog() != true)
            return (false, "İptal edildi.");

        RenderPalettePngToFile(code, dlg.FileName);
        return (true, $"PNG kaydedildi: {Path.GetFileName(dlg.FileName)}");
    }

    public static (bool Ok, string Message) ExportFoldersToPc(LocalLibraryStore library, string backupJson)
    {
        if (library.SavedPalettes.Count == 0)
            return (false, "Dışa aktarılacak kayıtlı palet bulunamadı.");

        var dlg = new OpenFolderDialog
        {
            Title = "Klasörlerin Kaydedileceği Konumu Seçin"
        };

        if (dlg.ShowDialog() != true || string.IsNullOrWhiteSpace(dlg.FolderName))
            return (false, "İptal edildi.");

        var exportRoot = Path.Combine(dlg.FolderName, "PaletteVault-Paletlerim");
        var (exportedFolders, exportedPalettes) = SyncLibraryToDirectory(library, exportRoot, cleanRemovedFolders: false);
        File.WriteAllText(Path.Combine(exportRoot, "PaletteVault-Yedek.json"), backupJson, Encoding.UTF8);

        OpenFolderInExplorer(exportRoot);
        return (true, $"{exportedFolders} klasör ve {exportedPalettes} palet '{exportRoot}' konumuna kaydedildi.");
    }

    public static void OpenFolderInExplorer(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch { }
    }

    public static string? PickFolderPath(string title)
    {
        var dlg = new OpenFolderDialog
        {
            Title = title
        };
        return dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName)
            ? dlg.FolderName
            : null;
    }

    public static (bool Ok, string Message) ExportJsonBackup(string defaultFileName, string jsonContent)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Klasör ve Palet Yedeğini Kaydet",
            Filter = "JSON Dosyası (*.json)|*.json",
            FileName = defaultFileName
        };

        if (dlg.ShowDialog() != true)
            return (false, "İptal edildi.");

        File.WriteAllText(dlg.FileName, jsonContent, Encoding.UTF8);
        return (true, $"Yedek kaydedildi: {Path.GetFileName(dlg.FileName)}");
    }

    public static (bool Ok, string Content) PickBackupJsonFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "PaletteVault Yedek Dosyasını Seçin",
            Filter = "JSON Dosyası (*.json)|*.json"
        };

        if (dlg.ShowDialog() != true)
            return (false, "");

        return (true, File.ReadAllText(dlg.FileName, Encoding.UTF8));
    }

    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static string SanitizeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray())
            .Trim()
            .TrimEnd('.', ' ');

        if (string.IsNullOrWhiteSpace(clean))
            return "Klasor";

        if (ReservedWindowsNames.Contains(clean))
            clean += "_";

        return clean;
    }
}
