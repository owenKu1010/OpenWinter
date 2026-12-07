using System.Globalization;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Bonus types for effects and item properties (request 76; PHB "Combining Magical Effects", tabletop rules only): of bonuses of one
/// type to one number (an ability, a saving throw, a skill, an attack roll) only the largest counts, except dodge, circumstance and
/// untyped bonuses, which add up over different sources (one source never counts twice). Bonuses of different types add up.
/// <para>What types a bonus: an effect marked with <see cref="MarkEffect"/> (the script's OW_EffectBonusType); else the spell it comes
/// from, by <c>fork_bonus_type.2da</c> (Spell, Type, Stat; Stat Ability, Skill, Save or Attack narrows the row, **** is any); an item
/// property by the optional <c>itempropdef.2da</c> column ForkBonusType, else enhancement (with the item no-stack rule on, as
/// before). A bonus nothing types keeps the old rules (one spell's the largest, the rest added), and a creature's own skin and
/// weapons stay as they were. The scripts' <c>Grant</c> bonuses, which were always typed, are counted against what effects and items
/// of the same type already give (<see cref="Pool.Have"/>). An NWNX NoStack rule that is set stays in charge of its kind.</para>
/// </summary>
public static class ForkBonusTypes
{
    public const string Table = "fork_bonus_type", ItemColumn = "ForkBonusType", Mark = "OW_BT:";
    public const string Ability = "Ability", Skill = "Skill", Save = "Save", Attack = "Attack", ArmorClass = "AC", Damage = "Damage", Speed = "Speed";
    public const string Morale = "morale";

    /// <summary>A morale bonus on a pacified creature: it doesn't count while that lasts (request 578 item 7).</summary>
    public static bool Calmed(World w, Creature c, Effect e, string stat) => Combat.ForkPacified.Is(c) && OfEffect(w, e, stat) == Morale;

    static bool On(World w) => Combat.ForkClassRules.Pnp(w);

    /// <summary>The types of armour class the game already keeps apart (armour, shield, natural, deflection, dodge): the AC code counts them itself.</summary>
    public static bool NativeAc(string type) => type is "armor" or "shield" or "natural" or "deflection" or "dodge";

    /// <summary>Do bonuses of this type add up over different sources.</summary>
    public static bool Adds(string type) => type is "dodge" or "circumstance" or "untyped";

    public static string Clean(string type) => type.Trim().ToLowerInvariant();

    /// <summary>The effect (and every one linked to it) marked as giving bonuses of this type; null when the type is not one of the book's.</summary>
    public static Effect? MarkEffect(Effect e, string type)
    {
        type = Clean(type);
        return ForkBonuses.IsType(type) ? e.With(x => x.Strings[3] = Mark + type) : null;
    }

    sealed class Cache { public required Aurora.Formats.TwoDA Source; public readonly Dictionary<(int Spell, string Stat), string> Types = new(); }
    static readonly ConditionalWeakTable<World, Cache> Caches = new();

    static Cache Of(World w)
    {
        var t = w.Resources.TwoDA(Table);
        if (Caches.TryGetValue(w, out var c) && ReferenceEquals(c.Source, t)) return c;
        c = new Cache { Source = t };
        for (int r = 0; r < t.RowCount; r++)
        {
            string type = Clean(t.Get(r, "Type"));
            int spell = t.GetInt(r, "Spell", -1);
            if (spell < 0 || !ForkBonuses.IsType(type)) continue;
            string stat = Array.IndexOf(t.Columns, "Stat") >= 0 ? t.Get(r, "Stat") : "";
            c.Types[(spell, stat.Length == 0 || stat == "****" ? "" : stat.ToLowerInvariant())] = type;
        }
        Caches.AddOrUpdate(w, c);
        return c;
    }

    /// <summary>The type an effect's bonus is of for this kind of number, or null when nothing says (the old rules).</summary>
    public static string? OfEffect(World w, Effect e, string stat)
    {
        if (e.Strings.Length > 3 && e.Strings[3] is { } s && s.StartsWith(Mark, StringComparison.Ordinal)) return s[Mark.Length..];
        if (e.SpellId < 0) return null;
        var c = Of(w);
        if (c.Types.Count == 0) return null;
        return c.Types.TryGetValue((e.SpellId, stat.ToLowerInvariant()), out var t) || c.Types.TryGetValue((e.SpellId, ""), out t) ? t : null;
    }

    /// <summary>The type an item property's bonus is of: its itempropdef column ForkBonusType, else enhancement when <paramref name="byDefault"/>.</summary>
    public static string? OfProperty(World w, ItemProperty p, bool byDefault)
    {
        var t = w.Resources.TwoDA("itempropdef");
        if (Array.IndexOf(t.Columns, ItemColumn) >= 0 && p.Type >= 0 && p.Type < t.RowCount)
        {
            string cell = Clean(t.Get(p.Type, ItemColumn));
            if (ForkBonuses.IsType(cell)) return cell;
        }
        return byDefault ? "enhancement" : null;
    }

    /// <summary>The bonuses of one number, by type; a pool exists only under the tabletop rules.</summary>
    public sealed class Pool
    {
        readonly Dictionary<string, List<(string Source, int Value)>> _by = new();
        int _n;

        /// <summary>One bonus: of this type, from this source (a spell, an item) or null for one of its own.</summary>
        public void Add(string type, string? source, int value)
        {
            if (!_by.TryGetValue(type, out var list)) _by[type] = list = new();
            list.Add((source ?? "e" + _n++, value));
        }

        public bool Empty => _by.Count == 0;

        /// <summary>What the typed bonuses come to: the largest of each type, the sources of a type that adds counted once each.</summary>
        public int Total => _by.Sum(kv => Adds(kv.Key) ? kv.Value.GroupBy(s => s.Source).Sum(g => g.Max(x => x.Value)) : kv.Value.Max(x => x.Value));

        /// <summary>What the bonuses of this type already give (the largest), for the scripts' Grant bonuses to count against; 0 for a type that adds.</summary>
        public int Have(string type) => !Adds(type) && _by.TryGetValue(type, out var list) ? list.Max(x => x.Value) : 0;
    }

    public static Func<string, int>? HaveFn(Pool? p) => p == null ? null : p.Have;

    /// <summary>A pool for the tabletop rules (null elsewhere, and null when an NWNX NoStack rule rules the kind).</summary>
    public static Pool? NewPool(World w, bool penalty, bool ruled) => penalty || ruled || !On(w) ? null : new Pool();

    public static string SourceOf(Effect e) => e.SpellId >= 0 ? "s" + e.SpellId.ToString(CultureInfo.InvariantCulture) : "e" + e.UniqueId.ToString(CultureInfo.InvariantCulture);
}
