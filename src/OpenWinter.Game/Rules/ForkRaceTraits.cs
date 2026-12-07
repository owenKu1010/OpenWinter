using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What a race is, by the book, in racialtypes.2da columns of its own (fork additions, tabletop rules: the module local
/// OW_RULES_CLASSIC turns every one of them off, and a module without the columns plays as before). Each has a creature
/// local for a single creature that differs from its race.
///
/// ForkPnpLowLight 1 or 2: low-light vision sees 2 or 4 times as far as a human in poor light (<see cref="LowLightScale"/>).
/// ForkPnpColdProt, ForkPnpHeatProt (OW_COLD_PROT, OW_HEAT_PROT): the level of protection against cold or heat the race has
/// by nature; marked cold or heat (OW_COLD, OW_HEAT) up to that level does nothing to it.
/// ForkPnpNoBreath (OW_NO_BREATH): it doesn't breathe, as the undead, constructs and elementals don't: no thin air, no
/// choking, no drowning.
/// ForkPnpReach (OW_REACH), feet: how far it reaches in melee; nothing means 5.
/// ForkPnpSeeEthereal (OW_SEE_ETHEREAL): it sees ethereal creatures.
/// ForkPnpType (OW_TYPE on the creature): its creature type, one of <see cref="TypeNames"/>; nothing means what its race
/// row, or the stock race that descends from (ForkRaceKin), is. fork_spell_type.2da (Spell, Type) names spells that work
/// on one type only (Humanoid for Charm Person); a creature whose race row says another type is immune to them.
/// ForkPnpClimb (OW_CLIMB_SPEED), feet: a climb speed: it crosses rock faces and ledges at that speed against a walker's
/// 30, not ceilings.
/// </summary>
public static partial class CreatureRules
{
    public const string ColdProtLocal = "OW_COLD_PROT", HeatProtLocal = "OW_HEAT_PROT", NoBreathLocal = "OW_NO_BREATH",
        ReachLocal = "OW_REACH", SeeEtherealLocal = "OW_SEE_ETHEREAL", TypeLocal = "OW_TYPE", ClimbSpeedLocal = "OW_CLIMB_SPEED";
    public const int NormalReachFeet = 5;
    const int RaceConstructRow = 10, RaceElementalRow = 16, RaceUndeadRow = 24;

    /// <summary>The creature types, in the order <c>CreatureInfo</c> numbers them (0 is Humanoid).</summary>
    public static readonly string[] TypeNames =
    {
        "Humanoid", "Aberration", "Animal", "Construct", "Dragon", "Elemental", "Fey", "Giant", "MagicalBeast",
        "MonstrousHumanoid", "Ooze", "Outsider", "Plant", "Undead", "Vermin",
    };

    /// <summary>PRC8's feat.2da row of Endurance, and what it adds by the book.</summary>
    public const int FeatEndurance = 2568, EnduranceCheckBonus = 4;

    /// <summary>
    /// Endurance by the book (tabletop rules; PHB p93): +4 on the Fortitude saves against heat and cold and the Constitution
    /// checks against hunger, thirst and for holding the breath (in water, in dust, out of it for those that breathe water).
    /// Only where feat.2da row 2568 is Endurance (its label says so): another module's feat there gets nothing.
    /// </summary>
    public static int EnduranceBonus(World w, Creature c) =>
        ForkRaceGaps.Tabletop(w) && HasFeat(w, c, FeatEndurance, ignoreUses: true)
        && w.Resources.TwoDA("feat").Get(FeatEndurance, "LABEL").Replace("_", "").EndsWith("Endurance", StringComparison.OrdinalIgnoreCase)
        && !w.Resources.TwoDA("feat").Get(FeatEndurance, "LABEL").Contains("Cold", StringComparison.OrdinalIgnoreCase)
        && !w.Resources.TwoDA("feat").Get(FeatEndurance, "LABEL").Contains("Heat", StringComparison.OrdinalIgnoreCase)
            ? EnduranceCheckBonus : 0;

    /// <summary>A tabletop-only racialtypes.2da number of the race whose traits the creature has: 0 under classic rules or without the column.</summary>
    static int TraitInt(World w, Creature c, string column) =>
        ForkRaceGaps.Tabletop(w) ? w.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), column, 0) : 0;

    /// <summary>A tabletop-only racialtypes.2da number of the creature's own race, whatever is laid over it (movement stays).</summary>
    static int OwnRaceInt(World w, Creature c, string column) =>
        ForkRaceGaps.Tabletop(w) ? w.Resources.TwoDA("racialtypes").GetInt(c.Race, column, 0) : 0;

    static int OwnInt(World w, Creature c, string local) => ForkRaceGaps.Tabletop(w) ? c.Locals.Ints.GetValueOrDefault(local) : 0;

    /// <summary>
    /// How many times as far as a human the creature sees in poor light: 2 with low-light vision, 4 with the better kind
    /// (ForkPnpLowLight 2), 1 without it and under classic rules.
    /// </summary>
    public static int LowLightScale(World w, Creature c) => !w.Pnp(PnpRule.Vision) ? 1 : Math.Max(ForkSenses.Stage(w, c).LowLight, NightSightOf(w, c) switch
    {
        NightSight.LowLight => 2,
        NightSight.AdvancedLowLight => 4,
        _ => 1,
    });

    /// <summary>The level of protection against cold or heat the creature has by nature (its race's, or its own): 0 none.</summary>
    public static int NaturalProtection(World w, Creature c, bool cold) =>
        Math.Max(0, Math.Max(OwnInt(w, c, cold ? ColdProtLocal : HeatProtLocal), TraitInt(w, c, cold ? "ForkPnpColdProt" : "ForkPnpHeatProt")));

    /// <summary>
    /// Whether the creature breathes. The undead, constructs and elementals (the race row or the one it descends from)
    /// don't, nor does a race with ForkPnpNoBreath or a creature with OW_NO_BREATH; that much holds under classic rules too.
    /// </summary>
    public static bool NeedsBreath(World w, Creature c)
    {
        if (c.Race is RaceConstructRow or RaceElementalRow or RaceUndeadRow) return false;
        if (ForkCreatureType.Of(w, c) is RaceConstructRow or RaceElementalRow or RaceUndeadRow) return false;    // what a class made of it
        if (Nwnx.Plugins.RulesModifiers.ParentRace(w, c.Race) is RaceConstructRow or RaceElementalRow or RaceUndeadRow) return false;
        return OwnInt(w, c, NoBreathLocal) == 0 && TraitInt(w, c, "ForkPnpNoBreath") == 0 && !WaterBreathFromAnItem(w, c, anyAtmosphere: true);
    }

    /// <summary>Melee reach in feet: the creature's own (OW_REACH), else its race's ForkPnpReach, else 5.</summary>
    public static int ReachFeet(World w, Creature c)
    {
        if (OwnInt(w, c, ReachLocal) is > 0 and var own) return own;
        // reach goes with the body: the race row itself, whatever was laid over it
        int feet = ForkRaceGaps.Tabletop(w) ? w.Resources.TwoDA("racialtypes").GetInt(c.Race, "ForkPnpReach", 0) : 0;
        if (feet <= 0) feet = NormalReachFeet;
        // a size change for a while: Large reaches 10 feet, smaller than Large 5
        if (c.SizeShift > 0 && c.Size >= ForkSizeChange.Large) feet = Math.Max(feet, 2 * NormalReachFeet);
        else if (c.SizeShift < 0 && c.Size < ForkSizeChange.Large) feet = NormalReachFeet;
        return feet;
    }

    /// <summary>What a longer reach adds to how far away the creature hits in melee (m): 0 at the usual 5 feet.</summary>
    public static float ExtraReach(World w, Creature c) => Math.Max(0, ReachFeet(w, c) - NormalReachFeet) * FeetToMeters;

    /// <summary>Whether the creature sees ethereal creatures (ForkPnpSeeEthereal, OW_SEE_ETHEREAL).</summary>
    public static bool SeesEthereal(World w, Creature c) => OwnInt(w, c, SeeEtherealLocal) != 0 || TraitInt(w, c, "ForkPnpSeeEthereal") != 0;

    /// <summary>The creature type its race row (or the creature itself) names, or "" when neither does.</summary>
    static string NamedType(World w, Creature c)
    {
        if (!ForkRaceGaps.Tabletop(w)) return "";
        if (c.Locals.Strings.TryGetValue(TypeLocal, out var own) && own.Length > 0) return own;
        if (ForkCreatureType.Name(w, c) is { Length: > 0 } changed) return changed;
        return w.Resources.TwoDA("racialtypes").Get(c.Race, "ForkPnpType");   // a race laid over keeps the type
    }

    /// <summary>The type a stock RACIAL_TYPE_* row stands for.</summary>
    internal static string TypeOfRow(int race) => race switch
    {
        7 => "Aberration", 8 => "Animal", 9 or 19 => "MagicalBeast", 10 => "Construct", 11 => "Dragon", 16 => "Elemental",
        17 => "Fey", 18 => "Giant", 13 => "MonstrousHumanoid", 20 => "Outsider", 24 => "Undead", 25 => "Vermin", 29 => "Ooze",
        _ => "Humanoid",        // the player races, goblinoids, orcs, reptilians, shapechangers
    };

    /// <summary>The creature's type, one of <see cref="TypeNames"/>: what ForkPnpType or OW_TYPE says, else by its race row or the stock race it descends from.</summary>
    public static string CreatureType(World w, Creature c)
    {
        string named = NamedType(w, c);
        if (named.Length > 0) return TypeNames.FirstOrDefault(t => t.Equals(named, StringComparison.OrdinalIgnoreCase)) ?? named;
        const int stockRows = 30;
        return TypeOfRow(c.Race < stockRows ? c.Race : Nwnx.Plugins.RulesModifiers.ParentRace(w, c.Race));
    }

    public static bool IsHumanoid(World w, Creature c) => CreatureType(w, c) == "Humanoid";

    /// <summary>
    /// A spell that works on one creature type only (fork_spell_type.2da) and a target whose race row, or the creature
    /// itself, names another: it has no hold on it. A target that names no type is left to the spell's own script, as before.
    /// </summary>
    public static bool WrongTypeForSpell(World w, GameObject target, int spell)
    {
        if (spell < 0 || target is not Creature c || NamedType(w, c).Length == 0) return false;
        var t = w.Resources.TwoDA("fork_spell_type");
        bool listed = false;
        string type = CreatureType(w, c);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Spell", -1) != spell) continue;
            if (t.Get(r, "Type").Equals(type, StringComparison.OrdinalIgnoreCase)) return false;
            listed = true;
        }
        return listed;
    }

    /// <summary>Climb speed in feet (the creature's own OW_CLIMB_SPEED, else its race's ForkPnpClimb); 0 for those that have none.</summary>
    public static int ClimbSpeed(World w, Creature c) => Math.Max(OwnInt(w, c, ClimbSpeedLocal), OwnRaceInt(w, c, "ForkPnpClimb")) is > 0 and var feet ? feet + ForkFeatGifts.Climb(w, c) : 0;

    /// <summary>The creature goes where climbers go: a spider climber (OW_CLIMB), one with a climb speed, or (tabletop) a player climbing by the skill (<see cref="ForkClimb"/>).</summary>
    public static bool Climbs(World w, Creature c) => IsClimber(c) || !c.IsDead && ClimbSpeed(w, c) > 0 || ForkClimb.BySkill(w, c);

    /// <summary>The creature is on a rock face or ledge only a climber can stand on.</summary>
    public static bool IsClimbing(World w, Creature c) =>
        c.Area is { } area && Climbs(w, c) && !IsBurrowing(c) && !IsFlying(c)
        && area.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) == null
        // Standing inside a placeable's or door's footprint is not a rock face: the climbing view ignores footprints, so
        // without this a player put there rolled Climb checks (random, a quarter speed or none) to walk out of a desk.
        && area.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z, noPlaceables: true, ignoreClosedDoors: true) == null
        && area.Walkmesh.Swimming.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) == null      // deep water is swum, not climbed
        && area.Walkmesh.Climbing.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) != null;

    /// <summary>A spider climber that only goes at half speed where it clings (OW_CLIMB_HALF; XPH wall walker, request 673).</summary>
    public const string ClimbHalfLocal = "OW_CLIMB_HALF";

    /// <summary>It is on a wall or the ceiling with that limit: half speed, and no running.</summary>
    public static bool OnFaceAtHalf(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(ClimbHalfLocal) != 0 && Tabletop(w) && (IsClinging(c) || IsClimbing(w, c));

    /// <summary>What climbing does to the movement rate: the climb speed against a walker's 30 while on a rock face; 1 elsewhere and for spider climbers.</summary>
    public static float ClimbSpeedFactor(World w, Creature c) =>
        ForkWallMaterial.Slips(w, c) ? ForkWallMaterial.Slip(w, c) : OnFaceAtHalf(w, c) ? 0.5f : IsClimber(c) ? 1f : ClimbSpeed(w, c) is not (> 0 and var feet) ? ForkClimb.SpeedFactor(w, c) : !IsClimbing(w, c) ? 1f : feet / WalkerFeet;
}
