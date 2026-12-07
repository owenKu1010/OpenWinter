using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 642 item 4 (XPH: the githyanki silver sword), tabletop rules: a blow on an astral traveller's silver cord. The
/// script makes the sunder attack (the cord has its owner's Armor Class, and only a silver sword beside the traveller can
/// strike it) and hands the damage here: the cord has hardness <see cref="Hardness"/> and <see cref="HitPointsOfCord"/> hit
/// points (kept in the traveller's int <see cref="DamageLocal"/>). Damaged, the traveller makes a Fortitude save, DC
/// <see cref="SaveDc"/>, or is thrown back into its body (out of the journey); cut through, it dies. The module script
/// named by the module string <see cref="Script"/> then runs with the traveller as OBJECT_SELF, its string
/// <see cref="ResultLocal"/> "returned" or "severed".
/// </summary>
public static class ForkSilverCord
{
    public const string DamageLocal = "OW_CORD_DAMAGE", ResultLocal = "OW_CORD_RESULT", Script = "OW_ON_CORD_CUT";
    public const int Hardness = 10, HitPointsOfCord = 20, SaveDc = 13;
    public const int NoCord = -1, Held = 0, Damaged = 1, Returned = 2, Severed = 3;

    public static int Hit(World w, Creature? attacker, Creature traveler, int damage)
    {
        if (!ForkClassRules.Pnp(w) || traveler.IsDead || traveler.Locals.Ints.GetValueOrDefault(ForkAstralJourney.CordLocal) == 0) return NoCord;
        int through = damage - Hardness;
        if (through <= 0) return Held;
        int total = traveler.Locals.Ints.GetValueOrDefault(DamageLocal) + through;
        if (total >= HitPointsOfCord)
        {
            Leave(w, traveler, "severed");
            HitPoints.Kill(w, traveler, attacker?.Id ?? GameObject.InvalidId);
            return Severed;
        }
        traveler.Locals.Ints[DamageLocal] = total; traveler.Locals.Touch(DamageLocal);
        if (w.System<CombatSystem>().SavingThrow(traveler, NativeSpell.Fortitude, SaveDc, 0, attacker) != 0) return Damaged;
        Leave(w, traveler, "returned");
        return Returned;
    }

    static void Leave(World w, Creature traveler, string result)
    {
        ForkAstralJourney.Of(w).Drop(traveler, result);
        if (traveler.Locals.Ints.Remove(DamageLocal)) traveler.Locals.Touch(DamageLocal);
        traveler.Locals.Strings[ResultLocal] = result; traveler.Locals.Touch(ResultLocal);
        if (w.Module.Locals.Strings.TryGetValue(Script, out var name) && name.Length > 0) w.Scripts?.Run(name, traveler.Id);
    }
}
