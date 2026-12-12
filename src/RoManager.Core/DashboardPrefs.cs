using System.Globalization;
using System.Text.Json;

namespace RoManager.Core;

/**
 * Dashboard table preferences and the games mode switch.
 *
 * Stored unencrypted in dashboard.json next to the exe, like shader.json, so
 * the table looks the same on every launch and before the vault is unlocked.
 */
public static class DashboardPrefs
{
    public static bool ShowStatus { get; private set; } = true;
    /** Shows the live activity column (current game and last seen). */
    public static bool ShowActivity { get; private set; } = true;
    public static bool ShowLast { get; private set; } = true;
    public static bool ShowData { get; private set; } = true;
    /** Shows the account avatar column. */
    public static bool ShowAvatar { get; private set; } = true;
    /** Shows the Games tab on the dashboard. */
    public static bool GameMode { get; private set; }

    /** Pixel widths of the resizable columns. The name column uses the space
       that is left, so resizing one column never moves another one. */
    public static double WidthLabels { get; private set; } = 95;
    public static double WidthStatus { get; private set; } = 95;
    public static double WidthActivity { get; private set; } = 150;
    public static double WidthLast { get; private set; } = 130;
    public static double WidthData { get; private set; } = 90;
    public static double WidthTags { get; private set; } = 50;

    /** Optional columns in the canonical order used by the stored widths. */
    public static readonly string[] ColumnIds =
        { "labels", "status", "activity", "last", "data", "tags" };

    /** Every reorderable column, including the fixed-width favourite star. */
    public static readonly string[] OrderIds =
        { "labels", "status", "activity", "last", "data", "tags", "star" };

    /** Left-to-right order of the columns, saved as "status,activity,...". */
    public static string ColumnOrder { get; private set; } =
        "labels,status,activity,last,data,tags,star";

    public const double MinColumnWidth = 48;
    /** Older builds stored star weights; anything below this is migrated. */
    public const double MinStoredWidth = 48;

    /** Raised after the visible columns or the games mode changed. */
    public static event Action Changed;

    static string FilePath => Path.Combine(AppContext.BaseDirectory, "dashboard.json");

    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(FilePath));
            var root = doc.RootElement;
            if (root.TryGetProperty("showStatus", out var status) &&
                (status.ValueKind == JsonValueKind.True || status.ValueKind == JsonValueKind.False))
                ShowStatus = status.GetBoolean();
            if (root.TryGetProperty("showActivity", out var activity) &&
                (activity.ValueKind == JsonValueKind.True || activity.ValueKind == JsonValueKind.False))
                ShowActivity = activity.GetBoolean();
            if (root.TryGetProperty("showLast", out var last) &&
                (last.ValueKind == JsonValueKind.True || last.ValueKind == JsonValueKind.False))
                ShowLast = last.GetBoolean();
            if (root.TryGetProperty("showData", out var data) &&
                (data.ValueKind == JsonValueKind.True || data.ValueKind == JsonValueKind.False))
                ShowData = data.GetBoolean();
            if (root.TryGetProperty("showAvatar", out var avatar) &&
                (avatar.ValueKind == JsonValueKind.True || avatar.ValueKind == JsonValueKind.False))
                ShowAvatar = avatar.GetBoolean();
            if (root.TryGetProperty("gameMode", out var games) &&
                (games.ValueKind == JsonValueKind.True || games.ValueKind == JsonValueKind.False))
                GameMode = games.GetBoolean();

            WidthLabels = ReadWidth(root, "wLabels", WidthLabels);
            WidthStatus = ReadWidth(root, "wStatus", WidthStatus);
            WidthActivity = ReadWidth(root, "wActivity", WidthActivity);
            WidthLast = ReadWidth(root, "wLast", WidthLast);
            WidthData = ReadWidth(root, "wData", WidthData);
            WidthTags = ReadWidth(root, "wTags", WidthTags);

            if (root.TryGetProperty("colOrder", out var order) &&
                order.ValueKind == JsonValueKind.String)
                ColumnOrder = NormalizeOrder(order.GetString());
        }
        catch { /* corrupted file: use defaults */ }
    }

    /** Keeps only known column ids, drops duplicates and appends missing ones. */
    static string NormalizeOrder(string value)
    {
        var result = new List<string>();
        if (!string.IsNullOrWhiteSpace(value))
        {
            foreach (var part in value.Split(',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var id = part.ToLowerInvariant();
                if (OrderIds.Contains(id) && !result.Contains(id)) result.Add(id);
            }
        }
        foreach (var id in OrderIds)
            if (!result.Contains(id)) result.Add(id);
        return string.Join(",", result);
    }

    static double ReadWidth(JsonElement root, string name, double fallback)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            return fallback;
        var width = value.GetDouble();
        /* Star weights from older builds are tiny numbers, so they are replaced
           by the pixel defaults above. */
        return double.IsFinite(width) && width >= MinStoredWidth ? width : fallback;
    }

    public static void Save(bool showStatus, bool showActivity, bool showLast, bool showData,
        bool showAvatar, bool gameMode)
    {
        ShowStatus = showStatus;
        ShowActivity = showActivity;
        ShowLast = showLast;
        ShowData = showData;
        ShowAvatar = showAvatar;
        GameMode = gameMode;
        Write();
        Changed?.Invoke();
    }

    /** Persists new column widths without touching the visibility switches. */
    public static void SaveWidths(double labels, double status, double activity,
        double last, double data, double tags)
    {
        WidthLabels = Math.Max(MinColumnWidth, labels);
        WidthStatus = Math.Max(MinColumnWidth, status);
        WidthActivity = Math.Max(MinColumnWidth, activity);
        WidthLast = Math.Max(MinColumnWidth, last);
        WidthData = Math.Max(MinColumnWidth, data);
        WidthTags = Math.Max(MinColumnWidth, tags);
        Write();
    }

    /** Persists a new left-to-right order of the optional columns. */
    public static void SaveOrder(string order)
    {
        var normalized = NormalizeOrder(order);
        if (normalized == ColumnOrder) return;
        ColumnOrder = normalized;
        Write();
    }

    static void Write()
    {
        static string Num(double value) =>
            value.ToString("0.###", CultureInfo.InvariantCulture);

        try
        {
            File.WriteAllText(FilePath,
                "{\"showStatus\":" + (ShowStatus ? "true" : "false") +
                ",\"showActivity\":" + (ShowActivity ? "true" : "false") +
                ",\"showLast\":" + (ShowLast ? "true" : "false") +
                ",\"showData\":" + (ShowData ? "true" : "false") +
                ",\"showAvatar\":" + (ShowAvatar ? "true" : "false") +
                ",\"gameMode\":" + (GameMode ? "true" : "false") +
                ",\"colOrder\":\"" + ColumnOrder + "\"" +
                ",\"wLabels\":" + Num(WidthLabels) +
                ",\"wStatus\":" + Num(WidthStatus) +
                ",\"wActivity\":" + Num(WidthActivity) +
                ",\"wLast\":" + Num(WidthLast) +
                ",\"wData\":" + Num(WidthData) +
                ",\"wTags\":" + Num(WidthTags) + "}");
        }
        catch { }
    }
}
