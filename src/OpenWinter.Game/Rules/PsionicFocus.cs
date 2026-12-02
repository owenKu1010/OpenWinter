using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Psionic focus (XPH p.37): gained by a full-round Concentration check against DC 20, kept until it is expended,
/// and lost while asleep, unconscious or dead. One entry for both rule sets: the state is the creature local
/// PRC_PsionicFocus, which PRC8's own scripts read and write under the classic rules, so either side sees the
/// other's focus and old saves need nothing. Under the tabletop rules resting ends it.
/// <para>
/// Each change raises OW_ON_PSIONIC_FOCUS on the creature (CHANGE: gain, expend or lose). Skipping a gain refuses
/// it; skipping an expend counts it as paid and leaves the focus (a feat that lets one focus pay twice does this).
/// </para>
/// </summary>
public static class PsionicFocus
{
    public const string Event = "OW_ON_PSIONIC_FOCUS";
    public const int MeditateDC = 20, SkillConcentration = 1;

    public static bool Has(Creature c) => ForkClassRules.PsionicallyFocused(c);

    /// <summary>The creature becomes focused, with no check. False when it already was, cannot be (dead), or a script refused.</summary>
    public static bool Gain(World w, Creature c)
    {
        if (c.IsDead || c.Locals.Ints.GetValueOrDefault(ForkClassRules.PsionicFocusLocal) != 0) return false;
        if (NwnxEvent.Begin(w, Event, c)?.Add("CHANGE", "gain").Fire() == true) return false;
        c.Locals.Ints[ForkClassRules.PsionicFocusLocal] = 1;
        c.Locals.Touch(ForkClassRules.PsionicFocusLocal);
        return true;
    }

    /// <summary>The Concentration check against DC 20 that gains the focus; the caller takes the full-round action. Only a psionic creature can.</summary>
    public static bool Meditate(World w, Creature c) =>
        !Has(c) && ForkPsionics.IsPsionic(w, c) && CreatureRules.SkillCheck(w, c, SkillConcentration, MeditateDC) && Gain(w, c);

    /// <summary>
    /// Pays for something with the focus. False when the creature is not focused; a manifester without a focus of its own
    /// pays with the one its adjacent psicrystal holds (XPH p.63).
    /// </summary>
    public static bool Expend(World w, Creature c)
    {
        if (!Has(c)) return ForkPsicrystal.FocusFor(w, c) is { } crystal && Expend(w, crystal);
        if (NwnxEvent.Begin(w, Event, c)?.Add("CHANGE", "expend").Fire() == true) return true;
        Drop(c);
        return true;
    }

    /// <summary>The focus ends unpaid (rest, a script). True when there was one.</summary>
    public static bool Lose(Creature c, World? w = null)
    {
        if (c.Locals.Ints.GetValueOrDefault(ForkClassRules.PsionicFocusLocal) == 0) return false;
        Drop(c);
        if (w != null) NwnxEvent.Begin(w, Event, c)?.Add("CHANGE", "lose").Fire();
        return true;
    }

    static void Drop(Creature c)
    {
        c.Locals.Ints.Remove(ForkClassRules.PsionicFocusLocal);
        c.Locals.Touch(ForkClassRules.PsionicFocusLocal);
    }
}

/// <summary>
/// fork_featskills.2da (Feat, Class, Skill): a creature with the feat has the skill as a class skill when it levels
/// that class (Class ****: any class). XPH psion disciplines add class skills this way. Tabletop rules only.
/// </summary>
public static class ForkFeatSkills
{
    public const string Table = "fork_featskills";

    public static bool ClassSkill(World w, Creature c, int cls, int skill)
    {
        if (!ForkClassRules.Pnp(w)) return false;
        var t = w.Resources.TwoDA(Table);
        for (int row = 0; row < t.RowCount; row++)
            if (t.GetInt(row, "Skill", -1) == skill && t.GetInt(row, "Class", -1) is var own && (own < 0 || own == cls)
                && t.GetInt(row, "Feat", -1) is int feat and >= 0 && CreatureRules.OwnsFeat(w, c, feat)) return true;
        return false;
    }
}
