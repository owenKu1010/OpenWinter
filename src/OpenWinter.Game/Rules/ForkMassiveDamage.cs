using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 642 item 8, massive damage (PHB p.145; the rule <see cref="PnpRule.MassiveDamage"/>, off unless chosen): 50 or more
/// points of damage from one attack or effect that does not kill outright calls for a Fortitude save of DC 15, or the creature
/// dies. Undead and constructs, those immune to death effects and those with the local <see cref="ImmuneLocal"/> are not touched.
/// </summary>
public static class ForkMassiveDamage
{
    public const string ImmuneLocal = "OW_MASSIVE_IMMUNE";
    public const int Threshold = 50, Dc = 15;

    public static bool Applies(World w, Creature c, int damage) =>
        damage >= Threshold && w.Pnp(PnpRule.MassiveDamage) && !c.IsDead && !c.IsImmortal && !c.Plot
        && c.Locals.Ints.GetValueOrDefault(ImmuneLocal) == 0 && c.Race is not (Combat.CombatK.RaceUndead or Combat.CombatK.RaceConstruct)
        && !CreatureRules.IsImmune(w, c, NwRules.ImmunityDeath);

    /// <summary>The save, and death if it fails. True when the creature died of it.</summary>
    public static bool Check(World w, Creature c, uint damager, int damage, Func<int, int>? random = null)
    {
        if (!Applies(w, c, damage)) return false;
        if (CreatureRules.RollSave(w, c, NwRules.SaveFort, Dc, versus: w.Get(damager), random: random, reason: "massive damage") != CreatureRules.SaveFailed) return false;
        HitPoints.Kill(w, c, damager);
        return true;
    }
}
