using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The special abilities a class can put on a weapon, one table for every class: fork_weapability.2da. A row is an
/// ability: Label, Cost (as an enhancement bonus), Kind (0 any weapon, 1 melee, 2 melee that cuts or pierces, 3 melee that
/// cuts, 4 melee that bludgeons, 5 ranged), Align (1 not for evil owners, 2 not for good ones), Group (abilities of a group
/// replace or exclude one another), Type/SubType/CostValue/Param (an item property, Type empty for none), Flag (what the
/// engine does itself, <see cref="FlagSpeed"/> and the rest) and OnHit (a script run when a blow of the weapon hurts, like
/// <see cref="CombatSystem.OnHitScriptLocal"/>). The Flag numbers are each class's own (the Kensai's are <see cref="KensaiRules.FlagSpeed"/>
/// and the rest, whose burst and thundering rows also read Element/Die); the constants here are the Soulbow's.
/// <para>Each class that uses the table has a column of its own (Kensai, Soulbow, ...): the number of the bit that stands
/// for the ability in that class's mask, empty when the class can't choose it. What a character has chosen is kept as that
/// mask, so rows may be added and moved without touching a save. The tables the classes had before the shared one
/// (fork_kensai, fork_soulbow) numbered the bits by row: their row numbers are the values of the class's column, and while
/// fork_weapability.2da is missing, or has no such column, the old table is read as before.</para>
/// </summary>
public static class WeaponAbilities
{
    /// <summary>16 characters: a HAK of version V1.0 keeps no longer resrefs.</summary>
    public const string Table = "fork_weapability";
    /// <summary>The table's first name, too long for a V1.0 HAK; still read when <see cref="Table"/> is missing.</summary>
    public const string LongTable = "fork_weaponability";
    public const int FlagSpeed = 1, FlagVorpal = 2, FlagWounding = 3, FlagDisruption = 4, FlagBurst = 5, FlagSeeking = 6, FlagBane = 7, FlagForceBurst = 8;
    public const int OverBudget = -2, SameGroup = -3, NoSuchAbility = -4;
    public const int MaxBits = 31;

    /// <summary>A class's abilities, asked by bit as a table is by row.</summary>
    public sealed class Set
    {
        readonly TwoDA _table;
        readonly int[] _rows;

        internal Set(TwoDA table, int[] rows) { _table = table; _rows = rows; }

        /// <summary>One more than the highest bit in use.</summary>
        public int RowCount => _rows.Length;
        /// <summary>The row of the table behind a bit, or -1.</summary>
        public int Row(int bit) => bit >= 0 && bit < _rows.Length ? _rows[bit] : -1;
        public bool Has(int bit) => Row(bit) >= 0;
        public int GetInt(int bit, string column, int fallback) => Row(bit) is >= 0 and var row ? _table.GetInt(row, column, fallback) : fallback;
        public string Get(int bit, string column) => Row(bit) is >= 0 and var row ? _table.Get(row, column) : "";

        public bool Chosen(int mask, int bit) => bit < MaxBits && (mask & (1 << bit)) != 0 && Has(bit);

        public bool HasFlag(int mask, int flag)
        {
            if (mask == 0) return false;
            for (int i = 0; i < RowCount; i++) if (Chosen(mask, i) && GetInt(i, "Flag", 0) == flag) return true;
            return false;
        }

        public int Cost(int mask)
        {
            int total = 0;
            for (int i = 0; i < RowCount; i++) if (Chosen(mask, i)) total += GetInt(i, "Cost", 0);
            return total;
        }

        /// <summary>The OnHit scripts of the chosen abilities.</summary>
        public IEnumerable<string> HitScripts(int mask)
        {
            for (int i = 0; i < RowCount; i++)
                if (Chosen(mask, i) && Get(i, "OnHit") is { Length: > 0 } script) yield return script.ToLowerInvariant();
        }

        /// <summary>
        /// A whole choice against a budget of enhancement bonuses: what is left of it, or <see cref="NoSuchAbility"/> (a bit
        /// the class has no ability for), <see cref="SameGroup"/> (two of a group) or <see cref="OverBudget"/>.
        /// </summary>
        public int Plan(int mask, int budget)
        {
            if (mask < 0) return NoSuchAbility;
            var groups = new HashSet<int>();
            int cost = 0;
            for (int i = 0; i < MaxBits; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                if (!Has(i)) return NoSuchAbility;
                cost += GetInt(i, "Cost", 0);
                if (GetInt(i, "Group", 0) is > 0 and var group && !groups.Add(group)) return SameGroup;
            }
            return cost > budget ? OverBudget : budget - cost;
        }
    }

    /// <summary>
    /// The abilities of a class: the rows of fork_weapability.2da whose <paramref name="column"/> is filled, by the bit
    /// written there; without the table or the column, the rows of <paramref name="oldTable"/> by row number.
    /// </summary>
    public static Set Of(World w, string column, string? oldTable = null)
    {
        var t = Load(w);
        var rows = new List<int>();
        bool any = false;
        for (int i = 0; i < t.RowCount; i++)
        {
            int bit = t.GetInt(i, column, -1);
            if (bit is < 0 or >= MaxBits) continue;
            while (rows.Count <= bit) rows.Add(-1);
            if (rows[bit] < 0) rows[bit] = i;                       // the first row that claims a bit has it
            any = true;
        }
        if (any || oldTable == null) return new Set(t, rows.ToArray());
        var old = w.Resources.TwoDA(oldTable);
        return new Set(old, Enumerable.Range(0, Math.Min(old.RowCount, MaxBits)).ToArray());
    }

    /// <summary>
    /// fork_weapability.2da; while it is missing, the table under its first name, fork_weaponability.2da, or that name
    /// cut to 16 characters as a V1.0 HAK built before the rename keeps it (fork_weaponabili).
    /// </summary>
    public static TwoDA Load(World w)
    {
        foreach (var name in new[] { Table, LongTable, LongTable[..16] })
            if (w.Resources.TwoDA(name) is { RowCount: > 0 } t) return t;
        return w.Resources.TwoDA(Table);
    }

    /// <summary>Whether a weapon is of the Kind an ability asks for.</summary>
    public static bool Fits(WeaponStats s, int kind)
    {
        bool cuts = s.Type is 3 or 4 or 6, pierces = s.Type is 1 or 4 or 5, bludgeons = s.Type is 2 or 5 or 6;
        if (kind == 5) return s.Ranged;
        return kind == 0 || !s.Ranged && kind switch { 1 => true, 2 => cuts || pierces, 3 => cuts, 4 => bludgeons, _ => false };
    }

    /// <summary>The item property of an ability (bit of the set), or null when it has none.</summary>
    public static ItemProperty? Property(World w, Set set, int bit, string tag, int durationType = 2)
    {
        if (set.GetInt(bit, "Type", -1) is not (>= 0 and var type)) return null;
        var def = w.Resources.TwoDA("itempropdef");
        int param = set.GetInt(bit, "Param", -1);
        return new ItemProperty
        {
            Type = type, SubType = set.GetInt(bit, "SubType", -1), CostTable = def.GetInt(type, "CostTableResRef", -1), CostTableValue = set.GetInt(bit, "CostValue", -1),
            Param1 = param < 0 ? -1 : def.GetInt(type, "Param1ResRef", -1), Param1Value = param, DurationType = durationType, Tag = tag, OnItem = true,
        };
    }
}
