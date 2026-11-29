namespace RoManager.App;

/**
 * Single source of truth for the version and repository links.
 *
 * The app version matches the release tag: 0.04 (tag v0.04),
 * not 0.4.0, so the UI and the release always show the same number.
 */
static class AppInfo
{
    public const string Version = "0.04";
    public const string RepoUrl = "https://github.com/as-des/RoManager";
    public const string ReleasesApi = "https://api.github.com/repos/as-des/RoManager/releases/latest";

    public static string DisplayVersion => "v" + Version;
}
