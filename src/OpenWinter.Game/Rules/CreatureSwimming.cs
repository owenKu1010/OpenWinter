using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Swimming (a fork addition; the original engine has none). A race with a swim speed in the racialtypes.2da column
/// ForkSwim (feet per round) may cross water too deep to walk in, at that speed against a walker's 30.
///
/// Tabletop rules (the module local OW_RULES_CLASSIC turns this off, leaving swimming to those races): a player of any
/// race may go into deep water. Without a swim speed, a Swim check (DC 10, the skill's modifier, or Strength without the
/// skill) is rolled each round of 6 seconds (<see cref="Skills"/>' armour check penalty twice, -3 or -6 for a heavy load): a pass
/// moves at half speed that round, a fail by 4 or less makes no headway, a fail by 5 or more goes under water, where the
/// creature holds its breath for twice its Constitution in rounds and then makes a Constitution check (DC 10, +1 each
/// round) or is taken to 0 hit points, then -1, then dies. <see cref="SwimmingSystem"/> keeps the rounds.
/// </summary>
public static partial class CreatureRules
{
    const float WalkerFeet = 30f;

    /// <summary>Swim speed in feet; 0 for creatures that can't swim (every race without the column).</summary>
    public static int SwimSpeed(World world, Creature c)
    {
        // request 780: a template's SwimSpeed "none" takes its own and its race's away; magic still gives one
        bool none = c.Locals.Ints.GetValueOrDefault(ForkTemplates.NoSwimLocal) != 0;
        int feet = Math.Max(none ? 0 : Math.Max(c.Locals.Ints.GetValueOrDefault("OW_SWIM"), Math.Max(0, ForkRacePnp.RaceInt(world, c.Race, "ForkSwim", "ForkPnpSwim"))), ForkBonuses.SwimSpeed(world, c));
        return feet > 0 ? feet + ForkFeatGifts.Swim(world, c) : 0;
    }

    public const string LocalSwimRound = "OW_SWIM_ROUND", LocalSwimPass = "OW_SWIM_OK", LocalUnderwater = "OW_SWIM_UNDER",
        LocalBreath = "OW_SWIM_BREATH", LocalDrowning = "OW_SWIM_DROWN",
        LocalDryRound = "OW_DRY_ROUND", LocalDryCount = "OW_DRY_COUNT";
    public const int SwimDc = 10, WaterBreathingFeat = 4793, WaterBreathingSpell = 3399;
    public const double SwimRoundSeconds = 6.0;

    /// <summary>May the creature go into deep water: a race with a swim speed, and under tabletop rules any player.</summary>
    public static bool CanSwim(World world, Creature c) => SwimSpeed(world, c) > 0 || (c.IsPC && world.Pnp(PnpRule.Swimming));

    /// <summary>The Swim check against <see cref="SwimDc"/> (calm water; rough water is 15 and stormy 20, <see cref="ForkWind.WaterDc(int)"/>).</summary>
    public static bool SwimPasses(int roll, int bonus, int dc = SwimDc) => roll + bonus >= dc;

    /// <summary>How the Swim check went, by how far it fell short: 0 pass, 1 no headway (short by 4 or less), 2 under the water (by 5 or more).</summary>
    public static int SwimOutcome(int roll, int bonus, int dc = SwimDc) => roll + bonus >= dc ? 0 : roll + bonus > dc - 5 ? 1 : 2;

    /// <summary>Armour's and a shield's check penalty a second time (the Swim skill's own modifier has them once; tabletop doubles them).</summary>
    public static int ExtraArmourCheckPenalty(World world, Creature c)
    {
        if (c.PolymorphForm != null || ForkGear.SwimOnce(world, c)) return 0;   // 586-5: a buoyancy aid keeps the armour's penalty to once
        int armour = c.Equipment.TryGetValue(EquipSlot.Chest, out var a) ? ArmourCheck(world, a) : 0;
        int shield = c.Equipment.TryGetValue(EquipSlot.LeftHand, out var sh) ? ShieldCheck(world, sh) : 0;
        return armour + shield;
    }

    /// <summary>The check penalty a heavy load gives (3.5: medium load -3, heavy -6; here encumbered and overloaded).</summary>
    public static int LoadCheckPenalty(Creature c) => c.LoadStage switch { <= 0 => 0, 1 => 3, _ => 6 };

    /// <summary>The Swim check's modifier: the skill (or Strength without it), armour counted twice, and the load.</summary>
    public static int SwimBonus(World world, Creature c)
    {
        var skills = world.System<Skills.SkillSystem>();
        int skill = skills.Added("Swim");
        int bonus = skill >= 0 ? skills.Bonus(c, skill) : Modifier(c.Abilities[NwRules.AbilityStr]) - ExtraArmourCheckPenalty(world, c) + Combat.ForkClassRules.AbilityCheck(world, c, NwRules.AbilityStr);
        // Request 582: swimming armour's own penalty comes off both times it was counted.
        if (ForkElemBound.SwimsFreely(world, c) && c.Equipment.TryGetValue(EquipSlot.Chest, out var free)) bonus += ArmourCheck(world, free) * (skill >= 0 ? 2 : 1);
        return bonus - (skill >= 0 ? ExtraArmourCheckPenalty(world, c) : 0) - LoadCheckPenalty(c);
    }

    /// <summary>Whether the creature has made this round's Swim check (the swimming system rolls it; before the first roll it gets the benefit of the doubt).</summary>
    static bool SwimmingThisRound(World world, Creature c)
    {
        int round = (int)(world.Time / SwimRoundSeconds);
        var ints = c.Locals.Ints;
        return ints.GetValueOrDefault(LocalSwimRound, -1) != round || ints.GetValueOrDefault(LocalSwimPass, 1) != 0;
    }

    /// <summary>Rounds a creature holds its breath: twice its Constitution (with what its race, items and effects add; request 179), or the race's ForkPnpBreath times it (8: sea-kin, darfellan).</summary>
    public static int BreathRounds(World world, Creature c) =>
        Math.Max(1, world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkPnpBreath", 2)) * Math.Max(1, AbilityScore(world, c, NwRules.AbilityCon));

    /// <summary>
    /// Rounds a water breather that can't breathe air lives out of the water (tabletop rules): the race's ForkPnpDry times
    /// its Constitution; 0 for creatures that breathe air.
    /// </summary>
    public static int DryRounds(World world, Creature c) =>
        world.Pnp(PnpRule.WaterDependency) && !Combat.SavantForm.Shaped(c) ? Math.Max(0, world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkPnpDry", 0)) * Math.Max(1, c.Abilities[NwRules.AbilityCon]) : 0;

    /// <summary>A creature that doesn't need to hold its breath under water: the local, the feat, or the Water Breathing spell on it (request 201).</summary>
    public static bool BreathesWater(World world, Creature c) =>
        c.Locals.Ints.GetValueOrDefault("OW_WATERBREATH") != 0 || HasFeat(world, c, WaterBreathingFeat, ignoreUses: true)
        || WaterBreathFromASpell(world, c) || WaterBreathFromAnItem(world, c, anyAtmosphere: false) || ForkDragons.NeedsNoBreath(world, c) || ForkElemBound.BreathesWater(world, c) || ForkDragonCraft.BreathesWater(c);

    /// <summary>
    /// Spells whose effects mean breathing water (requests 201, 203): Water Breathing, the nixie's, Swimming the Styx, and
    /// every Spell of fork_waterbreath.2da.
    /// </summary>
    public const string WaterBreathTable = "fork_waterbreath";
    static readonly int[] WaterBreathSpells = { WaterBreathingSpell, 1956, 18072 };

    static bool WaterBreathFromASpell(World world, Creature c)
    {
        if (c.Effects.Count == 0) return false;
        foreach (int spell in WaterBreathSpells) if (EffectQueries.HasSpell(c, spell)) return true;
        var table = world.Resources.TwoDA(WaterBreathTable);
        for (int r = 0; r < table.RowCount; r++)
            if (table.GetInt(r, "Spell", -1) is >= 0 and var spell && EffectQueries.HasSpell(c, spell)) return true;
        return false;
    }

    /// <summary>
    /// Items that let the creature breathe water (DMG p.7: the necklace of adaptation, helm of underwater action, pearl of the sirines, cloak of the manta ray,
    /// plate armor of the deep): the optional columns of fork_waterbreath.2da. <c>Item</c> is the item's tag or resref (a row may have it instead of a Spell);
    /// <c>Slot</c> the INVENTORY_SLOT_* number it must be in, none for any slot; <c>Pack</c> 1 means carrying it anywhere is enough (a pearl "held
    /// in the hand or worn on the chest"); <c>Air</c> 1 means it gives air in every atmosphere, so the creature needs no breath at all (the necklace: also
    /// in a vacuum, <see cref="NeedsBreath"/>). An item whose local OW_WB_OFF is not 0 is switched off (the helm's command word). Nothing here without such a table.
    /// </summary>
    public static bool WaterBreathFromAnItem(World world, Creature c, bool anyAtmosphere)
    {
        var table = world.Resources.TwoDA(WaterBreathTable);
        int itemColumn = table.ColumnIndex("Item");
        if (itemColumn < 0 || table.RowCount == 0) return false;
        for (int r = 0; r < table.RowCount; r++)
        {
            string name = table.Get(r, "Item") ?? "";
            if (name.Length == 0 || name == "****" || anyAtmosphere && table.GetInt(r, "Air", 0) == 0) continue;
            int slot = table.GetInt(r, "Slot", -1);
            bool Is(Item i) => (string.Equals(i.Tag, name, StringComparison.OrdinalIgnoreCase) || string.Equals(i.ResRef, name, StringComparison.OrdinalIgnoreCase))
                && i.Locals.Ints.GetValueOrDefault("OW_WB_OFF") == 0;
            foreach (var (s, item) in c.Equipment)
                if (item != null && (slot < 0 || EquipSlot.Index(s) == slot) && Is(item)) return true;
            if (table.GetInt(r, "Pack", 0) != 0 && c.Inventory.Any(Is)) return true;
        }
        return false;
    }

    /// <summary>The ground of the creature's area as it can move over it.</summary>
    public static Walkmesh GroundFor(World world, Creature c) =>
        ForkPlaneLayer.CrossesWalls(world, c) ? ForkPlaneLayer.EtherealGround(world, c.Area!) :   // 接口 330
        IsBurrowing(c) ? c.Area!.Walkmesh.Burrowing : ForkSqueeze.Is(world, c) && !IsFlying(c) ? ForkSqueeze.Ground(world, c.Area!) :   // 564-10
        Climbs(world, c) ? c.Area!.Walkmesh.Climbing :
        IsFlying(c) ? c.Area!.Walkmesh.Flying : ForkWaterWalk.Crosses(world, c) ? c.Area!.Walkmesh.Swimming : c.Area!.Walkmesh;

    /// <summary>The creature is a swimmer and has deep water, not walkable ground, under it.</summary>
    public static bool IsSwimming(World world, Creature c) =>
        c.Area is { } area && CanSwim(world, c) && !IsFlying(c) && !ForkWaterWalk.Of(c)
        && area.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) == null
        && area.Walkmesh.Swimming.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) != null;

    /// <summary>What the water does to the creature's movement rate (1 out of the water).</summary>
    public static float SwimSpeedFactor(World world, Creature c) =>
        !IsSwimming(world, c) ? 1f : ForkFreeMove.Has(world, c) ? 1f : SwimSpeed(world, c) is > 0 and var feet ? feet / WalkerFeet : SwimmingThisRound(world, c) ? 0.5f : 0f;
}
