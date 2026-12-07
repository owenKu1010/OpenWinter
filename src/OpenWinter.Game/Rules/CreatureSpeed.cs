using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A race's own land speed (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it off). racialtypes.2da
/// ForkSpeed is feet per round against a human's 30 (dwarves, gnomes and halflings 20, a thri-kreen 40); no column or no
/// value means 30. <see cref="Movement.MaxSpeed"/> scales by it, next to the factor speed effects and swimming give.
/// </summary>
public static partial class CreatureRules
{
    public const float HumanSpeedFeet = 30f;
    /// <summary>On a creature: feet added to its land speed while it stands on frozen land (<see cref="Terrain.Frozen"/>; request 124, Ice Skate).</summary>
    public const string IceSpeedLocal = "OW_SPEED_ICE";

    /// <summary>The race's land speed in feet per round.</summary>
    public static int RaceSpeedFeet(World world, Creature c)
    {
        int feet = c.Locals.Ints.GetValueOrDefault("OW_SPEED") is > 0 and var own ? own        // this creature's own
            : world.Resources.TwoDA("racialtypes").GetInt(c.Race, "ForkSpeed", 0);
        return feet > 0 ? feet : (int)HumanSpeedFeet;
    }

    /// <summary>The factor land speed and difficult ground (<see cref="ForkTerrain"/>) put on movement: 1 for an unarmoured human on open ground, and under classic rules.</summary>
    public static float RaceSpeedFactor(World world, Creature c) => Tabletop(world) ? LandSpeedFeet(world, c) / HumanSpeedFeet * ForkTerrain.SpeedFactor(world, c)
        : ForkFeatGifts.Land(world, c) is not 0 and var feats ? Math.Max(0f, 1f + feats / (float)RaceSpeedFeet(world, c)) : 1f;   // classic: only what feats add

    const int FeatBarbarianSpeed = 194, FeatMonkSpeed = 207, ClassKnight = 238;
    const int MediumArmour = 4, HeavyArmour = 6;

    /// <summary>
    /// The land speed in feet per round by the book: the race's, 10 more for a barbarian (not in heavy armour or under
    /// a heavy load), 10 more per three monk levels to 60 (not in armour or under a load), and what armour takes off.
    /// </summary>
    public static int LandSpeedFeet(World world, Creature c)
    {
        int feet = LandSpeedFeetUncapped(world, c);
        // 不照书清单·追加五 (request 244): a group in a metaconcert moves at 10 feet.
        return Tabletop(world) && ForkMetaconcert.SpeedCapFeet(world, c) is { } cap ? Math.Min(feet, cap) : feet;
    }

    static int LandSpeedFeetUncapped(World world, Creature c)
    {
        if (!Tabletop(world)) return RaceSpeedFeet(world, c) + ForkFeatGifts.Land(world, c) + ForkTemplates.SpeedAdd(c);   // request 536: a template's SpeedAdd
        // A rider moves at its mount's speed (request 56).
        if (world.System<Combat.ForkMountSystem>().MountOf(c) is { } mount && mount != c) return LandSpeedFeet(world, mount);
        int shaped = c.Locals.Ints.GetValueOrDefault(ForkForms.SpeedLocal);   // request 742: a form's own base speed
        int feet = (shaped > 0 ? shaped : world.Pnp(PnpRule.RaceSpeed) ? RaceSpeedFeet(world, c) : (int)HumanSpeedFeet) + ForkFeatGifts.Land(world, c);
        if (c.Locals.Ints.GetValueOrDefault(IceSpeedLocal) is > 0 and var skates && ForkTerrain.Of(world, c) == Terrain.Frozen) feet += skates;
        feet += ForkFeatTerrain.Speed(world, c);   // request 393
        feet += ForkTemplates.SpeedAdd(c);
        int armour = ArmourBaseAC(world, c);
        bool byClass = world.Pnp(PnpRule.ClassSpeed);
        if (byClass && armour < HeavyArmour && c.LoadStage < 2 && HasFeat(world, c, FeatBarbarianSpeed, ignoreUses: true)
            && !Progression.ForkVariants.ReplacesKind(world, c, NwRules.ClassBarbarian, "SPEED")) feet += 10;   // request 416 (6): a variant took the fast movement
        if (byClass && armour == 0 && c.LoadStage == 0 && HasFeat(world, c, FeatMonkSpeed, ignoreUses: true) && !Progression.ForkVariants.ReplacesKind(world, c, NwRules.ClassMonk, "SPEED"))
            feet += Math.Min(60, ForkRelicEffects.AbilityLevel(world, c, NwRules.ClassMonk) / 3 * 10) + ForkClassCounts.MonkSpeed(world, c);   // past the table: MONK_SPEED (request 251)
        if (armour < MediumArmour || !world.Pnp(PnpRule.ArmourSpeed) || !ArmourSlows(world, c, armour)) return feet;
        return (feet * 2 + 14) / 15 * 5;   // two thirds, up to the next 5: 30 becomes 20, 20 becomes 15
    }

    static bool ArmourSlows(World world, Creature c, int armour)
    {
        // A knight's Armor Mastery: medium armour from 4th level, heavy from 9th.
        if (ClassLevel(c, ClassKnight) >= (armour < HeavyArmour ? 4 : 9) && world.Resources.TwoDA("classes").Get(ClassKnight, "Label") == "Knight") return false;
        string race = world.Resources.TwoDA("racialtypes").Get(ForkRaceOverlay.TraitRace(c), "Label");   // a trait: a race laid over takes it away
        return !race.Contains("Dwar", StringComparison.OrdinalIgnoreCase) && race != "Wildren";   // Dwarf, Gold_Dwarf, Fireblood_Dwarves
    }

    /// <summary>Without the book's class speeds: NWN's, 10% for a barbarian and 10% per three monk levels to 60% (unarmoured), the better of the two.</summary>
    static float ClassicClassSpeed(World world, Creature c)
    {
        if (world.Pnp(PnpRule.ClassSpeed)) return 1f;
        int percent = HasFeat(world, c, FeatBarbarianSpeed, ignoreUses: true) ? 10 : 0;
        if (HasFeat(world, c, FeatMonkSpeed, ignoreUses: true) && ArmourBaseAC(world, c) == 0 && ShieldBaseAC(world, c) == 0)
            percent = Math.Max(percent, Math.Min(60, ClassLevel(c, NwRules.ClassMonk) / 3 * 10));
        return 1f + percent / 100f;
    }
}
