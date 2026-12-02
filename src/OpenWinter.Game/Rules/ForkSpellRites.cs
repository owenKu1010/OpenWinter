using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The special components of the Book of Exalted Deeds' spells (BoED 3.5 ch.6; PnP rules only, Classic has none):
/// <list type="bullet">
/// <item>ARCHON, CELESTIAL, ELADRIN, GUARDINAL: only such a creature can cast the spell. A CELESTIAL component is met by any
/// of the four (archons, eladrins and guardinals are celestials). The caster qualifies by its look (fork_subtype /
/// the appearance's label, <see cref="ForkRaceGaps.HasSubtype"/>), by the local OW_COMPONENT_&lt;KIND&gt; = 1, or by a row
/// of fork_compcaster (Component Race Class Level Feat: every filled column must fit), e.g. the celestial mystic's
/// "cast as an archon" (Class = the mystic, Level 2, Component ARCHON) or the stargazer's "as an eladrin".</item>
/// <item>ABSTINENCE: the caster may not be suffering ability damage, ability drain or a negative level (the effects of a
/// sanctified spell cast before included), nor have the local OW_ABSTAIN_BROKEN set (a module's scripts set it when the
/// caster broke the week's abstinence, and clear it).</item>
/// <item>SACRIFICE: after the spell takes effect the caster takes Dice d Die damage to Ability (0-5, permanent, supernatural,
/// healed like other ability damage), or to its hit points (Ability 6); Death = 1: the caster dies.</item>
/// </list>
/// fork_component.2da: Spell Component Ability Dice Die Death — a spell may have several rows (Channel Celestial:
/// ABSTINENCE, SACRIFICE Str, SACRIFICE Dex). Not met, the spell isn't cast and the slot is kept (ForkPreCast).
/// </summary>
public static class ForkSpellRites
{
    public const string Table = "fork_component", CasterTable = "fork_compcaster";
    public const string Archon = "ARCHON", Celestial = "CELESTIAL", Eladrin = "ELADRIN", Guardinal = "GUARDINAL",
        Abstinence = "ABSTINENCE", Sacrifice = "SACRIFICE";
    public const string KindLocal = "OW_COMPONENT_", BrokenLocal = "OW_ABSTAIN_BROKEN", Tag = "OW_SACRIFICE";
    public const int HitPointsAbility = 6;

    static readonly string[] Celestials = { Archon, Eladrin, Guardinal, Celestial };

    /// <summary>For tests: the dice. Null: the world's.</summary>
    public static Func<int, int>? Die;

    /// <summary>The spell's special components, each as its fork_component row.</summary>
    public static IEnumerable<int> Rows(World w, int spell)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell) yield return r;
    }

    static string Kind(World w, int row) => w.Resources.TwoDA(Table).Get(row, "Component").Trim().ToUpperInvariant();

    /// <summary>Whether the creature counts as one of this kind of celestial for a spell's component.</summary>
    public static bool Is(World w, Creature c, string kind)
    {
        kind = kind.ToUpperInvariant();
        if (kind == Celestial) return Celestials.Any(k => IsOnly(w, c, k));
        return IsOnly(w, c, kind);
    }

    static bool IsOnly(World w, Creature c, string kind)
    {
        if (c.Locals.Ints.GetValueOrDefault(KindLocal + kind) != 0) return true;
        string look = kind == Celestial ? "Celestial" : char.ToUpperInvariant(kind[0]) + kind[1..].ToLowerInvariant();
        if (ForkRaceGaps.HasSubtype(w, c, look)) return true;
        var t = w.Resources.TwoDA(CasterTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!t.Get(r, "Component").Trim().Equals(kind, StringComparison.OrdinalIgnoreCase)) continue;
            if (t.GetInt(r, "Race", -1) is >= 0 and var race && c.Race != race) continue;
            if (t.GetInt(r, "Feat", -1) is >= 0 and var feat && !c.Feats.Contains(feat)) continue;
            if (t.GetInt(r, "Class", -1) is >= 0 and var cls
                && c.Classes.Where(k => k.Class == cls).Sum(k => k.Level) < Math.Max(1, t.GetInt(r, "Level", 1))) continue;
            return true;
        }
        return false;
    }

    /// <summary>Whether the caster is under ability damage, drain or a negative level, which an abstinence component forbids.</summary>
    public static bool Weakened(Creature c) =>
        c.Effects.Any(e => e.Type is NwRules.EffectAbilityDecrease or NwRules.EffectNegativeLevel);

    /// <summary>
    /// Why the caster can't cast the spell for its special components, or null when it can: "celestial" (not the
    /// creature the spell needs) or "abstinence".
    /// </summary>
    public static string? Check(World w, Creature c, int spell)
    {
        if (!ForkClassRules.Pnp(w)) return null;
        foreach (int r in Rows(w, spell))
            switch (Kind(w, r))
            {
                case Archon or Celestial or Eladrin or Guardinal when !Is(w, c, Kind(w, r)): return "celestial";
                case Abstinence when Weakened(c) || c.Locals.Ints.GetValueOrDefault(BrokenLocal) != 0: return "abstinence";
            }
        return null;
    }

    /// <summary>The spell took effect: pays its sacrifices.</summary>
    public static void AfterImpact(World w, Creature c, int spell)
    {
        if (!ForkClassRules.Pnp(w)) return;
        var t = w.Resources.TwoDA(Table);
        bool die = false;
        foreach (int r in Rows(w, spell).ToList())
        {
            if (Kind(w, r) != Sacrifice) continue;
            if (t.GetInt(r, "Death", 0) == 1) { die = true; continue; }
            int dice = Math.Max(0, t.GetInt(r, "Dice", 0)), size = Math.Max(1, t.GetInt(r, "Die", 1)), total = 0;
            for (int i = 0; i < dice; i++) total += Die?.Invoke(size) ?? Random.Shared.Next(1, size + 1);
            if (total <= 0) continue;
            int ability = t.GetInt(r, "Ability", -1);
            var k = EffectConstants.Of(w);
            if (ability is >= NwRules.AbilityStr and < NwRules.AbilityStr + 6)
            {
                var e = new Effect { Type = NwRules.EffectAbilityDecrease, SubType = k.Supernatural, Creator = c.Id, Tag = Tag };
                e.Ints[0] = ability;
                e.Ints[1] = total;
                w.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
            }
            else if (ability == HitPointsAbility) HitPoints.Damage(w, c, c.Id, total, CombatK.DamageMagical);
        }
        if (die) HitPoints.Kill(w, c, c.Id);
    }
}
