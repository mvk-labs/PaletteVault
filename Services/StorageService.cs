using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PaletteVault.Models;

namespace PaletteVault.Services;

public sealed class StorageService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly Regex Hex24Regex = new(@"^[0-9a-f]{24}$", RegexOptions.Compiled);
    private static readonly List<string> DefaultFolders = new() { "Tüm Beğendiklerim", "Web Tasarım", "Mobil Uygulama" };

    private string _dataDir;
    private readonly string _cacheDir;
    private string _dbPath;
    private readonly string _autoBackupPath;
    private readonly string _configPath;
    private readonly object _lock = new();
    private LocalLibraryStore _store;

    public string? StartupWarning { get; private set; }

    public static string DefaultDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "PaletteVault");

    public StorageService()
    {
        _cacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PaletteVault");
        Directory.CreateDirectory(_cacheDir);
        _configPath = Path.Combine(_cacheDir, "config.json");
        _autoBackupPath = Path.Combine(_cacheDir, "auto-backup.json");

        // Migrate existing config/auto-backup from earlier ColorHuntDesktop folder if present
        var legacyCacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ColorHuntDesktop");
        var legacyConfig = Path.Combine(legacyCacheDir, "config.json");
        var legacyAuto = Path.Combine(legacyCacheDir, "auto-backup.json");
        if (!File.Exists(_configPath) && File.Exists(legacyConfig))
        {
            try { File.Copy(legacyConfig, _configPath, overwrite: false); } catch { }
        }
        if (!File.Exists(_autoBackupPath) && File.Exists(legacyAuto))
        {
            try { File.Copy(legacyAuto, _autoBackupPath, overwrite: false); } catch { }
        }

        var configured = LoadConfiguredDataDirectory();
        _dataDir = EnsureAccessibleDirectory(configured);
        _dbPath = Path.Combine(_dataDir, "library.json");

        _store = LoadStore();
        SaveStore(syncFolders: true);
    }

    private string EnsureAccessibleDirectory(string preferredDir)
    {
        try
        {
            Directory.CreateDirectory(preferredDir);
            return preferredDir;
        }
        catch
        {
            StartupWarning = $"'{preferredDir}' konumuna erişilemediği için geçici olarak varsayılan klasör kullanılıyor.";
            try
            {
                Directory.CreateDirectory(DefaultDataDirectory);
                return DefaultDataDirectory;
            }
            catch
            {
                var emergency = Path.Combine(_cacheDir, "FallbackData");
                Directory.CreateDirectory(emergency);
                return emergency;
            }
        }
    }

    public string DataDirectory
    {
        get { lock (_lock) return _dataDir; }
    }
    public string CacheDirectory => _cacheDir;

    private string LoadConfiguredDataDirectory()
    {
        if (File.Exists(_configPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(_configPath, Encoding.UTF8));
                if (doc.RootElement.TryGetProperty("dataDirectory", out var prop) &&
                    prop.ValueKind == JsonValueKind.String)
                {
                    var dir = prop.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(dir)) return dir;
                }
            }
            catch { }
        }
        return DefaultDataDirectory;
    }

    private void SaveConfig(string dataDir)
    {
        var json = JsonSerializer.Serialize(new { dataDirectory = dataDir }, JsonOptions);
        var tmp = _configPath + ".tmp";
        ExportService.RetryIo(() =>
        {
            File.WriteAllText(tmp, json, Encoding.UTF8);
            File.Move(tmp, _configPath, overwrite: true);
        });
    }

    public (bool Ok, string Message, string DataDir, LocalLibraryStore Library) ChangeDataDirectory(string? newDir)
    {
        try
        {
            string targetDir;
            if (string.IsNullOrWhiteSpace(newDir))
            {
                targetDir = DefaultDataDirectory;
            }
            else
            {
                targetDir = Path.GetFullPath(newDir.Trim());
                var root = Path.GetPathRoot(targetDir);
                if (!string.IsNullOrEmpty(root) && string.Equals(targetDir.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    targetDir = Path.Combine(targetDir, "ColorHunt");
                }
            }

            lock (_lock)
            {
                if (string.Equals(targetDir.TrimEnd('\\'), _dataDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    return (true, "Seçilen klasör zaten aktif kayıt klasörü.", _dataDir, Snapshot());
                }

                // Verify write access before committing config or mutating state
                Directory.CreateDirectory(targetDir);
                var probe = Path.Combine(targetDir, $".writecheck-{Guid.NewGuid():N}.tmp");
                File.WriteAllText(probe, "ok", Encoding.UTF8);
                File.Delete(probe);

                _dataDir = targetDir;
                _dbPath = Path.Combine(_dataDir, "library.json");
                SaveConfig(_dataDir);
                SaveStore(syncFolders: true);
                return (true, $"Otomatik kayıt klasörü güncellendi: {_dataDir}", _dataDir, Snapshot());
            }
        }
        catch (Exception ex)
        {
            return (false, $"Klasör değiştirilemedi: {ex.Message}", DataDirectory, GetLibrary());
        }
    }

    private LocalLibraryStore LoadStore()
    {
        if (!File.Exists(_dbPath))
        {
            if (File.Exists(_autoBackupPath))
            {
                try { File.Copy(_autoBackupPath, _dbPath, overwrite: false); } catch { }
            }
            else
            {
                var legacyPath = Path.Combine(_cacheDir, "library.json");
                if (File.Exists(legacyPath))
                {
                    try { File.Copy(legacyPath, _dbPath, overwrite: false); } catch { }
                }
            }
        }

        if (File.Exists(_dbPath))
        {
            try
            {
                var json = File.ReadAllText(_dbPath, Encoding.UTF8);
                var loaded = JsonSerializer.Deserialize<LocalLibraryStore>(json, JsonOptions);
                if (loaded is not null)
                {
                    if (loaded.Folders is null || loaded.Folders.Count == 0)
                        loaded.Folders = new List<string>(DefaultFolders);
                    loaded.SavedPalettes ??= new List<SavedPaletteItem>();
                    loaded.CustomPalettes ??= new List<CustomPaletteItem>();
                    if (string.IsNullOrWhiteSpace(loaded.DefaultSort)) loaded.DefaultSort = "new";
                    if (string.IsNullOrWhiteSpace(loaded.DefaultTimeframe)) loaded.DefaultTimeframe = "30";

                    var genelIdx = loaded.Folders.FindIndex(f => string.Equals(f, "Genel", StringComparison.OrdinalIgnoreCase));
                    if (genelIdx >= 0 && !loaded.Folders.Any(f => string.Equals(f, "Tüm Beğendiklerim", StringComparison.OrdinalIgnoreCase)))
                    {
                        loaded.Folders[genelIdx] = "Tüm Beğendiklerim";
                    }
                    foreach (var p in loaded.SavedPalettes)
                    {
                        if (string.Equals(p.Folder, "Genel", StringComparison.OrdinalIgnoreCase))
                            p.Folder = "Tüm Beğendiklerim";
                    }

                    return loaded;
                }
            }
            catch { }
        }

        return new LocalLibraryStore();
    }

    private void SaveStore(bool syncFolders = true)
    {
        var tmpPath = _dbPath + ".tmp";
        var json = JsonSerializer.Serialize(_store, JsonOptions);
        ExportService.RetryIo(() =>
        {
            File.WriteAllText(tmpPath, json, Encoding.UTF8);
            File.Move(tmpPath, _dbPath, overwrite: true);
        });

        try
        {
            var autoTmp = _autoBackupPath + ".tmp";
            ExportService.RetryIo(() =>
            {
                File.WriteAllText(autoTmp, json, Encoding.UTF8);
                File.Move(autoTmp, _autoBackupPath, overwrite: true);
            });
        }
        catch { }

        if (syncFolders)
        {
            try
            {
                ExportService.SyncLibraryToDirectory(_store, _dataDir, cleanRemovedFolders: true);
            }
            catch { }
        }
    }

    private LocalLibraryStore Snapshot()
    {
        return new LocalLibraryStore
        {
            Theme = _store.Theme,
            DefaultSort = _store.DefaultSort,
            DefaultTimeframe = _store.DefaultTimeframe,
            EnableLiveFeed = _store.EnableLiveFeed,
            Folders = new List<string>(_store.Folders),
            SavedPalettes = _store.SavedPalettes
                .OrderByDescending(x => x.SavedAt)
                .Select(x => new SavedPaletteItem
                {
                    Code = x.Code,
                    Folder = x.Folder,
                    Note = x.Note,
                    SavedAt = x.SavedAt
                }).ToList(),
            CustomPalettes = _store.CustomPalettes
                .OrderByDescending(x => x.CreatedAt)
                .ToList()
        };
    }

    public LocalLibraryStore GetLibrary()
    {
        lock (_lock)
        {
            return Snapshot();
        }
    }

    public LocalLibraryStore SetTheme(string theme) => SetPreferences(theme, null, null, null);

    public LocalLibraryStore SetPreferences(string? theme, string? defaultSort, string? defaultTimeframe, bool? enableLiveFeed = null)
    {
        lock (_lock)
        {
            if (!string.IsNullOrWhiteSpace(theme))
                _store.Theme = theme == "dark" ? "dark" : "light";
            if (!string.IsNullOrWhiteSpace(defaultSort))
                _store.DefaultSort = defaultSort;
            if (!string.IsNullOrWhiteSpace(defaultTimeframe))
                _store.DefaultTimeframe = defaultTimeframe;
            if (enableLiveFeed.HasValue)
                _store.EnableLiveFeed = enableLiveFeed.Value;

            SaveStore(syncFolders: false);
            return Snapshot();
        }
    }

    public (bool Ok, bool Saved, string Message, LocalLibraryStore Library) ToggleSavePalette(
        string code,
        string? folder = null)
    {
        code = NormalizeCode(code);
        if (!Hex24Regex.IsMatch(code))
            return (false, false, "Geçersiz palet kodu.", Snapshot());

        lock (_lock)
        {
            var existing = _store.SavedPalettes.FirstOrDefault(x => x.Code == code);
            bool nowSaved;
            if (existing is not null)
            {
                _store.SavedPalettes.Remove(existing);
                nowSaved = false;
            }
            else
            {
                var targetFolder = string.IsNullOrWhiteSpace(folder) ? _store.Folders.FirstOrDefault() ?? "Tüm Beğendiklerim" : folder.Trim();
                EnsureFolderExists(targetFolder);
                _store.SavedPalettes.Add(new SavedPaletteItem
                {
                    Code = code,
                    Folder = targetFolder,
                    SavedAt = DateTime.UtcNow
                });
                nowSaved = true;
            }

            SaveStore();
            return (true, nowSaved, nowSaved ? "Palet kaydedildi." : "Palet kaydedilenlerden kaldırıldı.", Snapshot());
        }
    }

    public (bool Ok, string Message, LocalLibraryStore Library) MoveToFolder(
        string code,
        string folder,
        string? note = null)
    {
        code = NormalizeCode(code);
        if (!Hex24Regex.IsMatch(code))
            return (false, "Geçersiz palet kodu.", Snapshot());

        var targetFolder = string.IsNullOrWhiteSpace(folder) ? "Tüm Beğendiklerim" : folder.Trim();

        lock (_lock)
        {
            EnsureFolderExists(targetFolder);
            var existing = _store.SavedPalettes.FirstOrDefault(x => x.Code == code);
            if (existing is null)
            {
                _store.SavedPalettes.Add(new SavedPaletteItem
                {
                    Code = code,
                    Folder = targetFolder,
                    Note = (note ?? "").Trim(),
                    SavedAt = DateTime.UtcNow
                });
            }
            else
            {
                existing.Folder = targetFolder;
                if (note is not null) existing.Note = note.Trim();
            }

            SaveStore();
            return (true, $"Palet '{targetFolder}' klasörüne kaydedildi.", Snapshot());
        }
    }

    public (bool Ok, string Message, LocalLibraryStore Library) AddFolder(string name)
    {
        name = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 36)
            return (false, "Klasör adı 1-36 karakter olmalıdır.", Snapshot());
        if (string.Equals(name, "Tümü", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "Tek Tek Paletler", StringComparison.OrdinalIgnoreCase))
            return (false, $"'{name}' sistem görünümü adı olduğu için klasör adı olarak kullanılamaz.", Snapshot());
        if (string.IsNullOrWhiteSpace(name.TrimEnd('.', ' ')))
            return (false, "Klasör adı yalnızca nokta veya boşluktan oluşamaz.", Snapshot());

        lock (_lock)
        {
            if (_store.Folders.Any(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase)))
                return (false, $"'{name}' adında bir klasör zaten var.", Snapshot());

            _store.Folders.Add(name);
            SaveStore();
            return (true, $"'{name}' klasörü oluşturuldu.", Snapshot());
        }
    }

    public (bool Ok, string Message, LocalLibraryStore Library) RenameFolder(string oldName, string newName)
    {
        oldName = (oldName ?? "").Trim();
        newName = (newName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(newName) || newName.Length > 36)
            return (false, "Yeni klasör adı 1-36 karakter olmalıdır.", Snapshot());
        if (string.Equals(newName, "Tümü", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(newName, "Tek Tek Paletler", StringComparison.OrdinalIgnoreCase))
            return (false, $"'{newName}' sistem görünümü adı olduğu için klasör adı olarak kullanılamaz.", Snapshot());
        if (string.IsNullOrWhiteSpace(newName.TrimEnd('.', ' ')))
            return (false, "Klasör adı yalnızca nokta veya boşluktan oluşamaz.", Snapshot());

        lock (_lock)
        {
            var idx = _store.Folders.FindIndex(f => string.Equals(f, oldName, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return (false, "Klasör bulunamadı.", Snapshot());

            if (!string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase) &&
                _store.Folders.Any(f => string.Equals(f, newName, StringComparison.OrdinalIgnoreCase)))
            {
                return (false, $"'{newName}' adında bir klasör zaten var.", Snapshot());
            }

            var actualOld = _store.Folders[idx];
            _store.Folders[idx] = newName;
            foreach (var item in _store.SavedPalettes.Where(s => string.Equals(s.Folder, actualOld, StringComparison.OrdinalIgnoreCase)))
            {
                item.Folder = newName;
            }

            SaveStore();
            return (true, $"Klasör adı '{newName}' olarak güncellendi.", Snapshot());
        }
    }

    public (bool Ok, string Message, LocalLibraryStore Library) DeleteFolder(string name, bool deletePalettes = false)
    {
        name = (name ?? "").Trim();
        lock (_lock)
        {
            if (_store.Folders.Count <= 1)
                return (false, "En az bir klasör kalmalıdır.", Snapshot());

            var removed = _store.Folders.RemoveAll(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase));
            if (removed == 0)
                return (false, "Klasör bulunamadı.", Snapshot());

            if (deletePalettes)
            {
                int deletedCount = _store.SavedPalettes.RemoveAll(s => string.Equals(s.Folder, name, StringComparison.OrdinalIgnoreCase));
                SaveStore();
                return (true, $"'{name}' klasörü ve içindeki {deletedCount} palet silindi.", Snapshot());
            }

            var fallback = _store.Folders[0];
            foreach (var item in _store.SavedPalettes.Where(s => string.Equals(s.Folder, name, StringComparison.OrdinalIgnoreCase)))
            {
                item.Folder = fallback;
            }

            SaveStore();
            return (true, $"'{name}' klasörü silindi; içindeki paletler '{fallback}' klasörüne taşındı.", Snapshot());
        }
    }

    public (bool Ok, string Message, LocalLibraryStore Library) CreateCustomPalette(
        string code,
        List<string> tags,
        string? folder = null)
    {
        code = NormalizeCode(code);
        if (!Hex24Regex.IsMatch(code))
            return (false, "Geçerli 4 adet HEX renk kodu seçin.", Snapshot());

        lock (_lock)
        {
            if (!_store.CustomPalettes.Any(c => c.Code == code))
            {
                _store.CustomPalettes.Insert(0, new CustomPaletteItem
                {
                    Code = code,
                    Tags = tags?.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim().ToLowerInvariant()).Distinct().ToList() ?? new List<string>(),
                    CreatedAt = DateTime.UtcNow
                });
            }

            var targetFolder = string.IsNullOrWhiteSpace(folder) ? _store.Folders.FirstOrDefault() ?? "Tüm Beğendiklerim" : folder.Trim();
            EnsureFolderExists(targetFolder);

            if (!_store.SavedPalettes.Any(s => s.Code == code))
            {
                _store.SavedPalettes.Insert(0, new SavedPaletteItem
                {
                    Code = code,
                    Folder = targetFolder,
                    SavedAt = DateTime.UtcNow
                });
            }

            SaveStore();
            return (true, $"Özel palet oluşturuldu ve '{targetFolder}' klasörüne kaydedildi.", Snapshot());
        }
    }

    public string ExportBackupJson()
    {
        lock (_lock)
        {
            return JsonSerializer.Serialize(new
            {
                version = 2,
                exportedAt = DateTime.UtcNow,
                app = "PaletteVault",
                settings = new
                {
                    theme = _store.Theme,
                    defaultSort = _store.DefaultSort,
                    defaultTimeframe = _store.DefaultTimeframe,
                    enableLiveFeed = _store.EnableLiveFeed
                },
                folders = _store.Folders,
                savedPalettes = _store.SavedPalettes,
                customPalettes = _store.CustomPalettes
            }, JsonOptions);
        }
    }

    public (bool Ok, string Message, LocalLibraryStore Library) ImportBackupJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return (false, "Geçersiz yedek dosyası.", Snapshot());

            int addedPalettes = 0;
            int updatedPalettes = 0;
            lock (_lock)
            {
                // Restore settings (supports both v2 nested settings object and flat library.json)
                if (root.TryGetProperty("settings", out var setProp) && setProp.ValueKind == JsonValueKind.Object)
                {
                    if (setProp.TryGetProperty("theme", out var thEl) && thEl.ValueKind == JsonValueKind.String)
                        _store.Theme = thEl.GetString() == "dark" ? "dark" : "light";
                    if (setProp.TryGetProperty("defaultSort", out var dsEl) && dsEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(dsEl.GetString()))
                        _store.DefaultSort = dsEl.GetString()!;
                    if (setProp.TryGetProperty("defaultTimeframe", out var dtfEl) && dtfEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(dtfEl.GetString()))
                        _store.DefaultTimeframe = dtfEl.GetString()!;
                    if (setProp.TryGetProperty("enableLiveFeed", out var elfEl) &&
                        (elfEl.ValueKind == JsonValueKind.True || elfEl.ValueKind == JsonValueKind.False))
                        _store.EnableLiveFeed = elfEl.GetBoolean();
                }
                else
                {
                    if (root.TryGetProperty("theme", out var thEl) && thEl.ValueKind == JsonValueKind.String)
                        _store.Theme = thEl.GetString() == "dark" ? "dark" : "light";
                    if (root.TryGetProperty("defaultSort", out var dsEl) && dsEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(dsEl.GetString()))
                        _store.DefaultSort = dsEl.GetString()!;
                    if (root.TryGetProperty("defaultTimeframe", out var dtfEl) && dtfEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(dtfEl.GetString()))
                        _store.DefaultTimeframe = dtfEl.GetString()!;
                }

                if (root.TryGetProperty("folders", out var fProp) && fProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var f in fProp.EnumerateArray())
                    {
                        var name = f.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(name)) EnsureFolderExists(name);
                    }
                }

                if (root.TryGetProperty("savedPalettes", out var sProp) && sProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in sProp.EnumerateArray())
                    {
                        var rawCode = item.TryGetProperty("code", out var cEl) ? cEl.GetString() ?? "" : "";
                        var code = NormalizeCode(rawCode);
                        if (!Hex24Regex.IsMatch(code)) continue;

                        var folder = item.TryGetProperty("folder", out var fldEl) ? fldEl.GetString()?.Trim() : null;
                        if (string.IsNullOrWhiteSpace(folder)) folder = "Tüm Beğendiklerim";
                        EnsureFolderExists(folder);

                        var note = item.TryGetProperty("note", out var nEl) ? nEl.GetString() ?? "" : "";

                        var existing = _store.SavedPalettes.FirstOrDefault(x => x.Code == code);
                        if (existing is null)
                        {
                            _store.SavedPalettes.Add(new SavedPaletteItem
                            {
                                Code = code,
                                Folder = folder,
                                Note = note,
                                SavedAt = DateTime.UtcNow
                            });
                            addedPalettes++;
                        }
                        else
                        {
                            existing.Folder = folder;
                            if (!string.IsNullOrWhiteSpace(note)) existing.Note = note;
                            updatedPalettes++;
                        }
                    }
                }

                if (root.TryGetProperty("customPalettes", out var cpProp) && cpProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in cpProp.EnumerateArray())
                    {
                        var rawCode = item.TryGetProperty("code", out var cEl) ? cEl.GetString() ?? "" : "";
                        var code = NormalizeCode(rawCode);
                        if (!Hex24Regex.IsMatch(code)) continue;
                        if (!_store.CustomPalettes.Any(x => x.Code == code))
                        {
                            var tags = new List<string>();
                            if (item.TryGetProperty("tags", out var tEl) && tEl.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var t in tEl.EnumerateArray())
                                {
                                    var ts = t.GetString()?.Trim();
                                    if (!string.IsNullOrWhiteSpace(ts)) tags.Add(ts);
                                }
                            }
                            _store.CustomPalettes.Add(new CustomPaletteItem
                            {
                                Code = code,
                                Tags = tags,
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }
                }

                SaveStore(syncFolders: true);
                return (true, $"Ayarlar ve yedek geri yüklendi ({addedPalettes} yeni, {updatedPalettes} mevcut palet).", Snapshot());
            }
        }
        catch
        {
            return (false, "Yedek dosyası okunamadı veya geçersiz JSON.", Snapshot());
        }
    }

    private void EnsureFolderExists(string folder)
    {
        if (!_store.Folders.Any(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase)))
        {
            _store.Folders.Add(folder);
        }
    }

    public static string NormalizeCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var trimmed = raw.Trim();
        var match = Regex.Match(trimmed, @"([0-9a-fA-F]{24})");
        if (match.Success) return match.Groups[1].Value.ToLowerInvariant();

        var stripped = Regex.Replace(trimmed, @"[\s#\-_,;]+", "");
        return Hex24Regex.IsMatch(stripped.ToLowerInvariant()) ? stripped.ToLowerInvariant() : "";
    }
}
