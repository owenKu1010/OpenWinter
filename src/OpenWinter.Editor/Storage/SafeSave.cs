using System.Security.Cryptography;

namespace OpenWinter.Editor.Storage;

/// <summary>A save that did not happen. The file on disk is as it was.</summary>
public sealed class SaveException(string message, string? leftover = null, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>The unfinished copy left beside the file for inspection, when there is one.</summary>
    public string? Leftover { get; } = leftover;
}

/// <summary>What a file looked like when it was opened, to notice someone else changing it.</summary>
public sealed record FileStamp(long Length, DateTime LastWriteUtc, string Sha256)
{
    public static FileStamp Of(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 20);
        string hash = Convert.ToHexString(SHA256.HashData(s));
        return new FileStamp(s.Length, File.GetLastWriteTimeUtc(path), hash);
    }

    /// <summary>True when the file still holds what was stamped. A touched but identical file counts as unchanged.</summary>
    public bool StillMatches(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != Length) return false;
        return info.LastWriteTimeUtc == LastWriteUtc || Of(path).Sha256 == Sha256;
    }
}

public sealed record SaveResult(FileStamp Stamp, string? Backup);

/// <summary>
/// Replaces a file without ever leaving it half-written: the new content goes to a temporary
/// file in the same folder, is checked, the old file is copied to a backup folder, and only
/// then does the new one take its place in a single step.
/// </summary>
public static class SafeSave
{
    /// <param name="path">The file to replace or create.</param>
    /// <param name="opened">The file as it was opened; null when creating or when overwriting is intended.</param>
    /// <param name="write">Writes the whole new content.</param>
    /// <param name="verify">Checks the written temporary file; throws to refuse the save.</param>
    /// <param name="keepBackups">How many backups to keep; zero makes none.</param>
    /// <param name="release">Lets go of the caller's own handles on the file: called before the in-use check and again before the swap.</param>
    public static SaveResult Save(string path, FileStamp? opened, Action<Stream> write, Action<string>? verify = null, int keepBackups = 10, Action? release = null)
    {
        path = Path.GetFullPath(path);
        bool exists = File.Exists(path);
        if (exists)
        {
            if (opened != null && !opened.StillMatches(path))
                throw new SaveException("The file was changed by another program since it was opened.");
            release?.Invoke();
            try
            {
                using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new SaveException("The file is in use by another program or cannot be written.", null, e);
            }
        }
        else if (opened != null) throw new SaveException("The file was removed since it was opened.");

        string dir = Path.GetDirectoryName(path)!;
        string temp = Path.Combine(dir, Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        try
        {
            using (var s = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20))
            {
                write(s);
                s.Flush(true);
            }
        }
        catch (Exception e)
        {
            TryDelete(temp);
            throw new SaveException("Writing the new file failed: " + e.Message, null, e);
        }
        try
        {
            verify?.Invoke(temp);
        }
        catch (Exception e)
        {
            throw new SaveException("The written file did not pass its check: " + e.Message, temp, e);
        }

        string? backup = null;
        try
        {
            if (exists && keepBackups > 0) backup = Backup(path, keepBackups);
            release?.Invoke();
            if (exists) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        catch (Exception e)
        {
            throw new SaveException("Putting the new file in place failed: " + e.Message, File.Exists(temp) ? temp : null, e);
        }
        return new SaveResult(FileStamp.Of(path), backup);
    }

    /// <summary>Copies the file into <c>&lt;name&gt;.bak</c> beside it, named by time, and drops the oldest beyond <paramref name="keep"/>.</summary>
    public static string Backup(string path, int keep)
    {
        string folder = path + ".bak";
        Directory.CreateDirectory(folder);
        string ext = Path.GetExtension(path);
        string stem = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        // Always numbered, so several saves within one second still sort oldest to newest by name.
        int n = Directory.GetFiles(folder, stem + "-*" + ext)
            .Select(f => int.TryParse(Path.GetFileNameWithoutExtension(f)[(stem.Length + 1)..], out int k) ? k : 0)
            .DefaultIfEmpty(0).Max() + 1;
        string target = Path.Combine(folder, $"{stem}-{n:000}{ext}");
        File.Copy(path, target);
        var old = Directory.GetFiles(folder, "*" + ext).OrderByDescending(f => f, StringComparer.Ordinal).Skip(keep);
        foreach (var f in old) TryDelete(f);
        return target;
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
