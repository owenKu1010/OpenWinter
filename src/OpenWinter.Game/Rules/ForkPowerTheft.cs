using System.Globalization;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Feats and powers taken from a creature or lent to one for a while, and powers forgotten for good (a fork addition,
/// request 239; XPH feat leech, and the powers that steal or erase powers). A script gives any effect one of these
/// tags (TagEffect) and applies it for as long as it should last; it ends with the effect.
///   OW_FEAT_LOSS:feat          the creature can make no use of the feat (GetHasFeat is false);
///   OW_POWER_LOSS:spell        it can't manifest the power, though it still knows it;
///   OW_POWER_LENT:spell[:level] it can manifest the power once with its own best manifesting class, at that power
///                              level (else the level on the class's list, else the spell's innate level), even one
///                              above what it can learn; the effect goes when the power is manifested.
///   OW_POWER_KEPT:spell[:level] the same, but any number of times while the effect lasts (request 577 item 8, assimilate);
/// Both rule sets read the feat tag; the power tags are the fork's psionics (tabletop rules).
/// fork_featkind.2da (Feat, Kind) names the kinds of feats for scripts that list them (PSIONIC, METAPSIONIC...).
/// </summary>
public static class ForkPowerTheft
{
    public const string FeatLossTag = "OW_FEAT_LOSS", PowerLossTag = "OW_POWER_LOSS", PowerLentTag = "OW_POWER_LENT", PowerKeptTag = "OW_POWER_KEPT";
    public const string KindTable = "fork_featkind";

    static bool Parse(string? tag, string name, out int first, out int second)
    {
        first = second = 0;
        if (tag == null || tag.Length <= name.Length + 1 || tag[name.Length] != ':' || !tag.StartsWith(name, StringComparison.Ordinal)) return false;
        var rest = tag.AsSpan(name.Length + 1);
        int colon = rest.IndexOf(':');
        if (colon >= 0 && !int.TryParse(rest[(colon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out second)) return false;
        return int.TryParse(colon >= 0 ? rest[..colon] : rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out first);
    }

    /// <summary>Whether an effect keeps the creature from using the feat for now.</summary>
    public static bool FeatLost(Creature c, int feat)
    {
        if (c.Effects.Count == 0) return false;
        foreach (var e in c.Effects)
            if (e.Tag.Length > 0 && Parse(e.Tag, FeatLossTag, out int lost, out _) && lost == feat) return true;
        return false;
    }

    /// <summary>Whether an effect keeps the creature from manifesting the power for now.</summary>
    public static bool PowerTaken(Creature c, int spell)
    {
        if (c.Effects.Count == 0) return false;
        foreach (var e in c.Effects)
            if (e.Tag.Length > 0 && Parse(e.Tag, PowerLossTag, out int lost, out _) && lost == spell) return true;
        return false;
    }

    /// <summary>The powers lent to the creature now (Level 0: none stated).</summary>
    public static IEnumerable<(int Spell, int Level)> Lent(Creature c)
    {
        if (c.Effects.Count == 0) yield break;
        foreach (var e in c.Effects.ToList())
            if (e.Tag.Length > 0 && (Parse(e.Tag, PowerLentTag, out int spell, out int level) || Parse(e.Tag, PowerKeptTag, out spell, out level)) && spell >= 0)
                yield return (spell, Math.Max(0, level));
    }

    public static bool IsLent(Creature c, int spell) => Lent(c).Any(p => p.Spell == spell);

    /// <summary>A lent power has been manifested: its effect goes (one of them, when it was lent twice).</summary>
    public static void Used(World w, Creature c, int spell)
    {
        var e = c.Effects.FirstOrDefault(x => x.Tag.Length > 0 && Parse(x.Tag, PowerLentTag, out int lent, out _) && lent == spell);
        if (e == null) return;
        var fx = w.System<EffectSystem>();
        if (!fx.Remove(c, e)) fx.RemoveOnly(c, e);
    }

    /// <summary>
    /// The creature's feats of the kinds named ("PSIONIC", or several joined with '|'), by fork_featkind.2da, in feat
    /// order. Feats it can't use now (OW_FEAT_LOSS) are left out.
    /// </summary>
    public static List<int> FeatsOfKind(World w, Creature c, string kinds)
    {
        var wanted = kinds.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var t = w.Resources.TwoDA(KindTable);
        var of = new HashSet<int>();
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Feat", -1) is >= 0 and var feat && wanted.Contains(t.Get(r, "Kind"), StringComparer.OrdinalIgnoreCase)) of.Add(feat);
        return CreatureRules.AllFeats(w, c).Where(f => of.Contains(f) && !FeatLost(c, f)).Distinct().OrderBy(f => f).ToList();
    }

    /// <summary>The powers the creature learnt with its manifesting classes, the lowest levels first.</summary>
    public static List<(int Class, int Spell, int Level)> Known(World w, Creature c)
    {
        var known = new List<(int Class, int Spell, int Level)>();
        foreach (var k in c.Classes)
        {
            if (!ForkPsionics.IsManifester(w, k.Class)) continue;
            for (int level = 1; level < k.KnownSpells.Length; level++)
                foreach (int spell in k.KnownSpells[level]) known.Add((k.Class, spell, level));
        }
        return known.OrderBy(p => p.Level).ThenBy(p => p.Spell).ToList();
    }

    /// <summary>The level at which the creature learnt the power; -1 when it didn't.</summary>
    public static int LevelOf(World w, Creature c, int spell) =>
        Known(w, c).Where(p => p.Spell == spell).Select(p => p.Level).DefaultIfEmpty(-1).First();

    /// <summary>
    /// Takes powers the creature learnt from it for good: <paramref name="count"/> of them picked at random among
    /// those of the power level (0: of any level). Returns the powers taken. The creature is changed as saved.
    /// </summary>
    public static List<int> Forget(World w, Creature c, int level, int count, Func<int, int>? random = null)
    {
        var gone = new List<int>();
        random ??= Random.Shared.Next;
        var pool = Known(w, c).Where(p => level <= 0 || p.Level == level).ToList();
        while (count-- > 0 && pool.Count > 0)
        {
            var pick = pool[random(pool.Count)];
            pool.RemoveAll(p => p.Spell == pick.Spell);
            foreach (var k in c.Classes)
                if (ForkPsionics.IsManifester(w, k.Class))
                    foreach (var list in k.KnownSpells) list.Remove(pick.Spell);
            gone.Add(pick.Spell);
        }
        return gone;
    }
}
