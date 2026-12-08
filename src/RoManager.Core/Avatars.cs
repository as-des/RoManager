namespace RoManager.Core;

/**
 * Caches account avatars next to the exe and keeps the account row's file name.
 *
 * Roblox renders thumbnails asynchronously, so the shared downloader polls
 * until the image is ready. Failures are not fatal: the row falls back to a
 * neutral placeholder and the next reload tries again.
 */
public static class AvatarCatalog
{
    public static string Dir => Path.Combine(AppContext.BaseDirectory, "AvatarArt");

    public static string PathFor(string file) =>
        string.IsNullOrEmpty(file) ? null : Path.Combine(Dir, file);

    public static bool HasFile(AccountInfo account)
    {
        if (account == null || account.UserId <= 0) return false;
        var path = PathFor(account.AvatarFile);
        return !string.IsNullOrEmpty(path) && File.Exists(path);
    }

    /** Downloads the avatar when it is missing; returns true when the cache changed. */
    public static bool Refresh(AccountInfo account)
    {
        if (account == null || account.UserId <= 0) return false;
        if (HasFile(account)) return false;

        var file = $"u{account.UserId}.png";
        var existing = Path.Combine(Dir, file);
        if (File.Exists(existing))
        {
            account.AvatarFile = file;
            return true;
        }

        var downloaded = GameCatalog.DownloadThumbnail(
            "https://thumbnails.roblox.com/v1/users/avatar-headshot" +
            $"?userIds={account.UserId}&size=48x48&format=Png&isCircular=true",
            file,
            Dir);
        if (string.IsNullOrEmpty(downloaded)) return false;
        account.AvatarFile = downloaded;
        return true;
    }

    /** Drops the cached image so the next reload fetches a fresh one. */
    public static void Invalidate(AccountInfo account)
    {
        if (account == null) return;
        var path = PathFor(account.AvatarFile);
        try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); }
        catch { }
        account.AvatarFile = "";
    }

    /** Removes the avatar of a deleted account. */
    public static void Delete(AccountInfo account)
    {
        if (account == null) return;
        var path = PathFor(account.AvatarFile);
        try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); }
        catch { }
        account.AvatarFile = "";
    }
}
