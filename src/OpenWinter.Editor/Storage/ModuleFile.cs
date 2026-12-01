namespace OpenWinter.Editor.Storage;

/// <summary>
/// A module open for editing: the archive, the GFF resources that have been opened from it,
/// and the save that writes back only what changed.
/// </summary>
public sealed class ModuleFile : IDisposable
{
    readonly Dictionary<ErfItem, GffDocument> _open = new();

    public string Path { get; }
    public ErfArchive Archive { get; private set; }
    public FileStamp Stamp { get; private set; }

    ModuleFile(string path, ErfArchive archive, FileStamp stamp)
    {
        Path = path;
        Archive = archive;
        Stamp = stamp;
    }

    /// <summary>Opens a module. Throws <see cref="ErfFormatException"/> when it cannot be edited safely.</summary>
    public static ModuleFile Open(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        var stamp = FileStamp.Of(path);
        return new ModuleFile(path, ErfArchive.Open(path), stamp);
    }

    EncodingVerdict? _verdict;
    TextKind? _chosen;

    /// <summary>What the module's existing text is in; surveyed once, on first use.</summary>
    public EncodingVerdict Encoding => _verdict ??= ModuleEncoding.Survey(Archive);

    /// <summary>The encoding new and changed text is written in: the surveyed one unless the user chose another.</summary>
    public TextKind TextEncoding
    {
        get => _chosen ?? Encoding.Kind;
        set => _chosen = value;
    }

    /// <summary>
    /// Stored text for display. Each string is read as what its own bytes say it is; bytes
    /// valid as both Chinese code pages follow the module's encoding.
    /// </summary>
    public string Text(byte[] raw)
    {
        var kind = TextCodec.Detect(raw);
        if (kind == TextKind.GbkOrBig5) kind = TextEncoding == TextKind.Big5 ? TextKind.Big5 : TextKind.Gbk;
        return TextCodec.Decode(raw, kind);
    }

    /// <summary>A localized string for display: its own first text, else what the talk table gives, else empty.</summary>
    public string Text(GffLocString? loc, Func<uint, string?>? talk = null)
    {
        if (loc == null) return "";
        if (loc.Texts.Count > 0 && loc.Texts[0].Raw.Length > 0) return Text(loc.Texts[0].Raw);
        return loc.StrRef == 0xFFFFFFFF ? "" : talk?.Invoke(loc.StrRef) ?? "";
    }

    /// <summary>True when the bytes start like a GFF V3.2 file.</summary>
    public static bool LooksLikeGff(ReadOnlySpan<byte> data) => data.Length >= 56 && data.Slice(4, 4).SequenceEqual("V3.2"u8);

    /// <summary>
    /// The resource as an editable GFF tree; the same tree on every call. Throws
    /// <see cref="GffFormatException"/> when the resource cannot be edited safely.
    /// </summary>
    public GffDocument Gff(ErfItem item)
    {
        if (!_open.TryGetValue(item, out var doc)) _open[item] = doc = GffDocument.Load(Archive.Read(item));
        return doc;
    }

    /// <summary>The tree a resource is being edited as, when it has been opened; null otherwise.</summary>
    public GffDocument? Opened(ErfItem item) => _open.GetValueOrDefault(item);

    public bool Changed => Archive.Changed || _open.Values.Any(d => d.IsModified());

    /// <summary>
    /// Adds a resource to the module. Given the tree it was edited as before it was taken
    /// out, that tree is the resource's again. Throws when the name is taken or does not fit.
    /// </summary>
    public ErfItem AddResource(string name, ushort type, byte[] data, GffDocument? doc = null)
    {
        var item = Archive.Add(name, type, data);
        if (doc != null) _open[item] = doc;
        return item;
    }

    /// <summary>
    /// Takes a resource out of the module and gives what it held: its bytes as last edited,
    /// and the tree it was being edited as, if any. Null when there is no such resource.
    /// </summary>
    public (byte[] Data, GffDocument? Doc)? RemoveResource(string name, ushort type)
    {
        if (Archive.Find(name, type) is not { } item) return null;
        _open.Remove(item, out var doc);
        byte[] data = doc != null && doc.IsModified() ? doc.ToBytes() : Archive.Read(item);
        Archive.Remove(item);
        return (data, doc);
    }

    /// <summary>
    /// True for files the editor opens to look at only: the game's own campaign modules
    /// (<c>.nwm</c>), and files the system marks read-only.
    /// </summary>
    public bool ReadOnly =>
        System.IO.Path.GetExtension(Path).Equals(".nwm", StringComparison.OrdinalIgnoreCase)
        || (File.GetAttributes(Path) & FileAttributes.ReadOnly) != 0;

    /// <summary>True when the file name has characters outside ASCII, such module files have been seen to fail to save in play.</summary>
    public bool NameNeedsCare => System.IO.Path.GetFileName(Path).Any(c => c > 0x7E);

    /// <summary>Resources whose content differs from the file on disk.</summary>
    public List<ErfItem> ChangedItems()
    {
        Commit();
        return Archive.Items.Where(i => i.Changed).ToList();
    }

    void Commit()
    {
        foreach (var (item, doc) in _open)
            if (doc.IsModified()) Archive.Replace(item, doc.ToBytes());
    }

    /// <summary>
    /// Saves over the module: writes a temporary file, reads it back and compares every
    /// resource with what was meant to be written, backs the old file up, then swaps.
    /// </summary>
    public SaveResult Save(int keepBackups = 10) => SaveTo(Path, Stamp, keepBackups, reopen: true);

    /// <summary>Saves a copy elsewhere; this object keeps editing the original file.</summary>
    public SaveResult SaveCopy(string path, int keepBackups = 0) => SaveTo(path, null, keepBackups, reopen: false);

    SaveResult SaveTo(string path, FileStamp? opened, int keepBackups, bool reopen)
    {
        Commit();
        var result = SafeSave.Save(path, opened, s => Archive.WriteTo(s), Verify, keepBackups, Archive.ReleaseFile);
        if (reopen)
        {
            // The opened trees stay the same objects, so the edit history keeps working across a save.
            var docs = Archive.Items.Select(i => _open.GetValueOrDefault(i)).ToList();
            Archive.Dispose();
            Archive = ErfArchive.Open(Path);
            Stamp = result.Stamp;
            _open.Clear();
            for (int i = 0; i < docs.Count && i < Archive.Items.Count; i++)
            {
                if (docs[i] is not { } doc) continue;
                doc.Rebase(Archive.Read(Archive.Items[i]));
                _open[Archive.Items[i]] = doc;
            }
        }
        return result;
    }

    void Verify(string written)
    {
        using var check = ErfArchive.Open(written);
        if (check.FileType != Archive.FileType || check.Version != Archive.Version) throw new InvalidDataException("archive type differs");
        if (check.Items.Count != Archive.Items.Count) throw new InvalidDataException($"{check.Items.Count} resources written, {Archive.Items.Count} expected");
        for (int i = 0; i < check.Items.Count; i++)
        {
            ErfItem want = Archive.Items[i], got = check.Items[i];
            if (want.Type != got.Type || !want.NameRaw.AsSpan().SequenceEqual(got.NameRaw)) throw new InvalidDataException($"resource {i} is '{got.Name}', expected '{want.Name}'");
            var data = check.Read(got);
            if (!data.AsSpan().SequenceEqual(Archive.Read(want))) throw new InvalidDataException($"resource '{want.Name}' reads back differently");
            if (want.Changed && LooksLikeGff(data)) GffDocument.Load(data);
        }
    }

    public void Dispose() => Archive.Dispose();
}
