using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>Familiars and animal companions (hen_familiar.2da / hen_companion.2da).</summary>
public static partial class CreatureRules
{
    /// <summary>Whether the creature can have a familiar (Summon Familiar feat) or animal companion (Animal Companion feat).</summary>
    public static bool HasAssociateAbility(World w, Creature c, int associateType)
    {
        EnsureInit(w, c);
        return associateType == NwRules.AssociateFamiliar
            ? OwnsFeat(w, c, NwRules.FeatSummonFamiliar)
            : OwnsFeat(w, c, NwRules.FeatAnimalCompanion);
    }

    /// <summary>The level of a summoned associate: familiars follow wizard + sorcerer levels, companions the greater of druid and ranger levels.</summary>
    public static int AssociateLevel(Creature c, int associateType) => associateType == NwRules.AssociateFamiliar
        ? EffectiveClassLevel(c, NwRules.ClassWizard) + EffectiveClassLevel(c, NwRules.ClassSorcerer)
        : Math.Max(EffectiveClassLevel(c, NwRules.ClassDruid), EffectiveClassLevel(c, NwRules.ClassRanger));

    /// <summary>
    /// The same with the levels of classes that stack with them (fork_stack.2da COMPANION / FAMILIAR). Under the tabletop
    /// rules a companion follows the druid level plus half the ranger level (PHB 3.5 p.48: a ranger's effective druid
    /// level is half his ranger level, and it stacks with druid levels); the classic rules keep the greater of the two.
    /// </summary>
    public static int AssociateLevel(World w, Creature c, int associateType) =>
        MasterLevel(w, c, associateType)
        - (associateType == NwRules.AssociateCompanion ? ForkCompanionTables.LevelAdj(w, c.CompanionType) : 0);   // 280

    /// <summary><see cref="AssociateLevel(World, Creature, int)"/> before a stronger PnP companion takes its levels off.</summary>
    public static int MasterLevel(World w, Creature c, int associateType)
    {
        int level = ClassMasterLevel(w, c, associateType);
        if (associateType != NwRules.AssociateCompanion) return level;
        if (level == 0 && ForkTemplates.CompanionOf(w, c) is { } given) level = Math.Max(1, ForkTemplates.ClassLevels(w, c) + given.Offset);   // request 704
        return level > 0 ? ForkCompanionFeats.Apply(w, c, level) : level;   // request 703
    }

    static int ClassMasterLevel(World w, Creature c, int associateType) =>
        (associateType != NwRules.AssociateFamiliar && Combat.ForkClassRules.Pnp(w)
            ? EffectiveClassLevel(c, NwRules.ClassDruid) + EffectiveClassLevel(c, NwRules.ClassRanger) / 2
            : AssociateLevel(c, associateType))
        + (associateType == NwRules.AssociateFamiliar ? 0 : Combat.UltimateRangerRules.CompanionLevels(w, c) + Progression.ForkVariantEffects.CompanionLevels(w, c) + ForkFamiliar.CompanionLevels(w, c))   // 378, 380
        + (w.Resources.TwoDA(Combat.ForkStack.Table).RowCount == 0 ? 0
            : Combat.ForkStack.Levels(w, c, associateType == NwRules.AssociateFamiliar ? Combat.ForkStack.Familiar : Combat.ForkStack.Companion));

    /// <summary>
    /// "Summoned a creature" (dialog.tlk 68518) to a player whose summon or familiar just appeared: measured on nwmain
    /// (visual scenes castlines3, castlines4) for the Summon Familiar feat, SummonFamiliar, EffectSummonCreature and a
    /// wand of Lesser Summoning; an NPC's familiar told the player nothing. (Animal companions: not measured.)
    /// </summary>
    public static void SummonedLine(World w, Creature master)
    {
        if (master.HasPlayer) w.Output?.SendMessage(master, w.TlkStringOverridden(SummonedStrref));
    }

    public const int SummonedStrref = 68518;

    public const string CompanionTooStrong = "Your level is too low for that animal companion.";

    /// <summary>
    /// SummonFamiliar / SummonAnimalCompanion: unsummons the current one and creates the blueprint
    /// for the master's type and level (BASERESREF + two-digit level, falling back to lower levels).
    /// </summary>
    public static Creature? SummonAssociate(World w, Creature master, int associateType)
    {
        EnsureInit(w, master);
        if (master.Area is not { } area) return null;
        bool familiar = associateType == NwRules.AssociateFamiliar;
        if (familiar && Combat.ForkStack.NoFamiliar(w, master))       // tabletop rules: the companion took the familiar's place
        {
            if (master.IsPC) w.Output?.SendMessage(master, Combat.ForkStack.NoFamiliarMessage);
            return null;
        }
        int type = familiar ? master.FamiliarType : master.CompanionType;
        bool pnp = familiar && FamiliarTables.IsPnp(w, master);
        string table = familiar ? FamiliarTables.For(w, master) : ForkCompanionTables.For(w);
        if (familiar && (type < 0 || type == 255 || !FamiliarTables.Valid(w, pnp, type)))
            type = FamiliarTables.Default(w, pnp);
        // Request 704: a template's own companion, for a master whose classes give it none.
        if (!familiar && ClassMasterLevel(w, master, associateType) == 0 && ForkTemplates.CompanionOf(w, master) is { } given) type = given.Row;
        if (!familiar && (type < 0 || type == 255 || !ForkCompanionTables.Valid(w, type))) type = ForkCompanionTables.Default(w);
        var baseRef = w.Resources.TwoDA(table).Get(type, "BASERESREF");
        if (baseRef.Length == 0) return null;
        if (familiar && !ForkTemplateVampire.FamiliarAllowed(w, master, baseRef))   // request 780: a vampire's familiar
        {
            if (master.IsPC) w.Output?.SendMessage(master, "你的魔宠不再愿意接近你。");
            return null;
        }

        // A familiar: the engine's tabletop level (or the classic one), and the classes fork_familiar.2da adds to it.
        int adj = familiar ? 0 : ForkCompanionTables.LevelAdj(w, type);
        int level = (familiar ? ForkFamiliar.Level(w, master) : MasterLevel(w, master, associateType) - adj) + ForkCompanionMod.LevelShift(w, master, familiar, type);   // request 603: a variant's level change
        if (adj > 0 && level < 1)                                     // 280: too strong a companion for this master
        {
            if (master.IsPC) w.Output?.SendMessage(master, CompanionTooStrong);
            return null;
        }
        Creature? summoned = null;
        for (int lvl = Math.Clamp(level, 1, 40); lvl >= 1 && summoned == null; lvl--)
            summoned = w.Creatures.FromBlueprint($"{baseRef}{lvl:00}".ToLowerInvariant());
        summoned ??= w.Creatures.FromBlueprint(baseRef.ToLowerInvariant());
        if (summoned == null) return null;

        foreach (var old in w.AllObjects.OfType<Creature>().ToList())
            if (old.Master == master.Id && old.AssociateType == associateType && !old.IsDestroyed) w.Destroy(old);

        var name = familiar ? master.FamiliarName : master.CompanionName;
        if (name.Length > 0) summoned.Name = new LocString(name);
        summoned.Master = master.Id;
        summoned.AssociateType = associateType;
        summoned.Faction = w.Factions.FactionOf(master) ?? master.Faction;
        if (FamiliarStats.MasterOf(w, summoned) != null)
            summoned.CurrentHitPoints = summoned.MaxHitPoints = MaxHitPoints(w, summoned);
        if (!familiar) Combat.ForkStack.Empower(w, master, summoned);
        if (!familiar) ForkCompanionTables.Equip(w, summoned, level);
        ForkCompanionMod.Apply(w, master, summoned, familiar, type);                   // request 603: what a class variant changes in it
        var offset = new Vector3(MathF.Cos(master.Facing + MathF.PI * 0.75f), MathF.Sin(master.Facing + MathF.PI * 0.75f), 0) * 1.5f;
        var pos = master.Position + offset;
        if (area.Walkmesh.GroundHeight(pos.X, pos.Y, pos.Z, 2f) is { } z) pos.Z = z; else pos = master.Position;
        ForkFamiliar.Shape(w, master, summoned, companion: !familiar);
        w.Inventory.FireSpawnAcquires(summoned);
        w.AddToArea(summoned, area, pos, master.Facing);
        w.RunEvent(summoned, "ScriptSpawn", new Scripting.EventContext());
        ForkFamiliar.Arrived(w, master, summoned, companion: !familiar);
        if (!familiar) ForkCompanionLoss.Clear(master);
        SummonedLine(w, master);
        if (familiar)
        {
            // Native effectidentity replaces every candidate VFX with authored bit markers:
            // SummonFamiliar selects vff_summund (row 36), not polymorph or summon-monster.
            // The independent ground burst stays at the master's position while the familiar appears.
            w.Output?.Notify("appear", summoned, new { animation = 1 });
            var k = EffectConstants.Of(w);
            var arrival = new Effect { Type = k.VisualEffect, Creator = master.Id };
            arrival.Ints[0] = k["VFX_FNF_SUMMON_UNDEAD"];
            arrival.Floats[0] = 1;
            w.System<EffectSystem>().ApplyAtLocation(arrival, k.Instant,
                new Location(area.Id, master.Position, master.Facing * 180 / MathF.PI), 0);
        }
        return summoned;
    }
}
