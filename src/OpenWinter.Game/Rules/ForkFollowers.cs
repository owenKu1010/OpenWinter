using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Functions;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 603 (what the class variants' mounts and companions need that the animal companion table doesn't give; tabletop rules): the special mount, the cohort, the
/// spirit companion's stored spell energy and a dragon familiar's breath.
/// <list type="bullet">
/// <item>Mount (PHB p.45 the paladin's, DMG p.164 "Leadership and mounts"): fork_mount.2da (Label, BASERESREF, Class, MinLevel, Variant optional): <see cref="CallMount"/> calls the row's creature
/// as the master's mount if the master has MinLevel levels in the class (a classes.2da row) and the variant; fork_companion_mod rows with Assoc Mount (and Class, MinLevel) put the steps of the class on it
/// (the paladin mount: bonus HD, natural armour, Strength, Intelligence, evasion, shared spells as the book's table).</item>
/// <item>Cohort (DMG p.106 Leadership): fork_cohort.2da (Label, BASERESREF, Level, LevelAdj, Feat or Variant optional): <see cref="CohortMax"/> is the highest level a master may lead, from its Leadership score
/// (levels + Charisma modifier + the creature integer <see cref="LeaderModLocal"/>, the sum of what the book adds and takes: reputation, a cohort it let die...) by the book's table and no more than two levels under its own;
/// <see cref="CallCohort"/> calls the row's creature if its Level less its LevelAdj is within that. Assoc Cohort rows of fork_companion_mod change it.</item>
/// <item>Spirit companion: Stat Store of fork_companion_mod gives <see cref="SpiritCapLocal"/> spell levels of energy; <see cref="Store"/> puts a spell's level in, <see cref="Spend"/> takes it out.</item>
/// <item>Breath: Stat Breath of fork_companion_mod gives <see cref="BreathDiceLocal"/> d6 of <see cref="BreathTypeLocal"/> energy; <see cref="Breathe"/> blows a cone (9 m, a Reflex save for half, DC 10 + half its levels + its Constitution modifier),
/// not again for 1d4 rounds.</item>
/// </list>
/// </summary>
public static class ForkFollowers
{
    public const string MountTable = "fork_mount", CohortTable = "fork_cohort", KindLocal = "OW_FOLLOWER_KIND", LeaderModLocal = "OW_LEADER_MOD";
    public const string SpiritCapLocal = "OW_SPIRIT_CAP", SpiritStoredLocal = "OW_SPIRIT_STORED", BreathDiceLocal = "OW_BREATH_DICE", BreathTypeLocal = "OW_BREATH_TYPE", BreathNextLocal = "OW_BREATH_NEXT";
    const int AssociateAnimal = 2, AssociateHenchman = 1;
    // Leadership score 1..25+ -> the highest cohort level (DMG Table, Leadership)
    static readonly int[] CohortByScore = [0, 0, 1, 2, 3, 3, 4, 5, 5, 6, 7, 7, 8, 9, 10, 10, 11, 12, 12, 13, 14, 15, 15, 16, 17, 17];

    public static int Leadership(World w, Creature c) =>
        c.TotalLevel + CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha) + c.Locals.Ints.GetValueOrDefault(LeaderModLocal);

    public static int CohortMax(World w, Creature c)
    {
        int score = Math.Clamp(Leadership(w, c), 0, CohortByScore.Length - 1);
        return Math.Max(0, Math.Min(CohortByScore[score], c.TotalLevel - 2));
    }

    static Creature? Spawn(World w, Creature master, string resref, int associateType, string kind)
    {
        if (master.Area is not { } area || resref.Length == 0) return null;
        foreach (var old in w.AllObjects.OfType<Creature>().ToList())
            if (old.Master == master.Id && !old.IsDestroyed && old.Locals.Strings.GetValueOrDefault(KindLocal) == kind) w.Destroy(old);
        var pos = master.Position + new Vector3(MathF.Cos(master.Facing + MathF.PI * 0.75f), MathF.Sin(master.Facing + MathF.PI * 0.75f), 0) * 1.5f;
        if (area.Walkmesh.GroundHeight(pos.X, pos.Y, pos.Z, 2f) is { } z) pos.Z = z; else pos = master.Position;
        if (ObjectFunctions.Spawn(w, 1, resref, area, pos, master.Facing) is not Creature c) return null;
        c.Master = master.Id;
        c.AssociateType = associateType;
        c.Faction = w.Factions.FactionOf(master) ?? master.Faction;
        c.Locals.Strings[KindLocal] = kind; c.Locals.Touch(KindLocal);
        return c;
    }

    /// <summary>Calls the master's special mount (row of fork_mount). The creature, or null: not tabletop, no such row, the class too low, the variant not taken, no area.</summary>
    public static Creature? CallMount(World w, Creature master, int row)
    {
        if (!ForkRaceGaps.Tabletop(w) || w.Resources.TwoDA(MountTable) is not { } t || row < 0 || row >= t.RowCount) return null;
        if (t.GetInt(row, "MinLevel", 0) is > 0 and var need && CreatureRules.ClassLevel(master, t.GetInt(row, "Class", -1)) < need) return null;
        string variant = t.Get(row, "Variant").Trim();
        if (variant.Length > 0 && variant != "****" && !Progression.ForkVariants.Has(w, master, variant)) return null;
        var mount = Spawn(w, master, t.Get(row, "BASERESREF").Trim(), AssociateAnimal, "Mount");
        if (mount == null) return null;
        ForkCompanionMod.Apply(w, master, mount, "Mount", row);
        mount.CurrentHitPoints = mount.MaxHitPoints = CreatureRules.MaxHitPoints(w, mount);
        return mount;
    }

    /// <summary>Calls the master's cohort (row of fork_cohort). The creature, or null: the Leadership feat or the variant missing, the cohort above what the master may lead, no such row.</summary>
    public static Creature? CallCohort(World w, Creature master, int row)
    {
        if (!ForkRaceGaps.Tabletop(w) || w.Resources.TwoDA(CohortTable) is not { } t || row < 0 || row >= t.RowCount) return null;
        if (!t.IsEmpty(row, "Feat") && !CreatureRules.HasFeat(w, master, t.GetInt(row, "Feat", -1), ignoreUses: true)) return null;
        string variant = t.Get(row, "Variant").Trim();
        if (variant.Length > 0 && variant != "****" && !Progression.ForkVariants.Has(w, master, variant)) return null;
        if (t.GetInt(row, "Level", 1) - t.GetInt(row, "LevelAdj", 0) > CohortMax(w, master)) return null;
        var cohort = Spawn(w, master, t.Get(row, "BASERESREF").Trim(), AssociateHenchman, "Cohort");
        if (cohort == null) return null;
        ForkCompanionMod.Apply(w, master, cohort, "Cohort", row);
        return cohort;
    }

    /// <summary>The companion keeps spell energy of the given spell level: false when it has none to give (no Store) or no room.</summary>
    public static bool Store(Creature companion, int spellLevel)
    {
        int cap = companion.Locals.Ints.GetValueOrDefault(SpiritCapLocal), held = companion.Locals.Ints.GetValueOrDefault(SpiritStoredLocal);
        if (cap <= 0 || spellLevel < 0 || held + Math.Max(1, spellLevel) > cap) return false;
        companion.Locals.Ints[SpiritStoredLocal] = held + Math.Max(1, spellLevel); companion.Locals.Touch(SpiritStoredLocal);
        return true;
    }

    /// <summary>Takes spell energy of the given spell level back out; false when it holds less.</summary>
    public static bool Spend(Creature companion, int spellLevel)
    {
        int held = companion.Locals.Ints.GetValueOrDefault(SpiritStoredLocal), cost = Math.Max(1, spellLevel);
        if (held < cost) return false;
        if (held == cost) companion.Locals.Ints.Remove(SpiritStoredLocal); else companion.Locals.Ints[SpiritStoredLocal] = held - cost;
        companion.Locals.Touch(SpiritStoredLocal);
        return true;
    }

    public static Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    /// <summary>The creature breathes its breath at the point (a cone from it): how many it hurt, -1 when it can't (no breath, not ready).</summary>
    public static int Breathe(World w, Creature c, Vector3 at)
    {
        int dice = c.Locals.Ints.GetValueOrDefault(BreathDiceLocal);
        if (dice <= 0 || c.Area is not { } area || w.Time < c.Locals.Ints.GetValueOrDefault(BreathNextLocal)) return -1;
        string kind = c.Locals.Strings.GetValueOrDefault(BreathTypeLocal) ?? "fire";
        var k = EffectConstants.Of(w);
        int type = ForkTemplates.Constant(k, "DAMAGE_TYPE_", kind) ?? CombatK.DamageFire;
        c.Locals.Ints[BreathNextLocal] = (int)(w.Time + 6 * Dice(4)); c.Locals.Touch(BreathNextLocal);
        int dc = 10 + c.TotalLevel / 2 + CreatureRules.AbilityModifier(w, c, NwRules.AbilityCon);
        int roll = 0; for (int i = 0; i < dice; i++) roll += Dice(6);
        int hurt = 0;
        foreach (var id in ObjectFunctions.ShapeList(w, c, 4, 9f, new Location(area.Id, at, c.FacingDegrees), 1, c.Position))
        {
            if (w.Get(id) is not Creature target || target == c || !w.Factions.IsEnemy(c, target)) continue;
            int amount = w.System<CombatSystem>().SavingThrow(target, 2, dc, 0, c) == 0 ? roll : roll / 2;
            if (HitPoints.Damage(w, target, c.Id, amount, type) > 0) hurt++;
        }
        return hurt;
    }
}
