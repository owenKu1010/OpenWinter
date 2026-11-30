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

    /// <summary>The race's land speed in feet per round.</summary>
    public static int RaceSpeedFeet(World world, Creature c)
    {
        int feet = c.Locals.Ints.GetValueOrDefault("OW_SPEED") is > 0 and var own ? own        // this creature's own
            : world.Resources.TwoDA("racialtypes").GetInt(c.Race, "ForkSpeed", 0);
        return feet > 0 ? feet : (int)HumanSpeedFeet;
    }

    /// <summary>The factor the race's speed and difficult ground (<see cref="ForkTerrain"/>) put on movement: 1 for a human on open ground, and under classic rules.</summary>
    public static float RaceSpeedFactor(World world, Creature c) => Tabletop(world) ? RaceSpeedFeet(world, c) / HumanSpeedFeet * ForkTerrain.SpeedFactor(world, c) : 1f;
}
