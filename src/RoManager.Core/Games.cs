using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RoManager.Core;

/**
 * A game slot on the games dashboard: a Roblox place with its name and
 * cached artwork. Accounts are bound to it through AccountInfo.GameTags.
 * Tag is the short 4-character label shown in account rows; slots created
 * before tags existed fall back to a label derived from the game name.
 */
public sealed class GameEntry
{
    public string PlaceId = "";
    public string UniverseId = "";
    public string Name = "";
    /** File name inside GameArt/, empty when the image could not be fetched. */
    public string IconFile = "";
    public string BannerFile = "";
    public string AddedAt = "";
    /** User-chosen 4-character tag, e.g. BLOX. */
    public string Tag = "";
    /** Accent colour of the tag badge as #rrggbb. */
    public string TagColor = "";
    /** Saved private-server link or code for this place. */
    public string PrivateLink = "";

    [JsonIgnore]
    public string DisplayTag => string.IsNullOrWhiteSpace(Tag)
        ? GameCatalog.MakeTag(Name, PlaceId)
        : Tag;

    [JsonIgnore]
    public string DisplayColor => GameCatalog.NormalizeTagColor(TagColor, PlaceId);
}

/**
 * Resolves a place id to a name, icon and banner and caches the images next to
 * the exe. All methods are synchronous and meant to run on a background thread.
 */
public static class GameCatalog
{
    static readonly Regex PlaceInUrl = new(@"(?:games/|placeId=|\bplaces/)(\d+)", RegexOptions.Compiled);

    public static string ArtDir => Path.Combine(AppContext.BaseDirectory, "GameArt");

    /** Accepts a bare id, a roblox.com/games/... link or a placeId= query. */
    public static string ParsePlaceId(string input)
    {
        var value = (input ?? "").Trim();
        if (value.Length == 0) return null;
        if (Regex.IsMatch(value, @"^\d+$")) return value;
        var match = PlaceInUrl.Match(value);
        return match.Success ? match.Groups[1].Value : null;
    }

    public static string ArtPath(string file) =>
        string.IsNullOrEmpty(file) ? null : Path.Combine(ArtDir, file);

    static readonly Regex PrivateCode = new(
        @"(?:privateServerLinkCode|accessCode|linkCode|code)=([A-Za-z0-9]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /**
     * Extracts the private-server code from a roblox.com link, a bare code or
     * an already saved value. Returns null when the input does not contain one.
     */
    public static string ParsePrivateCode(string input)
    {
        var value = (input ?? "").Trim();
        if (value.Length == 0) return null;
        var match = PrivateCode.Match(value);
        if (match.Success) return match.Groups[1].Value;
        return Regex.IsMatch(value, @"^[A-Za-z0-9]{8,}$") ? value : null;
    }

    /** Place id found inside a full game link; null for bare codes and ids. */
    public static string PlaceIdInLink(string input)
    {
        var value = (input ?? "").Trim();
        if (!value.Contains("roblox.com", StringComparison.OrdinalIgnoreCase)) return null;
        var match = PlaceInUrl.Match(value);
        return match.Success ? match.Groups[1].Value : null;
    }

    /** Badge palette shared by the add-game dialog and the fallback colours. */
    public static readonly string[] TagPalette =
    {
        "#3b82f6", "#8b5cf6", "#ec4899", "#ef4444",
        "#f59e0b", "#10b981", "#06b6d4", "#64748b",
    };

    /**
     * Builds a 4-character uppercase tag from a game name. Non-empty letters
     * and digits come first; the place id fills the rest, then X. Used for
     * slots created before custom tags existed.
     */
    public static string MakeTag(string name, string placeId)
    {
        var chars = new List<char>(4);
        foreach (var ch in name ?? "")
        {
            if (!char.IsLetterOrDigit(ch)) continue;
            chars.Add(char.ToUpperInvariant(ch));
            if (chars.Count == 4) break;
        }

        var digits = new string((placeId ?? "").Where(char.IsDigit).ToArray());
        for (int i = 0; chars.Count < 4 && i < digits.Length; i++)
            chars.Add(digits[i]);
        while (chars.Count < 4) chars.Add('X');
        return new string(chars.ToArray());
    }

    /** Returns a valid #rrggbb colour; a stable palette entry when the value is bad. */
    public static string NormalizeTagColor(string color, string placeId)
    {
        if (Regex.IsMatch(color ?? "", "^#[0-9a-fA-F]{6}$")) return color.ToLowerInvariant();

        int hash = 0;
        foreach (var ch in placeId ?? "") hash = (hash * 31 + ch) & 0x7fffffff;
        return TagPalette[hash % TagPalette.Length];
    }

    /**
     * Fetches metadata and artwork for a place. Returns err when the game name
     * cannot be resolved; artwork failures are not fatal and leave the file
     * names empty so the UI can show a placeholder.
     */
    public static (GameEntry entry, string err) Resolve(string placeId)
    {
        var entry = new GameEntry
        {
            PlaceId = placeId,
            AddedAt = DateTime.Now.ToString("dd.MM.yyyy HH:mm"),
        };

        try
        {
            var universeJson = GetJson($"https://apis.roblox.com/universes/v1/places/{placeId}/universe");
            if (!universeJson.TryGetProperty("universeId", out var universeEl))
                return (entry, "universeId missing");
            entry.UniverseId = universeEl.GetInt64().ToString();

            var gamesJson = GetJson($"https://games.roblox.com/v1/games?universeIds={entry.UniverseId}");
            if (gamesJson.TryGetProperty("data", out var data) && data.GetArrayLength() > 0)
                entry.Name = data[0].TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? "" : "";

            if (string.IsNullOrWhiteSpace(entry.Name))
                return (entry, "name missing");

            entry.IconFile = DownloadThumb(
                $"https://thumbnails.roblox.com/v1/games/icons?universeIds={entry.UniverseId}" +
                "&size=512x512&format=Png&isCircular=false",
                el => el.GetProperty("data")[0].TryGetProperty("imageUrl", out var url) ? url.GetString() : null,
                placeId + "-icon.png") ?? "";

            entry.BannerFile = DownloadThumb(
                $"https://thumbnails.roblox.com/v1/games/multiget/thumbnails?universeIds={entry.UniverseId}" +
                "&size=768x432&format=Png&isCircular=false&countPerUniverse=1",
                el =>
                {
                    var thumbs = el.GetProperty("data")[0].GetProperty("thumbnails");
                    return thumbs.GetArrayLength() > 0 &&
                           thumbs[0].TryGetProperty("imageUrl", out var url) ? url.GetString() : null;
                },
                placeId + "-banner.png") ?? "";

            return (entry, "");
        }
        catch (Exception ex)
        {
            return (entry, ex.Message);
        }
    }

    static JsonElement GetJson(string url)
    {
        var text = Roblox.Http.GetStringAsync(url).GetAwaiter().GetResult();
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    /**
     * Thumbnails are generated asynchronously by Roblox; poll for a short
     * while until the state becomes Completed. Returns the cached file name.
     */
    static string DownloadThumb(string url, Func<JsonElement, string> pickUrl, string file, string dir = null)
    {
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                var root = GetJson(url);
                var state = "Completed";
                var data = root.GetProperty("data");
                if (data.GetArrayLength() > 0 && data[0].TryGetProperty("state", out var stateEl))
                    state = stateEl.GetString() ?? "Completed";

                var imageUrl = pickUrl(root);
                if (state == "Completed" && !string.IsNullOrEmpty(imageUrl))
                    return Download(imageUrl, file, dir);
                if (state is "Blocked" or "Error" or "Invalid") return null;
            }
            catch { }

            Thread.Sleep(700);
        }
        return null;
    }

    static string Download(string url, string file, string dir = null)
    {
        try
        {
            var target = dir ?? ArtDir;
            Directory.CreateDirectory(target);
            var bytes = Cdn.GetByteArrayAsync(url).GetAwaiter().GetResult();
            if (bytes.Length == 0) return null;
            File.WriteAllBytes(Path.Combine(target, file), bytes);
            return file;
        }
        catch
        {
            return null;
        }
    }

    /** Shared thumbnail downloader used by the avatar cache. */
    internal static string DownloadThumbnail(string url, string file, string dir) =>
        DownloadThumb(url, el => el.GetProperty("data")[0].TryGetProperty("imageUrl", out var link)
            ? link.GetString() : null, file, dir);

    /**
     * CDN client with a DNS fallback. On some networks (for example, where
     * Roblox is blocked) tr.rbxcdn.com stops resolving while other Roblox
     * edges are still reachable. The fallback connects to a reachable edge
     * address while keeping the original host for TLS and the Host header,
     * which the same Akamai edge serves correctly.
     */
    static readonly HttpClient Cdn = CreateCdnClient();

    static HttpClient CreateCdnClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            ConnectCallback = async (context, token) =>
            {
                var host = context.DnsEndPoint.Host;
                var port = context.DnsEndPoint.Port;

                try
                {
                    var own = await Dns.GetHostAddressesAsync(host, token);
                    var ownIp = own.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? own.FirstOrDefault();
                    if (ownIp != null)
                        return await Connect(ownIp, port, token);
                }
                catch { /* fall through to the alternate edge */ }

                foreach (var alt in new[] { "images.rbxcdn.com", "c0.rbxcdn.com" })
                {
                    try
                    {
                        var list = await Dns.GetHostAddressesAsync(alt, token);
                        var ip = list.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? list.FirstOrDefault();
                        if (ip != null) return await Connect(ip, port, token);
                    }
                    catch { }
                }

                throw new HttpRequestException("Could not resolve " + host);
            },
        };

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("RoManager/1.0");
        return client;
    }

    static async Task<Stream> Connect(IPAddress address, int port, CancellationToken token)
    {
        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(address, port), token);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /**
     * Re-fetches artwork for an existing slot whose images failed to download
     * the first time. Returns true when the entry gained a file.
     */
    public static bool RefreshArt(GameEntry entry)
    {
        if (entry == null) return false;
        var (fresh, err) = Resolve(entry.PlaceId);
        if (!string.IsNullOrEmpty(err)) return false;

        bool changed = false;
        if (!string.IsNullOrEmpty(fresh.IconFile) && !File.Exists(ArtPath(entry.IconFile) ?? ""))
        {
            entry.IconFile = fresh.IconFile;
            changed = true;
        }
        if (!string.IsNullOrEmpty(fresh.BannerFile) && !File.Exists(ArtPath(entry.BannerFile) ?? ""))
        {
            entry.BannerFile = fresh.BannerFile;
            changed = true;
        }
        if (string.IsNullOrEmpty(entry.UniverseId))
        {
            entry.UniverseId = fresh.UniverseId;
            changed = true;
        }
        return changed;
    }

    /**
     * Re-resolves a slot: refreshes the name, universe and artwork. Returns
     * false when the place could not be resolved (network or deleted game).
     */
    public static bool Refresh(GameEntry entry)
    {
        if (entry == null) return false;
        var (fresh, err) = Resolve(entry.PlaceId);
        if (!string.IsNullOrEmpty(err) || string.IsNullOrEmpty(fresh.Name)) return false;

        entry.Name = fresh.Name;
        entry.UniverseId = fresh.UniverseId;
        if (!string.IsNullOrEmpty(fresh.IconFile)) entry.IconFile = fresh.IconFile;
        if (!string.IsNullOrEmpty(fresh.BannerFile)) entry.BannerFile = fresh.BannerFile;
        return true;
    }

    /** Deletes cached artwork when a game is removed from the list. */
    public static void DeleteArt(GameEntry entry)
    {
        foreach (var file in new[] { entry.IconFile, entry.BannerFile })
        {
            try
            {
                if (!string.IsNullOrEmpty(file) && File.Exists(Path.Combine(ArtDir, file)))
                    File.Delete(Path.Combine(ArtDir, file));
            }
            catch { }
        }
    }
}
