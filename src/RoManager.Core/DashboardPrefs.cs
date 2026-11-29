using System.Text.Json;

namespace RoManager.Core;

/**
 * Dashboard table preferences: which optional columns are visible.
 *
 * Stored unencrypted in dashboard.json next to the exe, like shader.json,
 * so the table looks the same on every launch and before the vault is unlocked.
 */
public static class DashboardPrefs
{
    public static bool ShowStatus { get; private set; } = true;
    public static bool ShowLast { get; private set; } = true;
    public static bool ShowData { get; private set; } = true;

    /** Raised after the visible columns changed. */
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
            if (root.TryGetProperty("showLast", out var last) &&
                (last.ValueKind == JsonValueKind.True || last.ValueKind == JsonValueKind.False))
                ShowLast = last.GetBoolean();
            if (root.TryGetProperty("showData", out var data) &&
                (data.ValueKind == JsonValueKind.True || data.ValueKind == JsonValueKind.False))
                ShowData = data.GetBoolean();
        }
        catch { /* corrupted file: use defaults */ }
    }

    public static void Save(bool showStatus, bool showLast, bool showData)
    {
        ShowStatus = showStatus;
        ShowLast = showLast;
        ShowData = showData;
        try
        {
            File.WriteAllText(FilePath,
                "{\"showStatus\":" + (showStatus ? "true" : "false") +
                ",\"showLast\":" + (showLast ? "true" : "false") +
                ",\"showData\":" + (showData ? "true" : "false") + "}");
        }
        catch { }
        Changed?.Invoke();
    }
}
