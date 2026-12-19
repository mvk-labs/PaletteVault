namespace PaletteVault.Models;

public sealed class SavedPaletteItem
{
    public string Code { get; set; } = "";
    public string Folder { get; set; } = "Tüm Beğendiklerim";
    public string Note { get; set; } = "";
    public DateTime SavedAt { get; set; } = DateTime.UtcNow;
}

public sealed class CustomPaletteItem
{
    public string Code { get; set; } = "";
    public List<string> Tags { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class LocalLibraryStore
{
    public string Theme { get; set; } = "light";
    public string DefaultSort { get; set; } = "new";
    public string DefaultTimeframe { get; set; } = "30";
    public bool EnableLiveFeed { get; set; } = true;
    public List<string> Folders { get; set; } = new() { "Tüm Beğendiklerim", "Web Tasarım", "Mobil Uygulama" };
    public List<SavedPaletteItem> SavedPalettes { get; set; } = new();
    public List<CustomPaletteItem> CustomPalettes { get; set; } = new();
}

public sealed class PaletteDto
{
    public string Code { get; set; } = "";
    public int Likes { get; set; }
    public string Date { get; set; } = "";
    public List<string> Tags { get; set; } = new();
    public bool IsCustom { get; set; }
}
