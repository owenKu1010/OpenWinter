using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The plant type's traits (Monster Manual 3.5 p. 313; tabletop rules only): immune to all mind-affecting effects, poison,
/// sleep effects, paralysis, polymorph and stunning, and not subject to critical hits or sneak attacks. A plant is a creature
/// whose type is Plant (ForkPnpType or OW_TYPE), whose race row is labelled Plant (racialtypes.2da row 52) or that carries
/// the int local OW_PLANT. They are the same immunities an effect or an item gives, so the effect stays off and the
/// "Immune to ..." line shows. Polymorph: another's polymorph or shapechange does not take; its own still does.
/// OW_PLANT_TRAITS (creature int) -1: the creature does not have them (a plant the module wants otherwise).
/// </summary>
public static class ForkPlantTraits
{
    public const string OffLocal = "OW_PLANT_TRAITS";

    public static bool Is(World w, Creature c)
    {
        if (!ForkRaceGaps.Tabletop(w) || c.Locals.Ints.GetValueOrDefault(OffLocal) < 0) return false;
        if (ForkNature.IsPlant(w, c)) return true;
        if (ForkRaceOverlay.TraitRace(c) is >= 0 and var race && race != c.Race
            && w.Resources.TwoDA("racialtypes").Get(race, "Label").Contains("plant", StringComparison.OrdinalIgnoreCase)) return true;
        return CreatureRules.CreatureType(w, c) == "Plant";
    }

    /// <summary>The creature is immune to this IMMUNITY_TYPE_* as a plant.</summary>
    public static bool Immune(World w, Creature c, int immunity)
    {
        bool trait = immunity is NwRules.ImmunityMind or NwRules.ImmunityPoison or NwRules.ImmunitySleep or NwRules.ImmunityParalysis
            or NwRules.ImmunityCriticalHit or NwRules.ImmunitySneakAttack || immunity == EffectConstants.Of(w)["IMMUNITY_TYPE_STUN"];
        return trait && Is(w, c);
    }

    /// <summary>A polymorph from someone else that a plant refuses.</summary>
    public static bool RefusesForm(World w, Creature c, Effect e) => e.Creator != c.Id && Is(w, c);
}
