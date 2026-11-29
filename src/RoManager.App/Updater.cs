using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RoManager.App;

/** A GitHub release that can be downloaded and installed by the updater. */
sealed record UpdateRelease(
    string Tag,
    Version Version,
    string AssetName,
    string AssetUrl,
    string ChecksumsUrl);

/**
 * Downloads an official release archive from GitHub, verifies it against
 * sha256sums.txt and replaces the application files on the next launch.
 *
 * User data (vault, key file, session, UI settings, WebView2 profile and the
 * optional portable Chrome) is never overwritten by the update.
 */
static class Updater
{
    static readonly HttpClient Http = CreateHttp();

    /** Files that belong to the user and must survive an update. */
    static readonly string[] PreservedFiles =
    {
        "AccountData.json",
        "rom-key.json",
        "manager-session.json",
        "ui.json",
        "shader.json",
        "appearance.json",
        "dashboard.json",
        "rom.log",
    };

    /** Folders that belong to the user and must survive an update. */
    static readonly string[] PreservedFolders = { "wv2", "chrome-win64" };

    static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("RoManager/1.0");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    public static string CurrentVersion => AppInfo.Version;

    /** Reads the latest release and picks the Windows x64 archive. Null when absent. */
    public static async Task<UpdateRelease> FindLatestAsync(CancellationToken token = default)
    {
        using var response = await Http.GetAsync(AppInfo.ReleasesApi, token);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        var root = doc.RootElement;

        string tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() : null;
        var version = ParseVersion(tag);
        if (version == null) return null;

        string assetName = null;
        string assetUrl = null;
        string checksumsUrl = null;

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                string name = asset.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
                string url = asset.TryGetProperty("browser_download_url", out var urlEl) ? urlEl.GetString() : null;
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url)) continue;

                if (name.StartsWith("RoManager-win-x64-", StringComparison.OrdinalIgnoreCase) &&
                    name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    // Prefer the archive that matches the tag if several exist.
                    if (assetUrl == null || (!string.IsNullOrEmpty(tag) &&
                        name.Contains(tag, StringComparison.OrdinalIgnoreCase)))
                    {
                        assetName = name;
                        assetUrl = url;
                    }
                }
                else if (name.Equals("sha256sums.txt", StringComparison.OrdinalIgnoreCase))
                {
                    checksumsUrl = url;
                }
            }
        }

        if (assetUrl == null) return null;
        return new UpdateRelease(tag, version, assetName, assetUrl, checksumsUrl);
    }

    /**
     * Downloads and stages the update, then starts a detached script that waits
     * for this process to exit, copies the files and relaunches the app.
     */
    public static async Task InstallAsync(
        UpdateRelease release,
        IProgress<string> progress,
        CancellationToken token = default)
    {
        string work = Path.Combine(Path.GetTempPath(), "RoManager-update-" + release.Tag);
        try
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);

            string zipPath = Path.Combine(work, release.AssetName);
            progress.Report(Strings.I.F("settings.updateDownloading", 0));
            await DownloadAsync(release.AssetUrl, zipPath, progress, token);

            if (!string.IsNullOrEmpty(release.ChecksumsUrl))
            {
                progress.Report(Strings.I["settings.updateVerifying"]);
                await VerifyAsync(release, zipPath, token);
            }

            progress.Report(Strings.I["settings.updateExtracting"]);
            string extractDir = Path.Combine(work, "staging");
            Directory.CreateDirectory(extractDir);
            ZipFile.ExtractToDirectory(zipPath, extractDir, true);

            string source = FindAppRoot(extractDir);
            if (source == null)
                throw new InvalidDataException("The archive does not contain RoManager.exe.");

            progress.Report(Strings.I["settings.updateInstalling"]);
            string script = WriteApplyScript(work, source, AppContext.BaseDirectory.TrimEnd('\\'));
            StartApplyScript(script);

            // Give the script a moment to start before the process disappears.
            await Task.Delay(600, token);
        }
        catch
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
            throw;
        }
    }

    static async Task DownloadAsync(string url, string path, IProgress<string> progress, CancellationToken token)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();

        long total = response.Content.Headers.ContentLength ?? -1;
        await using var input = await response.Content.ReadAsStreamAsync(token);
        await using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);

        byte[] buffer = new byte[81920];
        long received = 0;
        int lastPercent = -1;
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), token)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), token);
            received += read;
            if (total <= 0) continue;
            int percent = (int)(received * 100 / total);
            if (percent == lastPercent || percent % 5 != 0) continue;
            lastPercent = percent;
            progress.Report(Strings.I.F("settings.updateDownloading", percent));
        }
    }

    static async Task VerifyAsync(UpdateRelease release, string zipPath, CancellationToken token)
    {
        string sums = await Http.GetStringAsync(release.ChecksumsUrl, token);
        string expected = null;
        foreach (var line in sums.Split('\n'))
        {
            var parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            if (parts[^1].TrimStart('*').Equals(release.AssetName, StringComparison.OrdinalIgnoreCase))
            {
                expected = parts[0].ToLowerInvariant();
                break;
            }
        }
        if (expected == null) return;

        await using var stream = File.OpenRead(zipPath);
        string actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, token)).ToLowerInvariant();
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The downloaded archive failed the SHA-256 check.");
    }

    static string FindAppRoot(string directory)
    {
        if (File.Exists(Path.Combine(directory, "RoManager.exe"))) return directory;
        foreach (var exe in Directory.EnumerateFiles(directory, "RoManager.exe", SearchOption.AllDirectories))
            return Path.GetDirectoryName(exe);
        return null;
    }

    static string WriteApplyScript(string work, string source, string destination)
    {
        string scriptPath = Path.Combine(work, "apply-update.cmd");
        // Keep the log outside the staging folder so it survives cleanup.
        string logPath = Path.Combine(Path.GetTempPath(), "RoManager-update.log");
        string exePath = Path.Combine(destination, "RoManager.exe");

        var files = string.Join(' ', PreservedFiles.Select(Quote));
        var folders = string.Join(' ', PreservedFolders.Select(f => Quote(Path.Combine(destination, f))));

        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("setlocal");
        sb.AppendLine($"set \"SRC={source}\"");
        sb.AppendLine($"set \"DST={destination}\"");
        sb.AppendLine($"set \"EXE={exePath}\"");
        sb.AppendLine($"set \"LOG={logPath}\"");
        sb.AppendLine($"set \"WORK={work}\"");
        sb.AppendLine($"set \"PID={Environment.ProcessId}\"");
        sb.AppendLine("echo [%date% %time%] waiting for PID %PID% > \"%LOG%\"");
        sb.AppendLine(":wait");
        sb.AppendLine("tasklist /FI \"PID eq %PID%\" /NH 2>nul | findstr /C:\"%PID%\" >nul");
        sb.AppendLine("if not errorlevel 1 (");
        sb.AppendLine("  timeout /t 1 /nobreak >nul");
        sb.AppendLine("  goto wait");
        sb.AppendLine(")");
        sb.AppendLine("echo [%date% %time%] copying >> \"%LOG%\"");
        sb.AppendLine($"robocopy \"%SRC%\" \"%DST%\" /E /R:2 /W:1 /NFL /NDL /NJH /NJS /XF {files} /XD {folders} >> \"%LOG%\" 2>&1");
        sb.AppendLine("if errorlevel 8 echo [%date% %time%] robocopy exit code %errorlevel% >> \"%LOG%\"");
        sb.AppendLine("echo [%date% %time%] restarting >> \"%LOG%\"");
        sb.AppendLine("cd /d \"%DST%\"");
        sb.AppendLine("start \"\" \"%EXE%\"");
        sb.AppendLine("start \"\" powershell -NoProfile -WindowStyle Hidden -Command \"Start-Sleep -Seconds 5; Remove-Item -LiteralPath '%WORK%' -Recurse -Force -ErrorAction SilentlyContinue\"");
        sb.AppendLine("endlocal");
        File.WriteAllText(scriptPath, sb.ToString(), Encoding.ASCII);
        return scriptPath;
    }

    static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    static void StartApplyScript(string scriptPath)
    {
        var info = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c \"" + scriptPath + "\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        Process.Start(info);
    }

    /** "v1.2.3-beta" -> Version(1,2,3). */
    public static Version ParseVersion(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim().TrimStart('v', 'V');
        int cut = trimmed.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut > 0) trimmed = trimmed[..cut];
        return Version.TryParse(trimmed, out var version) ? version : null;
    }
}
