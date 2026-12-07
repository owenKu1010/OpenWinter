using System.Runtime.CompilerServices;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Where a spell comes from (request 501), so the bazaar can shelve scrolls as the original game's, PRC8's or this game's own: <c>"nwn"</c>, <c>"prc8"</c> or <c>"ow"</c>.
/// <para>
/// By the data, in this order: (1) the module's own table <c>fork_spellorigin.2da</c> (First, Last, Origin; the first row holding the spell's row wins);
/// (2) a spell with a row in the base game's spells.2da (the KEY/BIF layers of the install, expansions and patch included) is "nwn";
/// (3) when the module has two or more other layers with a spells.2da (the PRC8 hak and what this game adds on top), a row in the lowest of them is "prc8" and a
/// row only the higher ones have is "ow"; (4) with one layer (PRC8 and this game's rows in one table) a row from <see cref="OwFirst"/> up is "ow", any other "prc8"
/// (and without a layer a row the base game lacks is "ow": it came from a loose override). A row is "there" when its Label is not blank.
/// </para>
/// </summary>
public static class ForkSpellOrigin
{
    public const string Table = "fork_spellorigin";
    public const string Nwn = "nwn", Prc8 = "prc8", Ow = "ow";

    /// <summary>The first spells.2da row this game's own spells use when PRC8's and ours are in one table (the registry of row numbers gives its authors 19500 and up; PRC8's own table ends at 19396).</summary>
    public const int OwFirst = 19500;

    sealed class Layers
    {
        public IResourceSource[] Seen = Array.Empty<IResourceSource>();
        public HashSet<int>? Base;
        public HashSet<int>? Prc;
        public int Others;
    }

    static readonly ConditionalWeakTable<World, Layers> Cache = new();

    /// <summary>"nwn", "prc8" or "ow" for a spells.2da row, "" for a row the table does not have.</summary>
    public static string Of(World w, int spell)
    {
        if (spell < 0) return "";
        var own = w.Resources.TwoDA(Table);
        for (int r = 0; r < own.RowCount; r++)
            if (spell >= own.GetInt(r, "First", int.MaxValue) && spell <= own.GetInt(r, "Last", int.MinValue) && own.Get(r, "Origin").Trim().ToLowerInvariant() is { Length: > 0 } origin)
                return origin;
        var t = w.Resources.TwoDA("spells");
        if (spell >= t.RowCount || t.Get(spell, "Label").Length == 0) return "";
        var layers = Read(w);
        if (layers.Base?.Contains(spell) == true) return Nwn;
        if (layers.Others >= 2) return layers.Prc?.Contains(spell) == true ? Prc8 : Ow;
        return spell >= OwFirst || layers.Others == 0 ? Ow : Prc8;
    }

    static readonly ConditionalWeakTable<World, Dictionary<string, (HashSet<int> Base, HashSet<int> Lowest, int Others)>> OtherTables = new();

    /// <summary>The same by data for a row of another table (the cheat console's feat list): the base game's, PRC8's or this game's own.</summary>
    public static string OfRow(World w, string table, int row)
    {
        var known = OtherTables.GetValue(w, _ => new());
        if (!known.TryGetValue(table, out var found))
        {
            var key = ResKey.Of(table, ResType.TwoDA);
            var sources = w.Resources.Sources.ToArray();
            var baseGame = sources.Where(s => s is KeyBifSource && s.Contains(key)).ToList();
            var others = sources.Where(s => s is not KeyBifSource && s.Contains(key)).ToList();
            known[table] = found = (baseGame.Count > 0 ? Rows(baseGame[0].Read(key)) : new(), others.Count > 0 ? Rows(others[^1].Read(key)) : new(), others.Count);
        }
        if (found.Base.Contains(row)) return Nwn;
        if (found.Others >= 2) return found.Lowest.Contains(row) ? Prc8 : Ow;
        return found.Others == 0 ? Ow : Prc8;
    }

    static Layers Read(World w)
    {
        var sources = w.Resources.Sources.ToArray();
        var layers = Cache.GetOrCreateValue(w);
        if (layers.Seen.SequenceEqual(sources) && layers.Base != null) return layers;
        var key = ResKey.Of("spells", ResType.TwoDA);
        var baseGame = sources.Where(s => s is KeyBifSource && s.Contains(key)).ToList();
        var others = sources.Where(s => s is not KeyBifSource && s.Contains(key)).ToList();
        layers.Seen = sources;
        layers.Others = others.Count;
        layers.Base = baseGame.Count > 0 ? Rows(baseGame[0].Read(key)) : new HashSet<int>();
        layers.Prc = others.Count > 0 ? Rows(others[^1].Read(key)) : new HashSet<int>();
        return layers;
    }

    /// <summary>The rows of a 2DA file whose Label is not blank (a scan of the text: the tables run to 20000 rows, and only this is wanted).</summary>
    public static HashSet<int> Rows(byte[]? file)
    {
        var rows = new HashSet<int>();
        if (file == null) return rows;
        var lines = Encoding.Latin1.GetString(file).Split('\n');
        int label = 0, start = 1;
        for (; start < lines.Length; start++)
        {
            string line = lines[start].Trim();
            if (line.Length == 0 || line.StartsWith("DEFAULT", StringComparison.OrdinalIgnoreCase)) continue;
            var cols = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            label = Math.Max(0, Array.FindIndex(cols, c => c.Equals("Label", StringComparison.OrdinalIgnoreCase)));
            start++;
            break;
        }
        for (int i = start; i < lines.Length; i++)
        {
            var cols = lines[i].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (cols.Length <= label + 1 || !int.TryParse(cols[0], out int row)) continue;
            if (cols[label + 1] != "****") rows.Add(row);
        }
        return rows;
    }

    /// <summary>The spells.2da row of the first Cast Spell property of an item (a scroll, wand, potion...), or -1.</summary>
    public static int SpellOf(World w, Item item)
    {
        var cast = item.Properties.FirstOrDefault(p => p.Valid && p.Type == Inventory.ItemRules.PropCastSpell);
        return cast == null ? -1 : w.Resources.TwoDA("iprp_spells").GetInt(cast.SubType, "SpellIndex", -1);
    }
}
