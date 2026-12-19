using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using PaletteVault.Services;
using Microsoft.Web.WebView2.Core;

namespace PaletteVault;

public partial class MainWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int WmAppCommand = 0x0319;
    private const int WmXButtonUp = 0x020C;
    private const int AppCommandBrowserBackward = 1;
    private const int AppCommandBrowserForward = 2;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly StorageService _storage = new();
    private readonly PaletteFeedService _api = new();

    public MainWindow()
    {
        InitializeComponent();
        var lib = _storage.GetLibrary();
        ApplyWindowTheme(lib.Theme == "dark");
        SourceInitialized += (_, _) =>
        {
            ApplyWindowTheme(_storage.GetLibrary().Theme == "dark");
            var hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        };
        PreviewMouseUp += OnPreviewMouseUp;
        Loaded += OnLoaded;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmAppCommand)
        {
            int cmd = (int)(((long)lParam >> 16) & 0x0FFF);
            if (cmd == AppCommandBrowserBackward)
            {
                SendNavCommand("back");
                handled = true;
            }
            else if (cmd == AppCommandBrowserForward)
            {
                SendNavCommand("forward");
                handled = true;
            }
        }
        else if (msg == WmXButtonUp)
        {
            int btn = (int)(((long)wParam >> 16) & 0xFFFF);
            if (btn == 1)
            {
                SendNavCommand("back");
                handled = true;
            }
            else if (btn == 2)
            {
                SendNavCommand("forward");
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void OnPreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1)
        {
            SendNavCommand("back");
            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.XButton2)
        {
            SendNavCommand("forward");
            e.Handled = true;
        }
    }

    private void SendNavCommand(string direction)
    {
        Dispatcher.Invoke(() =>
        {
            if (WebView.CoreWebView2 is null) return;
            var json = JsonSerializer.Serialize(new { type = "nav", direction }, JsonOptions);
            WebView.CoreWebView2.PostWebMessageAsJson(json);
        });
    }

    private void ApplyWindowTheme(bool isDark)
    {
        Dispatcher.Invoke(() =>
        {
            Background = new SolidColorBrush(isDark ? Color.FromRgb(20, 20, 22) : Colors.White);
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int val = isDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref val, sizeof(int));
            }
        });
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var wvDataDir = Path.Combine(_storage.CacheDirectory, "WebView2");
            Directory.CreateDirectory(wvDataDir);
            var env = await CoreWebView2Environment.CreateAsync(null, wvDataDir);
            await WebView.EnsureCoreWebView2Async(env);

            WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            WebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            WebView.CoreWebView2.Settings.AreDevToolsEnabled = true;

            PreviewKeyDown += (_, args) =>
            {
                bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
                var key = args.Key == Key.System ? args.SystemKey : args.Key;
                if (key == Key.BrowserBack || (alt && key == Key.Left))
                {
                    SendNavCommand("back");
                    args.Handled = true;
                }
                else if (key == Key.BrowserForward || (alt && key == Key.Right))
                {
                    SendNavCommand("forward");
                    args.Handled = true;
                }
            };

            WebView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;

            var html = LoadEmbeddedHtml();
            WebView.NavigateToString(html);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"WebView2 başlatılamadı: {ex.Message}\n\nLütfen Microsoft Edge WebView2 Runtime'ın yüklü olduğundan emin olun.",
                "PaletteVault Hatası",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static string LoadEmbeddedHtml()
    {
        var asm = Assembly.GetExecutingAssembly();
        var resourceName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("ui.index.html", StringComparison.OrdinalIgnoreCase));

        if (resourceName is null)
            return "<html><body><h2>UI kaynağı bulunamadı.</h2></body></html>";

        using var stream = asm.GetManifestResourceStream(resourceName)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string reqId = "";
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            reqId = root.TryGetProperty("reqId", out var idProp) ? idProp.GetString() ?? "" : "";
            var action = root.TryGetProperty("action", out var actProp) ? actProp.GetString() ?? "" : "";
            var payload = root.TryGetProperty("payload", out var pProp) ? pProp : default;

            object response = await DispatchAsync(action, payload);
            SendResponse(reqId, true, response);
        }
        catch (Exception ex)
        {
            SendResponse(reqId, false, new { message = ex.Message });
        }
    }

    private void SendResponse(string reqId, bool ok, object data)
    {
        var envelope = new { reqId, ok, data };
        var json = JsonSerializer.Serialize(envelope, JsonOptions);
        Dispatcher.Invoke(() => WebView.CoreWebView2?.PostWebMessageAsJson(json));
    }

    private static string GetStr(JsonElement el, string prop, string fallback = "")
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String)
            return v.GetString() ?? fallback;
        return fallback;
    }

    private static int GetInt(JsonElement el, string prop, int fallback = 0)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.TryGetInt32(out var n))
            return n;
        return fallback;
    }

    private static bool GetBool(JsonElement el, string prop, bool fallback = false)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) &&
            (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False))
            return v.GetBoolean();
        return fallback;
    }

    private static List<string> GetStrList(JsonElement el, string prop)
    {
        var list = new List<string>();
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in v.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                    list.Add(item.GetString()!);
            }
        }
        return list;
    }

    private async Task<object> DispatchAsync(string action, JsonElement payload)
    {
        switch (action)
        {
            case "init":
            {
                var lib = _storage.GetLibrary();
                ApplyWindowTheme(lib.Theme == "dark");
                return new
                {
                    library = lib,
                    dataDir = _storage.DataDirectory,
                    warning = _storage.StartupWarning
                };
            }

            case "setTheme":
            {
                var theme = GetStr(payload, "theme", "light");
                var lib = _storage.SetTheme(theme);
                ApplyWindowTheme(lib.Theme == "dark");
                return new { ok = true, library = lib };
            }

            case "setPreferences":
            {
                var theme = payload.TryGetProperty("theme", out _) ? GetStr(payload, "theme") : null;
                var defaultSort = payload.TryGetProperty("defaultSort", out _) ? GetStr(payload, "defaultSort") : null;
                var defaultTimeframe = payload.TryGetProperty("defaultTimeframe", out _) ? GetStr(payload, "defaultTimeframe") : null;
                bool? enableLiveFeed = payload.TryGetProperty("enableLiveFeed", out var elf) &&
                    (elf.ValueKind == JsonValueKind.True || elf.ValueKind == JsonValueKind.False)
                    ? elf.GetBoolean()
                    : null;
                var lib = _storage.SetPreferences(theme, defaultSort, defaultTimeframe, enableLiveFeed);
                ApplyWindowTheme(lib.Theme == "dark");
                return new { ok = true, library = lib };
            }

            case "fetchFeed":
            {
                var step = GetInt(payload, "step", 0);
                var sort = GetStr(payload, "sort", "new");
                var tags = GetStr(payload, "tags", "");
                var timeframe = GetStr(payload, "timeframe", "30");
                var enableLive = _storage.GetLibrary().EnableLiveFeed;
                var res = await _api.FetchFeedAsync(step, sort, tags, timeframe, enableLive);
                return new { ok = true, live = res.Live, palettes = res.Palettes };
            }

            case "parseUrl":
            {
                var input = GetStr(payload, "input");
                var code = StorageService.NormalizeCode(input);
                if (string.IsNullOrEmpty(code))
                    return new { ok = false, message = "Geçerli bir Color Hunt bağlantısı veya 24 haneli palet kodu girin." };
                return new { ok = true, code };
            }

            case "toggleSave":
            {
                var code = GetStr(payload, "code");
                var folder = GetStr(payload, "folder", "Tüm Beğendiklerim");
                var res = _storage.ToggleSavePalette(code, folder);
                return new { ok = res.Ok, saved = res.Saved, message = res.Message, library = res.Library };
            }

            case "moveToFolder":
            {
                var code = GetStr(payload, "code");
                var folder = GetStr(payload, "folder", "Tüm Beğendiklerim");
                string? note = payload.TryGetProperty("note", out _) ? GetStr(payload, "note", "") : null;
                var res = _storage.MoveToFolder(code, folder, note);
                return new { ok = res.Ok, message = res.Message, library = res.Library };
            }

            case "addFolder":
            {
                var name = GetStr(payload, "name");
                var res = _storage.AddFolder(name);
                return new { ok = res.Ok, message = res.Message, library = res.Library };
            }

            case "renameFolder":
            {
                var oldName = GetStr(payload, "oldName");
                var newName = GetStr(payload, "newName");
                var res = _storage.RenameFolder(oldName, newName);
                return new { ok = res.Ok, message = res.Message, library = res.Library };
            }

            case "deleteFolder":
            {
                var name = GetStr(payload, "name");
                var deletePalettes = GetBool(payload, "deletePalettes", false);
                var res = _storage.DeleteFolder(name, deletePalettes);
                return new { ok = res.Ok, message = res.Message, library = res.Library };
            }

            case "createCustom":
            {
                var code = GetStr(payload, "code");
                var tags = GetStrList(payload, "tags");
                var folder = GetStr(payload, "folder", "Tüm Beğendiklerim");
                var res = _storage.CreateCustomPalette(code, tags, folder);
                return new { ok = res.Ok, message = res.Message, library = res.Library };
            }

            case "copyText":
            {
                var text = GetStr(payload, "text");
                Dispatcher.Invoke(() => Clipboard.SetText(text));
                return new { ok = true };
            }

            case "exportPng":
            {
                var code = GetStr(payload, "code");
                var res = Dispatcher.Invoke(() => ExportService.ExportPalettePng(code));
                return new { ok = res.Ok, message = res.Message };
            }

            case "exportBackup":
            {
                var json = _storage.ExportBackupJson();
                var res = Dispatcher.Invoke(() => ExportService.ExportJsonBackup("PaletteVault-Tam-Yedek.json", json));
                return new { ok = res.Ok, message = res.Message };
            }

            case "importBackup":
            {
                var picked = Dispatcher.Invoke(() => ExportService.PickBackupJsonFile());
                if (!picked.Ok) return new { ok = false, message = "İptal edildi." };
                var res = _storage.ImportBackupJson(picked.Content);
                if (res.Ok) ApplyWindowTheme(res.Library.Theme == "dark");
                return new { ok = res.Ok, message = res.Message, library = res.Library };
            }

            case "exportFoldersToPc":
            {
                var lib = _storage.GetLibrary();
                var json = _storage.ExportBackupJson();
                var res = Dispatcher.Invoke(() => ExportService.ExportFoldersToPc(lib, json));
                return new { ok = res.Ok, message = res.Message };
            }

            case "openDataFolder":
            {
                ExportService.OpenFolderInExplorer(_storage.DataDirectory);
                return new { ok = true };
            }

            case "changeDataFolder":
            {
                var picked = Dispatcher.Invoke(() => ExportService.PickFolderPath("Yeni Otomatik Kayıt Klasörünü Seçin"));
                if (string.IsNullOrWhiteSpace(picked))
                    return new { ok = false, message = "İptal edildi." };

                var res = _storage.ChangeDataDirectory(picked);
                return new { ok = res.Ok, message = res.Message, dataDir = res.DataDir, library = res.Library };
            }

            case "resetDataFolder":
            {
                var res = _storage.ChangeDataDirectory(null);
                return new { ok = res.Ok, message = res.Message, dataDir = res.DataDir, library = res.Library };
            }

            default:
                return new { ok = false, message = $"Bilinmeyen işlem: {action}" };
        }
    }
}
