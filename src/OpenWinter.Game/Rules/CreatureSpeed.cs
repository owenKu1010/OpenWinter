using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A race's own land speed (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it off). PRC's
/// own column is racialtypes.2da Endurance (feet per round against a human's 30); older fork data used ForkSpeed.
/// Dwarves, gnomes and halflings are 20, a thri-kreen 40; no column or no value means 30. <see cref="Movement.MaxSpeed"/>
/// scales by it, next to the factor speed effects and swimming give.
/// </summary>
public static partial class CreatureRules
{
    public const float HumanSpeedFeet = 30f;

    /// <summary>The race's land speed in feet per round.</summary>
    public static int RaceSpeedFeet(World world, Creature c)
    {
        var races = world.Resources.TwoDA("racialtypes");
        // PRC's own race-speed column is Endurance (prc_speed reads it); older fork data used ForkSpeed.
        int feet = races.GetInt(c.Race, "Endurance", 0);
        if (feet <= 0) feet = races.GetInt(c.Race, "ForkSpeed", 0);
        return feet > 0 ? feet : (int)HumanSpeedFeet;
    }

    /// <summary>
    /// PRC's prc_speed applies racial and armour speed as a movement-rate effect from a WP_SpeedEffect proxy.
    /// When that effect is already on the creature, don't apply the same race/armour factor again in C#.
    /// </summary>
    public static bool PrcSpeedEffectActive(World world, Creature c) =>
        !world.ClassicRules && RulesToggles.PnpArmorSpeed
        && c.Effects.Any(e => e.Type is NwRules.EffectMovementSpeedIncrease or NwRules.EffectMovementSpeedDecrease
            && world.Get(e.Creator) is { Tag: "WP_SpeedEffect" });

    /// <summary>
    /// Armour speed in the PRC table (prc_speed): medium ×0.75, heavy ×0.666; dwarves ignore it.
    /// Returns 1 outside tabletop rules or without body armour.
    /// </summary>
    public static float ArmorSpeedFactor(World world, Creature c)
    {
        if (!Tabletop(world)) return 1f;
        if (!c.Equipment.TryGetValue(EquipSlot.Chest, out var armour)) return 1f;
        int baseAc = ArmourItemAC(world, armour);
        if (baseAc <= 3) return 1f; // cloth/light
        string raceLabel = world.Resources.TwoDA("racialtypes").Get(c.Race, "Label");
        if (raceLabel.Equals("Dwarf", StringComparison.OrdinalIgnoreCase) ||
            raceLabel.Equals("Wildren", StringComparison.OrdinalIgnoreCase)) return 1f;
        // PRC Knight: medium armour from Knight 4, heavy armour from Knight 9.
        int knight = ClassLevel(c, 238);
        if (baseAc <= 5 && knight >= 4) return 1f;
        if (baseAc > 5 && knight >= 9) return 1f;
        return baseAc <= 5 ? 0.75f : 0.666f; // medium / heavy
    }

    /// <summary>NWN's original monk speed: +10% per 3 class levels (to +100% at monk 30).</summary>
    public static int NwnMonkSpeedPercent(Creature c)
    {
        int monk = ClassLevel(c, NwRules.ClassMonk);
        return monk >= 3 ? Math.Min(100, monk / 3 * 10) : 0;
    }

    /// <summary>NWN's original barbarian fast movement: +10%.</summary>
    public static int NwnBarbarianSpeedPercent(Creature c) => ClassLevel(c, NwRules.ClassBarbarian) > 0 ? 10 : 0;

    /// <summary>
    /// NWN's class speed as a multiplier. OpenWinter has no separate engine implementation of these class
    /// bonuses, so they are used only when the matching PnP switch is off (or in NWN-classic race mode).
    /// </summary>
    public static float NwnClassSpeedFactor(World world, Creature c)
    {
        int pct = Math.Max(NwnMonkSpeedPercent(c), NwnBarbarianSpeedPercent(c));
        return 1f + pct / 100f;
    }

    /// <summary>
    /// The factor race, armour and class speed put on movement. PRC's own prc_speed already supplies race and
    /// armour speed as a movement-rate effect; when that effect is present, only add the class fast movement here
    /// so it is not counted twice. Under classic rules this factor is 1.
    /// </summary>
    public static float RaceSpeedFactor(World world, Creature c)
    {
        if (!Tabletop(world)) return 1f;
        // Mode 2 = NWN classic (主人 2026-12-01 定的口径): every race runs at 30 ft, PCs at 4.0 against the
        // monsters' 3.5, and class fast movement is the original percentage (+10% monk per 3 levels, +10% barbarian).
        // Mode 0 = everyone at 30 ft (no racial speed, no PC bonus); class speed follows the class-speed switch.
        // Mode 1 = the race's own tabletop speed; class speed follows the class-speed switch.
        if (RulesToggles.PnpRaceSpeedMode == 2)
            return (c.IsPC ? 4f / 3.5f : 1f) * NwnClassSpeedFactor(world, c);

        int classFeet = 0;
        if (RulesToggles.PnpClassSpeed) classFeet = Math.Max(classFeet, Math.Max(MonkFastMovementFeet(world, c), BarbarianFastMovementFeet(world, c)));


        // A switched-off PnP class feature falls back to the original NWN percentage, never both at once.
        int nwnPercent = 0;
        if (!RulesToggles.PnpClassSpeed) nwnPercent = Math.Max(nwnPercent, Math.Max(NwnMonkSpeedPercent(c), NwnBarbarianSpeedPercent(c)));


        bool prcSpeed = PrcSpeedEffectActive(world, c);
        int raceFeet = prcSpeed ? (int)HumanSpeedFeet
            : RulesToggles.PnpRaceSpeedMode == 0 ? (int)HumanSpeedFeet : RaceSpeedFeet(world, c);
        float armour = !prcSpeed && RulesToggles.PnpArmorSpeed ? ArmorSpeedFactor(world, c) : 1f;
        return (raceFeet + classFeet) / HumanSpeedFeet * armour * (1f + nwnPercent / 100f);
    }

    /// <summary>D&amp;D 3.5 barbarian fast movement: +10 ft, lost in heavy armour or with a heavy load.</summary>
    public static int BarbarianFastMovementFeet(World world, Creature c)
    {
        if (!Tabletop(world) || ClassLevel(c, NwRules.ClassBarbarian) <= 0) return 0;
        if (c.LoadStage >= 2) return 0;
        // Heavy armour is AC 6 or more (chainmail upwards); medium armour does not stop a barbarian.
        if (c.Equipment.ContainsKey(EquipSlot.Chest) && ArmourBaseAC(world, c) >= 6) return 0;
        return 10;
    }

    /// <summary>
    /// D&amp;D 3.5 monk fast movement: +10 ft at 3rd, +20 at 6th, +30 at 9th, +40 at 12th, +50 at 15th,
    /// +60 at 18th. Lost while wearing body armour or carrying a medium/heavy load (LoadStage 1+).
    /// </summary>
    public static int MonkFastMovementFeet(World world, Creature c)
    {
        if (!Tabletop(world)) return 0;
        int monk = ClassLevel(c, NwRules.ClassMonk);
        if (monk < 3) return 0;
        if (c.LoadStage >= 1) return 0;
        if (c.Equipment.ContainsKey(EquipSlot.Chest) && ArmourBaseAC(world, c) > 0) return 0;
        return Math.Min(60, monk / 3 * 10);
    }
}
