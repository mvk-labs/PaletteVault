using System.Net.Http;
using System.Text.Json;
using PaletteVault.Models;

namespace PaletteVault.Services;

public sealed class PaletteFeedService
{
    private readonly HttpClient _http;

    public PaletteFeedService()
    {
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PaletteVault/1.0");
    }

    public async Task<(bool Live, List<PaletteDto> Palettes)> FetchFeedAsync(
        int step = 0,
        string sort = "new",
        string tags = "",
        string timeframe = "30",
        bool enableLive = true)
    {
        if (!enableLive)
        {
            return (false, GetOfflineCatalog(step, sort, tags));
        }

        try
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["step"] = step.ToString(),
                ["sort"] = string.IsNullOrWhiteSpace(sort) ? "new" : sort,
                ["tags"] = tags ?? "",
                ["timeframe"] = string.IsNullOrWhiteSpace(timeframe) ? "30" : timeframe
            });

            using var resp = await _http.PostAsync("https://colorhunt.co/php/feed.php", content);
            if (!resp.IsSuccessStatusCode)
            {
                return (false, GetOfflineCatalog(step, sort, tags));
            }

            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return (false, GetOfflineCatalog(step, sort, tags));
            }

            var result = new List<PaletteDto>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                var code = item.TryGetProperty("code", out var cProp) ? cProp.GetString() ?? "" : "";
                if (code.Length != 24) continue;

                var likes = 0;
                if (item.TryGetProperty("likes", out var lProp))
                {
                    if (lProp.ValueKind == JsonValueKind.Number) lProp.TryGetInt32(out likes);
                    else if (lProp.ValueKind == JsonValueKind.String) int.TryParse(lProp.GetString(), out likes);
                }

                var date = item.TryGetProperty("date", out var dProp) ? dProp.GetString() ?? "" : "";
                result.Add(new PaletteDto
                {
                    Code = code.ToLowerInvariant(),
                    Likes = likes,
                    Date = date
                });
            }

            if (result.Count == 0 && step == 0)
            {
                return (false, GetOfflineCatalog(step, sort, tags));
            }

            return (true, result);
        }
        catch
        {
            return (false, GetOfflineCatalog(step, sort, tags));
        }
    }

    public static List<PaletteDto> GetOfflineCatalog(int step = 0, string sort = "new", string? tags = "")
    {
        if (step > 0) return new List<PaletteDto>();

        IEnumerable<PaletteDto> query = OfflineCatalog;
        if (!string.IsNullOrWhiteSpace(tags))
        {
            var tagLower = tags.Trim().ToLowerInvariant();
            var filtered = query.Where(p => p.Tags.Any(t => t.Contains(tagLower, StringComparison.OrdinalIgnoreCase))).ToList();
            if (filtered.Count > 0) query = filtered;
        }

        return sort switch
        {
            "popular" => query.OrderByDescending(p => p.Likes).ToList(),
            "random" => query.OrderBy(_ => Random.Shared.Next()).ToList(),
            _ => query.ToList()
        };
    }

    private static readonly List<PaletteDto> OfflineCatalog = new()
    {
        P("2646532a9d8fe9c46af4a261", 2420, "yerleşik", "retro", "earth", "warm", "nature"),
        P("071b2b167d8db9e4e8eeeeee", 1536, "yerleşik", "cold", "dark", "sea", "blue", "teal"),
        P("00105b6061b6c9b5e0fcf9ec", 1232, "yerleşik", "purple", "blue", "cold", "pastel"),
        P("f4baa3f4f0e2a6c8e2619dc6", 1229, "yerleşik", "pastel", "warm", "sky", "happy"),
        P("131b2b2f4a635b91a3cfeae0", 1140, "yerleşik", "dark", "cold", "sea", "blue"),
        P("ebebd86375454552309ba685", 1056, "yerleşik", "nature", "earth", "green"),
        P("cb7087edbecaffd6dcfff1e4", 1032, "yerleşik", "pastel", "pink", "cream", "wedding"),
        P("ffefd26ab0aff5a89afff2a5", 970, "yerleşik", "happy", "summer", "pastel"),
        P("1a1a2e16213e0f3460e94560", 4820, "yerleşik", "dark", "night", "neon", "space"),
        P("222831393e4600adb5eeeeee", 7940, "yerleşik", "dark", "teal", "cold", "light"),
        P("f9f7f7dbe2ef3f72af112d4e", 6510, "yerleşik", "light", "blue", "cold", "sky"),
        P("fff5e4ffe3e1ffd1d1ff9494", 5120, "yerleşik", "pastel", "pink", "warm", "light"),
        P("f4eeffdcd6f7a6b1e1424874", 4980, "yerleşik", "pastel", "purple", "cold"),
        P("fefbe9f0a04be1eedd183a1d", 4210, "yerleşik", "nature", "earth", "green", "vintage"),
        P("2b2e4ae8454590374953354a", 3890, "yerleşik", "dark", "retro", "warm", "sunset"),
        P("08d9d6252a34ff2e63eaeaea", 3740, "yerleşik", "neon", "dark", "cold"),
        P("f38181fce38aeaffd095e1d3", 3610, "yerleşik", "pastel", "happy", "summer", "spring"),
        P("112d4e3f72afdbe2eff9f7f7", 3500, "yerleşik", "blue", "cold", "light"),
        P("2c3333395b64a5c9cae7f6f2", 3420, "yerleşik", "dark", "teal", "cold", "winter"),
        P("352f445c5470b9b4c7faf0e6", 3290, "yerleşik", "vintage", "purple", "cream", "dark"),
        P("faf0e6b9b4c75c5470352f44", 3180, "yerleşik", "vintage", "cream", "pastel"),
        P("1b262c0f4c753282b8bbe1fa", 3090, "yerleşik", "blue", "sea", "cold", "dark"),
        P("f6f5f5d3e0ea1687a7276678", 2950, "yerleşik", "light", "teal", "cold", "sky"),
        P("fffbf5f7efe5c3acd07743db", 2870, "yerleşik", "pastel", "purple", "light"),
        P("212a3e3948679ba4b5f1f6f9", 2790, "yerleşik", "dark", "cold", "grey"),
        P("0f0f0f232d3f005b41008170", 2680, "yerleşik", "dark", "green", "night"),
        P("fdf0d5c1121f780000003049", 2540, "yerleşik", "retro", "warm", "vintage", "red"),
        P("e63946f1faeea8dadc457b9d", 2490, "yerleşik", "retro", "cold", "red", "blue"),
        P("ccd5aee9edc9fefae0faedcd", 2380, "yerleşik", "earth", "nature", "cream", "pastel"),
        P("d4a373faedcdfefae0e9edc9", 2310, "yerleşik", "earth", "coffee", "warm", "cream"),
        P("606c38283618fefae0dda15e", 2240, "yerleşik", "nature", "earth", "green", "fall"),
        P("ffcdb2ffb4a2e5989bb5838d", 2190, "yerleşik", "pastel", "warm", "sunset"),
        P("03045e0077b600b4d890e0ef", 2150, "yerleşik", "sea", "blue", "cold"),
        P("5f0f409a031efb8b24e36414", 2080, "yerleşik", "fall", "warm", "dark", "sunset"),
        P("7f4f24936639a68a64b6ad90", 1990, "yerleşik", "coffee", "earth", "fall"),
        P("cdb4d8ffc8ddffafccbde0fe", 1920, "yerleşik", "pastel", "happy", "spring"),
        P("f725857209b73a0ca34361ee", 1870, "yerleşik", "neon", "purple", "night", "space"),
        P("00000014213dfca311e5e5e5", 1810, "yerleşik", "gold", "dark", "warm"),
        P("102c57dac0a3eadbc8f8f0e5", 1740, "yerleşik", "cream", "vintage", "blue"),
        P("070f2b1b1a55535c919290c3", 1680, "yerleşik", "space", "night", "dark", "purple"),
        P("f8edebfcd5ceffb5a7f9dcc4", 1610, "yerleşik", "pastel", "cream", "wedding"),
        P("0a26471442722052952c74b3", 1550, "yerleşik", "blue", "dark", "sea", "cold"),
        P("3d3b40525cebbfcfe7f8edff", 1490, "yerleşik", "purple", "light", "cold"),
        P("2d32504247697077a1f6b17a", 1440, "yerleşik", "dark", "gold", "night"),
        P("eeedebe0ccbe7472643c3633", 1390, "yerleşik", "coffee", "earth", "cream"),
        P("f5f7f8f4ce14495e5745474b", 1340, "yerleşik", "gold", "dark", "happy"),
        P("1919192d4263c84b31ecdbba", 1290, "yerleşik", "retro", "dark", "warm"),
        P("f9f5ebf3e5d8e2c799b19470", 1250, "yerleşik", "cream", "gold", "wedding"),
        P("040d12183d3d5c837493b1a6", 1210, "yerleşik", "dark", "teal", "nature"),
        P("ff9b9bffd09bfffec4cbffa9", 1180, "yerleşik", "pastel", "summer"),
        P("3630624d4c7df99417f5f5f5", 1140, "yerleşik", "purple", "gold", "dark"),
        P("fefdedc6ebc5a1c398fa7070", 1100, "yerleşik", "spring", "nature", "pastel"),
        P("1240767f9f80f9e897ffc374", 1070, "yerleşik", "summer", "happy", "blue"),
        P("402b3a803d3baf8260e4c59e", 1020, "yerleşik", "fall", "earth", "vintage")
    };

    private static PaletteDto P(string code, int likes, string date, params string[] tags) => new()
    {
        Code = code,
        Likes = likes,
        Date = date,
        Tags = tags.ToList()
    };
}
