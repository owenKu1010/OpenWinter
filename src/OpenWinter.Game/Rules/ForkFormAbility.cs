using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 371 (Metamorphic Transfer), tabletop rules only: how often a polymorphed creature uses its form's abilities
/// (polymorph.2da SPELL1-3, <see cref="EffectSystem.FormAbilities"/>) and at what save DC.
/// Before each cast of one: creature int OW_FORM_ABILITY_USES_1 / _2 / _3 (by SPELL column) = the uses left; when present,
/// 0 or less refuses the cast and each cast takes one off; absent = unlimited. Then the event OW_ON_FORM_ABILITY (BEFORE,
/// skippable; its tags COLUMN 1-3 and SPELL) runs through the NWNX event scripts; a script that skips it refuses the cast.
/// Creature int OW_FORM_ABILITY_DC above 0 is the save DC of those abilities in place of the spell's own.
/// </summary>
public static class ForkFormAbility
{
    public const string UsesLocal = "OW_FORM_ABILITY_USES_", DcLocal = "OW_FORM_ABILITY_DC", Event = "OW_ON_FORM_ABILITY";

    /// <summary>Whether the cast may go ahead; takes a use. Always true under classic rules.</summary>
    public static bool Allow(World w, Creature c, int spell)
    {
        if (!Combat.ForkClassRules.Pnp(w)) return true;
        int column = Array.IndexOf(EffectSystem.FormAbilities(w, c), spell) + 1;
        if (column <= 0) return true;
        string name = UsesLocal + column;
        if (c.Locals.Ints.TryGetValue(name, out int left) && left <= 0) return false;
        var ev = Nwnx.NwnxEvent.Begin(w, Event, c)?.Add("COLUMN", column).Add("SPELL", spell);
        if (ev != null && ev.Before()) return false;
        if (c.Locals.Ints.TryGetValue(name, out left)) { c.Locals.Ints[name] = left - 1; c.Locals.Touch(name); }
        ev?.After();
        return true;
    }

    /// <summary>The save DC the creature's form abilities have, 0 for the spell's own.</summary>
    public static int Dc(World w, Creature c) =>
        Combat.ForkClassRules.Pnp(w) ? Math.Max(0, c.Locals.Ints.GetValueOrDefault(DcLocal)) : 0;
}
