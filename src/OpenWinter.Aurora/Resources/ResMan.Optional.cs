using System.Text;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Aurora.Resources;

/// <summary>
/// Optional content (a fork addition): a module can use another pack's models when the player has it, and go without
/// when they don't. Its fork_optional.2da has one row per piece: ModelHak (the haks with the models, separated by
/// semicolons; all must be there), TableHak (haks that may hold the table, newest first, separated by semicolons),
/// Table (a 2da name) and From, To (the rows to take from it). With the haks found, those rows fill the module's blank
/// rows of that table and the model haks are searched after everything else, so they only add names and never replace
/// any. A row without a Table only adds its haks. PartRename (requests 275, 284) "y:q" serves the haks' part models and
/// textures p?y&lt;digit&gt;… under p?q&lt;digit&gt;… instead, "e:+200" or "footl016&gt;footl216" moves their part numbers
/// (<see cref="RenamedParts"/>). Nothing of the pack ships with the module.
/// </summary>
public sealed partial class ResMan
{
    /// <summary>The optional haks this manager looked for and didn't find.</summary>
    public readonly List<string> MissingOptional = new();

    /// <summary>The path of an optional hak, wherever <see cref="GamePaths.Hak"/> finds it; null if absent.</summary>
    public string? FindOptionalHak(string name) => Paths.Hak(name) is var path && File.Exists(path) ? path : null;

    /// <summary>Applies fork_optional.2da; does nothing for a module without one.</summary>
    public void AddOptionalContent()
    {
        var list = TwoDA("fork_optional");
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Rows of one table are merged one after another and the result mounted once; each pack table is parsed once.
        var merged = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var packTables = new Dictionary<(string, string), Formats.TwoDA?>();
        for (int i = 0; i < list.RowCount; i++)
        {
            string models = list.Get(i, "ModelHak"), name = list.Get(i, "Table"), rename = list.Get(i, "PartRename").Trim().ToLowerInvariant();
            int from = list.GetInt(i, "From", -1), to = list.GetInt(i, "To", -1);
            var haks = models.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (haks.Length == 0 || name.Length > 0 && (from < 0 || to < from)) continue;
            var paths = haks.Select(FindOptionalHak).ToArray();
            string? tablePath = name.Length == 0 ? null
                : list.Get(i, "TableHak").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(FindOptionalHak).FirstOrDefault(p => p != null);
            if (paths.Contains(null) || name.Length > 0 && tablePath == null) { MissingOptional.Add(models); continue; }
            if (tablePath != null)
            {
                if (!merged.TryGetValue(name, out var ours) && (ours = Read(name, ResType.TwoDA)) == null) continue;
                if (!packTables.TryGetValue((tablePath, name.ToLowerInvariant()), out var theirs))
                {
                    using var pack = new ErfSource(tablePath);
                    theirs = pack.Read(ResKey.Of(name, ResType.TwoDA)) is { } b ? Formats.TwoDA.Parse(b) : null;
                    packTables[(tablePath, name.ToLowerInvariant())] = theirs;
                }
                if (theirs == null) continue;
                merged[name] = Formats.TwoDA.Graft(Formats.TwoDA.Parse(ours), theirs, from, to);
            }
            foreach (var path in paths)
                if (added.Add(path + "|" + rename))
                    Add(rename.Length == 0 ? new ErfSource(path!) : new RenamedParts(new ErfSource(path!), rename));
        }
        foreach (var (name, data) in merged)
        {
            AddFirst(new OneTable(name, data));
            _twoDAs.TryRemove(name, out _);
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
