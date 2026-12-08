namespace RoManager.App;

/**
 * Single source of truth for the version and repository links.
 *
 * The app version matches the release tag: 0.06 (tag v0.06),
 * not 0.5.0, so the UI and the release always show the same number.
 */
static class AppInfo
{
    public const string Version = "0.06";
    public const string RepoUrl = "https://github.com/as-des/RoManager";
    public const string ReleasesApi = "https://api.github.com/repos/as-des/RoManager/releases/latest";

    public static string DisplayVersion => "v" + Version;
}
