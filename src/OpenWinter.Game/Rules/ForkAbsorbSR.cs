using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Spell resistance that drinks the spell it stopped (a fork addition; Lords of Madness p.44, the beholder mage's
/// Spell Reflecting Eye at 10th level). Both rule sets.
/// <para>
/// fork_absorb_sr.2da: Class and MinLevel (or Feat) say who has it; Base (5) is added to the creature's hit dice, up to
/// Max (30). When that resistance is what stopped a spell, the creature glows: OW_SR_GLOW is 1 and OW_SR_ABSORB is the
/// spell's level, OW_ON_SR_GLOW is raised on it (SPELL_LEVEL, CASTER; the light is the script's), and the resistance is
/// gone until <see cref="Absorb"/> (a full-round action that draws no attack of opportunity) heals Heal (5) hit points
/// a spell level and ends the glow.
/// </para>
/// </summary>
public static class ForkAbsorbSR
{
    public const string Table = "fork_absorb_sr", GlowLocal = "OW_SR_GLOW", LevelLocal = "OW_SR_ABSORB", Event = "OW_ON_SR_GLOW";
    public const int NotGlowing = -1, NoAction = -2;

    static int Row(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            int cls = t.GetInt(i, "Class", -1), feat = t.GetInt(i, "Feat", -1);
            if (cls < 0 && feat < 0) continue;
            if (cls >= 0 && CreatureRules.ClassLevel(c, cls) < Math.Max(1, t.GetInt(i, "MinLevel", 1))) continue;
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            return i;
        }
        return -1;
    }

    public static bool Glowing(Creature c) => c.Locals.Ints.GetValueOrDefault(GlowLocal) != 0;

    /// <summary>The resistance the creature would have with the glow out: hit dice + Base, up to Max; 0 without the ability.</summary>
    public static int Full(World w, Creature c)
    {
        int row = Row(w, c);
        if (row < 0) return 0;
        var t = w.Resources.TwoDA(Table);
        return Math.Min(t.GetInt(row, "Max", 30), c.TotalLevel + t.GetInt(row, "Base", 5));
    }

    /// <summary>What it adds to the creature's spell resistance now: nothing while it glows.</summary>
    public static int Value(World w, Creature c) => Glowing(c) ? 0 : Full(w, c);

    /// <summary>A spell was stopped by a resistance of this strength: the absorbing one's, when it is no lower.</summary>
    public static void Resisted(World w, Creature c, int resistance, int spellLevel, GameObject? caster)
    {
        int own = Value(w, c);
        if (own <= 0 || own < resistance) return;
        c.Locals.Ints[GlowLocal] = 1;
        c.Locals.Ints[LevelLocal] = Math.Max(0, spellLevel);
        c.Locals.Touch(GlowLocal);
        NwnxEvent.Begin(w, Event, c)?.Add("SPELL_LEVEL", Math.Max(0, spellLevel)).Add("CASTER", caster).Fire();
    }

    /// <summary>
    /// Drinks the stopped spell: a full-round action. The hit points healed (0 or more), <see cref="NotGlowing"/>, or
    /// <see cref="NoAction"/> when the round's actions are spent.
    /// </summary>
    public static int Absorb(World w, Creature c)
    {
        if (!Glowing(c)) return NotGlowing;
        bool pnp = ForkClassRules.Pnp(w);
        if (c.IsDead || w.ActGates.Ask(c).HasFlag(ActHold.Hold) || TurnEconomy.Check(w, c, TurnEconomy.FullRound, pnp) != null) return NoAction;
        if (pnp && c.InCombat) TurnEconomy.Note(w, c, TurnEconomy.FullRound);
        int row = Row(w, c);
        int per = row < 0 ? 5 : w.Resources.TwoDA(Table).GetInt(row, "Heal", 5);
        int healed = Math.Max(0, HitPoints.Heal(w, c, per * c.Locals.Ints.GetValueOrDefault(LevelLocal)));
        c.Locals.Ints.Remove(GlowLocal);
        c.Locals.Ints.Remove(LevelLocal);
        c.Locals.Touch(GlowLocal);
        return healed;
    }
}
