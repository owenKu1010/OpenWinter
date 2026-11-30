using System.Text;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Aurora.Resources;

/// <summary>
/// Optional content (a fork addition): a module can use another pack's models when the player has it, and go without
/// when they don't. Its fork_optional.2da has one row per piece: ModelHak (the hak with the models), TableHak (haks
/// that may hold the table, newest first, separated by semicolons), Table (a 2da name) and From, To (the rows to take
/// from it). With both haks found, those rows fill the module's blank rows of that table and the model hak is searched
/// after everything else, so it only adds names and never replaces any. Nothing of the pack ships with the module.
/// </summary>
public sealed partial class ResMan
{
    const string SteamApp = "704450";

    /// <summary>The optional haks this manager looked for and didn't find.</summary>
    public readonly List<string> MissingOptional = new();

    /// <summary>The path of an optional hak: the usual hak folders, then the Steam Workshop subscriptions; null if absent.</summary>
    public string? FindOptionalHak(string name)
    {
        var usual = Paths.Hak(name);
        if (File.Exists(usual)) return usual;
        if (!GamePaths.IsPlainName(name)) return null;
        var workshop = Path.GetFullPath(Path.Combine(Paths.GameRoot, "..", "..", "workshop", "content", SteamApp));
        if (!Directory.Exists(workshop)) return null;
        foreach (var item in Directory.GetDirectories(workshop))
            if (GamePaths.Find(Path.Combine(item, "hak"), name + ".hak") is { } found) return found;
        return null;
    }

    /// <summary>
    /// Steam Workshop subscriptions as loose content: every item's <c>override\</c> folder is added as a source.
    /// Added right after the user's own override, so the player's own files still win, but workshop content beats
    /// the base game. Items without an override folder (hak- or module-only subscriptions) add nothing here.
    /// </summary>
    // FORK(zh-content): 分叉新增，见 FORK_ZH.md。
    public void AddWorkshopOverride()
    {
        foreach (var item in WorkshopItems())
        {
            var ov = Path.Combine(item, "override");
            if (Directory.Exists(ov)) Add(new DirectorySource(ov));
        }
    }

    /// <summary>steamapps\workshop\content\704450 item folders, sorted for a stable source order.</summary>
    IEnumerable<string> WorkshopItems()
    {
        var workshop = Path.GetFullPath(Path.Combine(Paths.GameRoot, "..", "..", "workshop", "content", SteamApp));
        if (!Directory.Exists(workshop)) return Array.Empty<string>();
        var items = Directory.GetDirectories(workshop);
        Array.Sort(items, StringComparer.Ordinal);
        return items;
    }

    /// <summary>Applies fork_optional.2da; does nothing for a module without one.</summary>
    public void AddOptionalContent()
    {
        var list = TwoDA("fork_optional");
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < list.RowCount; i++)
        {
            string models = list.Get(i, "ModelHak"), name = list.Get(i, "Table");
            int from = list.GetInt(i, "From", -1), to = list.GetInt(i, "To", -1);
            if (models.Length == 0 || name.Length == 0 || from < 0 || to < from) continue;
            var modelPath = FindOptionalHak(models);
            var tablePath = list.Get(i, "TableHak").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(FindOptionalHak).FirstOrDefault(p => p != null);
            if (modelPath == null || tablePath == null) { MissingOptional.Add(models); continue; }
            if (Read(name, ResType.TwoDA) is not { } ours) continue;
            byte[]? theirs;
            using (var pack = new ErfSource(tablePath)) theirs = pack.Read(ResKey.Of(name, ResType.TwoDA));
            if (theirs == null) continue;
            AddFirst(new OneTable(name, Formats.TwoDA.Graft(Formats.TwoDA.Parse(ours), Formats.TwoDA.Parse(theirs), from, to)));
            _twoDAs.TryRemove(name, out _);
            if (added.Add(models)) Add(new ErfSource(modelPath));
        }
    }

    /// <summary>One 2da held in memory.</summary>
    sealed class OneTable(string name, byte[] data) : IResourceSource
    {
        readonly ResKey _key = ResKey.Of(name, ResType.TwoDA);
        public string Description => "optional content: " + name;
        public bool Contains(ResKey key) => key.Equals(_key);
        public byte[]? Read(ResKey key) => key.Equals(_key) ? data : null;
        public IEnumerable<ResKey> Keys => [_key];
    }
}
