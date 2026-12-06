namespace OpenWinter.Aurora.Resources;

/// <summary>
/// Portraits that are not rows of portraits.2da: picture files in the user's portraits folder and in the
/// <c>portraits</c> folder of each subscribed Steam Workshop item, and the po_ pictures of NWN:EE's NWSync cache. A portrait's resref is its file name without
/// the size letter (h, l, m, s, t) and extension, as the original names them (po_f_ae1_m.tga is po_f_ae1_).
/// </summary>
public static class CustomPortraits
{
    static readonly string[] Extensions = [".tga", ".dds", ".plt"];

    /// <summary>The folders searched, user folder first, then the Workshop items in id order.</summary>
    public static IEnumerable<string> Folders(GamePaths paths)
    {
        var user = paths.UserFolder("portraits");
        if (Directory.Exists(user)) yield return user;
        foreach (var item in paths.WorkshopItems())
            if (Path.Combine(item, "portraits") is var folder && Directory.Exists(folder)) yield return folder;
    }

    /// <summary>Distinct portrait resrefs in the folders, sorted, each short enough to name in a character (15 letters plus the size).</summary>
    public static IReadOnlyList<string> List(GamePaths paths)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var folder in Folders(paths))
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(folder); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
            foreach (var file in files)
                if (ResRef(Path.GetFileName(file)) is { } r) found.Add(r);
        }
        // And those of the NWSync content NWN:EE has downloaded.
        found.UnionWith(NwSync.Portraits(paths));
        return found.ToList();
    }

    /// <summary>The portrait resref of a file name, or null when it isn't a portrait picture.</summary>
    public static string? ResRef(string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!Extensions.Contains(ext)) return null;
        var stem = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();
        if (stem.Length < 2 || stem.Length > 16 || "hlmst".IndexOf(stem[^1]) < 0) return null;
        var r = stem[..^1];
        return r.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_') ? r : null;
    }
}
