using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 335 (soulmelds and the like): what a script grants a creature under a source, as <see cref="Rules.ForkBonuses.Grant"/>
/// does with numbers, given again to replace, taken back with <see cref="Revoke"/> ("name/" for every source that begins so).
/// Not saved: whoever grants it grants it again after a load. Both rule sets.
/// Retaliation: when a melee blow of an adjacent attacker lands on the creature (a reach weapon's from afar doesn't), the
/// attacker takes the dice in damage of the type (DAMAGE_TYPE_*): a mantle of flame.
/// Natural attack: a fork_natural.2da row joins the creature's natural attacks as if its race had it (its Race, Feat and
/// Class columns are not asked), with more dice of its die: a totemist's bite.
/// </summary>
public static class ForkCombatGrants
{
    public sealed record Retaliation(int Count, int Faces, int DamageType);
    public sealed record Natural(int Row, int ExtraDice, NaturalSpec? Spec = null);

    /// <summary>
    /// A natural attack given as a spec, with no fork_natural row (request 626): BaseItem a baseitems.2da creature weapon (bite 70 ...), Count of them a
    /// round, NumDice d Die damage, Secondary (-5 and half Strength), AttackBonus and DamageBonus (equal: an enhancement bonus), Armed how many also
    /// strike beside held weapons, EnergyDice d EnergyDie more damage of EnergyType (iprp_damagetype row; -1 none), StrHalves its Strength in halves (0: the usual).
    /// </summary>
    public sealed record NaturalSpec(int BaseItem, int Count, int NumDice, int Die, bool Secondary = false, int AttackBonus = 0, int DamageBonus = 0,
        int EnergyDice = 0, int EnergyDie = 0, int EnergyType = -1, int Armed = 0, int StrHalves = 0, int AllEnergy = 0);

    sealed class Held
    {
        public readonly Dictionary<string, Retaliation> Retaliations = new(StringComparer.Ordinal);
        public readonly Dictionary<string, Natural> Naturals = new(StringComparer.Ordinal);
    }

    static readonly ConditionalWeakTable<Creature, Held> All = new();

    static bool BadSource(string source) => source.Length is 0 or > Rules.ForkBonuses.MaxSourceLength || source.EndsWith('/');

    /// <summary>Retaliation of <paramref name="count"/>d<paramref name="faces"/> damage of <paramref name="damageType"/>; count 0 takes it back. False when the arguments are bad.</summary>
    public static bool GrantRetaliation(Creature c, string source, int count, int faces, int damageType)
    {
        if (BadSource(source) || count < 0 || count > 100 || faces is < 1 or > 1000 || damageType <= 0) return false;
        var held = All.GetOrCreateValue(c);
        if (count == 0) held.Retaliations.Remove(source);
        else held.Retaliations[source] = new(count, faces, damageType);
        return true;
    }

    /// <summary>A fork_natural row as a natural attack, with <paramref name="extraDice"/> more dice; row -1 takes it back.</summary>
    public static bool GrantNatural(World w, Creature c, string source, int row, int extraDice = 0)
    {
        if (BadSource(source) || row >= w.Resources.TwoDA(NaturalWeapons.Table).RowCount || extraDice is < 0 or > 50) return false;
        var held = All.GetOrCreateValue(c);
        if (row < 0) held.Naturals.Remove(source);
        else held.Naturals[source] = new(row, extraDice);
        w.MarkChanged(c);
        return true;
    }

    /// <summary>A natural attack from a spec (see <see cref="NaturalSpec"/>); null takes the source's back. False when the arguments are bad.</summary>
    public static bool GrantNaturalSpec(World w, Creature c, string source, NaturalSpec? spec)
    {
        if (BadSource(source)) return false;
        if (spec != null && (spec.Count is < 0 or > 20 || spec.NumDice is < 0 or > 50 || spec.Die is < 1 or > 100 || spec.AttackBonus is < 0 or > 20 || spec.DamageBonus is < 0 or > 10
            || spec.EnergyDice is < 0 or > 50 || spec.EnergyDice > 0 && spec.EnergyDie < 1 || spec.Armed is < 0 or > 10 || spec.StrHalves is < 0 or > 4
            || spec.BaseItem < 0 || spec.BaseItem >= w.Resources.TwoDA("baseitems").RowCount)) return false;
        var held = All.GetOrCreateValue(c);
        if (spec == null) held.Naturals.Remove(source);
        else held.Naturals[source] = new(-1, 0, spec);
        w.MarkChanged(c);
        return true;
    }

    /// <summary>Whether a natural attack is held from a source that begins so.</summary>
    internal static bool HasSource(Creature c, string prefix) =>
        All.TryGetValue(c, out var held) && held.Naturals.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>Takes back what a source granted here ("name/" for every source that begins so). False when there was nothing.</summary>
    public static bool Revoke(Creature c, string source)
    {
        if (!All.TryGetValue(c, out var held)) return false;
        bool Match(string s) => source.EndsWith('/') ? s.StartsWith(source, StringComparison.Ordinal) : s == source;
        int n = 0;
        foreach (var k in held.Retaliations.Keys.Where(Match).ToList()) n += held.Retaliations.Remove(k) ? 1 : 0;
        foreach (var k in held.Naturals.Keys.Where(Match).ToList()) n += held.Naturals.Remove(k) ? 1 : 0;
        return n > 0;
    }

    public static IReadOnlyCollection<Retaliation> RetaliationsOf(Creature c) =>
        All.TryGetValue(c, out var held) ? held.Retaliations.Values : Array.Empty<Retaliation>();

    /// <summary>
    /// Request 777 item 3: an effect tagged so gives the natural weapon of a fork_natural row while it lasts
    /// (the prefix and the row, then perhaps "_2" for two more dice), so a script can give one for a time.
    /// </summary>
    public const string NaturalEffectTag = "OW_NATWEAPON_";

    public static IReadOnlyCollection<Natural> NaturalsOf(Creature c)
    {
        IReadOnlyCollection<Natural> held = All.TryGetValue(c, out var h) ? h.Naturals.Values : Array.Empty<Natural>();
        List<Natural>? more = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in c.Effects)
        {
            if (!e.Tag.StartsWith(NaturalEffectTag, StringComparison.Ordinal) || !seen.Add(e.Tag)) continue;
            var p = e.Tag[NaturalEffectTag.Length..].Split('_');
            if (!int.TryParse(p[0], out int row) || row < 0) continue;
            int dice = p.Length > 1 && int.TryParse(p[1], out int d) ? Math.Clamp(d, 0, 50) : 0;
            (more ??= new(held)).Add(new(row, dice));
        }
        return more ?? held;
    }
}
