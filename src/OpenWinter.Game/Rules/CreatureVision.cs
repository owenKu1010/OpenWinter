using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>How well a creature sees in the dark. The numbers are not an order of strength: AdvancedLowLight is a race's better low-light vision.</summary>
public enum NightSight { None = 0, LowLight = 1, Dark = 2, AdvancedLowLight = 3 }

/// <summary>
/// The racial Darkvision and Low-light Vision feats ("lets the character see in the dark", low-light not as far).
/// The client brightens dark places for the controlled creature by this, and at night such an observer doesn't take
/// the penalty for having no light (<see cref="Skills.SkillSystem.NightModifier"/>).
///
/// A fork addition, tabletop rules (the module local OW_RULES_CLASSIC turns the distances off): darkvision reaches only
/// as far as the race says. racialtypes.2da ForkDarkvision is feet, or "30;6=60;9=120" for a range that grows with hit dice
/// (no column: 60 feet, the usual); the Darkvision spell's effect gives 60. ForkLowLight 2 marks a better low-light vision
/// (drawn brighter, and it sees farther in poor light: <see cref="ForkDimSight"/>). ForkBlindsight (feet): the creature perceives
/// invisible creatures and the ones darkness hides within that distance.
/// </summary>
public static partial class CreatureRules
{
    public const int FeatDarkvision = 228, FeatLowLightVision = 354;
    public const int StandardDarkvisionFeet = 60;
    public const float FeetToMeters = 0.3048f;

    public static NightSight NightSightOf(World world, Creature c)
    {
        if (LowLightOnly(c)) return c.Effects.Any(e => e.Type == Combat.CombatK.EffectUltravision) ? NightSight.Dark : NightSight.LowLight;
        if (HasFeat(world, c, FeatDarkvision, ignoreUses: true)) return NightSight.Dark;
        // The ultravision effect (the Darkvision spell, true seeing's relatives) sees at least as well.
        if (c.Effects.Any(e => e.Type == Combat.CombatK.EffectUltravision)) return NightSight.Dark;
        if (ForkSenses.Darkvision(world, c, 0) > 0 || LegacyAbilities.Darkvision(c) > 0) return NightSight.Dark;                 // a class's or a feat's (fork_darkvision)
        if (!HasFeat(world, c, FeatLowLightVision, ignoreUses: true)) return ForkSenses.LowLight(world, c) ? NightSight.LowLight : NightSight.None;
        return ForkRacePnp.RaceInt(world, ForkRaceOverlay.TraitRace(c), "ForkLowLight", "ForkPnpLowLight") >= 2 ? NightSight.AdvancedLowLight : NightSight.LowLight;
    }

    // request 685: a template that puts low-light vision in place of the creature's special sight
    static bool LowLightOnly(Creature c) => c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(ForkTemplates.LowLightOnlyLocal) != 0;

    /// <summary>The feet from a ForkDarkvision value: "90", or "30;6=60;9=120" (30, 60 from 6 hit dice, 120 from 9).</summary>
    public static int DarkvisionFeet(string spec, int hitDice)
    {
        int feet = 0, from = int.MinValue;
        foreach (var part in spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = part.IndexOf('=');
            if (eq < 0) { if (int.TryParse(part, out var b) && from == int.MinValue) feet = b; continue; }
            if (int.TryParse(part[..eq], out var hd) && int.TryParse(part[(eq + 1)..], out var f) && hitDice >= hd && hd > from) { feet = f; from = hd; }
        }
        return feet;
    }

    /// <summary>How far the creature sees in the dark with darkvision, in feet: 0 without it, int.MaxValue under classic rules (no limit).</summary>
    public static int DarkvisionFeetOf(World world, Creature c)
    {
        if (LowLightOnly(c))   // only a spell still gives it darkvision
            return !c.Effects.Any(e => e.Type == Combat.CombatK.EffectUltravision) ? 0 : world.Pnp(PnpRule.Vision) ? StandardDarkvisionFeet : int.MaxValue;
        bool feat = HasFeat(world, c, FeatDarkvision, ignoreUses: true)
            && !(ForkSenses.ReplacesFeat(world, c, FeatDarkvision) && !Progression.ProgressionRules.RaceFeats(world, ForkRaceOverlay.TraitRace(c)).Contains(FeatDarkvision));   // request 456, 14
        bool effect = c.Effects.Any(e => e.Type == Combat.CombatK.EffectUltravision);
        // a single creature's own darkvision (a gem dragon's), whatever its race: OW_DARKVISION, in feet
        int own = Math.Max(LegacyAbilities.Darkvision(c), ForkSenses.Named(c, "OW_DARKVISION"));   // or an effect tagged OW_DARKVISION_60 (request 335)
        if (!feat && !effect && own <= 0) return ForkSenses.Darkvision(world, c, ForkRaceFeats.Darkvision(world, c));
        if (!world.Pnp(PnpRule.Vision)) return int.MaxValue;
        int feet = 0;
        if (feat)
        {
            var spec = world.Resources.TwoDA("racialtypes").Get(ForkRaceOverlay.TraitRace(c), "ForkDarkvision");
            feet = spec.Length > 0 ? DarkvisionFeet(spec, c.TotalLevel) : StandardDarkvisionFeet;
        }
        return ForkSenses.Darkvision(world, c, Math.Max(own, effect ? Math.Max(feet, StandardDarkvisionFeet) : feet) + ForkRaceFeats.Darkvision(world, c));
    }

    /// <summary>Blindsight in feet (the race's ForkBlindsight); int.MaxValue under classic rules, where it stands for seeing invisible creatures at any distance.</summary>
    public static int BlindsightFeet(World world, Creature c)
    {
        int feet = world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkBlindsight", 0);
        // Echolocation (ForkPnpBlindWater): under tabletop rules the race's own blindsight works only while the creature is in the water.
        if (world.Pnp(PnpRule.Vision) && world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkPnpBlindWater", 0) > 0 && !IsSwimming(world, c)) feet = 0;
        if (feet > 0 && !world.Pnp(PnpRule.Vision)) return int.MaxValue;
        feet = Math.Max(feet, ForkDeadFeats.Blindsight(world, c));   // the blindsight feats, under either rules
        return Math.Max(Math.Max(feet, ForkRaceFeats.Blindsight(world, c)), ForkSenses.BlindsightFeet(world, c));
    }

    /// <summary>How many times as far a light the creature carries reaches: the race's ForkTorchLight (2 for a fire hobgoblin), 1 otherwise and under classic rules.</summary>
    public static int TorchLightScale(World world, Creature c) =>
        world.Pnp(PnpRule.Vision) ? Math.Max(1, world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkTorchLight", 1)) : 1;

    /// <summary>Whether the observer sees a creature this far away (meters) without any light: low-light sight always, darkvision within its range.</summary>
    public static bool SeesInTheDark(World world, Creature observer, float meters) => NightSightOf(world, observer) switch
    {
        NightSight.LowLight or NightSight.AdvancedLowLight => true,
        NightSight.Dark => meters <= DarkvisionFeetOf(world, observer) * (double)FeetToMeters,
        _ => false,
    };
}
