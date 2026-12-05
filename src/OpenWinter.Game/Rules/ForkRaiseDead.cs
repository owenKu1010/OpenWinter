using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What coming back from the dead costs (request 432, Raise Dead PHB p.268, tabletop rules): how long the creature has been dead in
/// game days (the engine writes the time of death, see <see cref="HitPoints.DeadRounds"/>), and the spells it loses. The level loss is
/// <see cref="ForkNegativeLevelSystem.LoseLevels"/>.
/// </summary>
public static class ForkRaiseDead
{
    /// <summary>
    /// The hit points of a creature brought back by Raise Dead (PHB p.268): as many as it has Hit Dice (its levels after the loss of one),
    /// at most its maximum, at least 1. Returns what it has now; 0 for a creature that is destroyed or dead. Tabletop rules only (else -1,
    /// nothing changed).
    /// </summary>
    public static int RaisedHitPoints(World w, Creature c)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return -1;
        if (c.IsDestroyed || c.IsDead) return 0;
        int max = CreatureRules.MaxHitPoints(w, c);
        c.CurrentHitPoints = Math.Clamp(Math.Max(1, c.TotalLevel), 1, Math.Max(1, max));
        w.MarkChanged(c);
        return c.CurrentHitPoints;
    }

    /// <summary>Whole game days since a dead creature died; -1 for one alive or with no time of death.</summary>
    public static int DeadDays(World w, Creature c)
    {
        if (!c.IsDead || !c.Locals.Floats.TryGetValue(HitPoints.DiedAt, out float at)) return -1;
        double dayMs = 24.0 * w.Clock.HourMs;
        return (int)Math.Max(0, Math.Floor(Math.Max(0, w.GameTime - at) * 1000 / dayMs));
    }

    /// <summary>
    /// Each prepared spell still ready and each use left of a spontaneous caster's spell levels is lost with <paramref name="percent"/> chance
    /// (a rest gives them back). Returns how many were lost. Not under classic rules (0).
    /// </summary>
    public static int SpellLoss(World w, Creature c, int percent)
    {
        if (!Combat.ForkClassRules.Pnp(w) || percent <= 0 || c.IsDestroyed) return 0;
        var dice = w.System<CombatSystem>().Dice;
        int lost = 0;
        for (int ci = 0; ci < c.Classes.Count; ci++)
            for (int lvl = 0; lvl <= 9; lvl++)
            {
                var list = c.Classes[ci].Memorized[lvl];
                if (list.Count > 0)
                {
                    for (int i = 0; i < list.Count; i++)
                        if (list[i].Spell >= 0 && list[i].Ready && (percent >= 100 || dice.Roll(100) <= percent))
                        {
                            list[i] = (list[i].Spell, list[i].Meta, false);
                            lost++;
                        }
                }
                else if (!CreatureRules.MemorizesSpells(w, c.Classes[ci].Class))
                {
                    int left = CreatureRules.SlotsLeft(w, c, ci, lvl), keep = left;
                    for (int i = 0; i < left; i++)
                        if (percent >= 100 || dice.Roll(100) <= percent) keep--;
                    if (keep != left) { c.SpellSlotsLeft[(ci, lvl)] = keep; lost += left - keep; }
                }
            }
        if (lost > 0) w.MarkChanged(c);
        return lost;
    }
}
