using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Classes whose levels count towards something another class gives (the Arcane Hierophant, Races of the Wild p.108-109).
/// fork_stack.2da (Class, What, Base, Match), one row per class and thing:
/// COMPANION - its levels add to the animal companion's level; FAMILIAR - to the familiar's;
/// COMPFAMILIAR - the animal companion is also a familiar, as strong as that of a master of the character's arcane
/// caster levels plus this class's; FEATS - the feats Base's feat table grants by level whose feat.2da label holds Match
/// come at Base level plus this class's (wild shape), and their scripts read that sum as the level in Base;
/// DRUIDARMOR - tabletop rules: in metal armour no divine spells (only those of class Base when it is given) and none of
/// the class's feats with a spell.
/// fork_asf.2da (Feat, MaxAC, Metal): a feat that takes away the arcane spell failure of body armour of at most MaxAC,
/// metal armour only with Metal 1.
/// </summary>
public static class ForkStack
{
    public const string Table = "fork_stack", FailureTable = "fork_asf";
    public const string Companion = "COMPANION", Familiar = "FAMILIAR", CompanionFamiliar = "COMPFAMILIAR", CompanionFeat = "COMPFEAT", Feats = "FEATS", DruidArmor = "DRUIDARMOR";
    const int FeatImprovedEvasion = 212, RaceMagicalBeast = 19, RaceAnimal = 8,ResistanceFrom = 11, SpeakMasterFrom = 5, SpeakKindFrom = 7;
    const string RaceLocal = "OW_COMPANION_RACE";

    /// <summary>The creature's levels in the classes with a row for <paramref name="what"/> (and that Base and Match, when given).</summary>
    public static int Levels(World w, Creature c, string what, int baseClass = -1, string? match = null)
    {
        var t = w.Resources.TwoDA(Table);
        int sum = 0;
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "What").Equals(what, StringComparison.OrdinalIgnoreCase)
                && (baseClass < 0 || t.GetInt(i, "Base", -1) == baseClass)
                && (match == null || t.Get(i, "Match").Equals(match, StringComparison.OrdinalIgnoreCase)))
                sum += CreatureRules.EffectiveClassLevel(c, t.GetInt(i, "Class", -1));
        return sum;
    }

    // ------------------------------------------------------------------ feats by another class's level (wild shape)
    /// <summary>
    /// The feats the creature is due from stacked levels and doesn't have. <paramref name="cls"/> is the class just
    /// raised: the stacking class or the base class itself. A creature with no level in the base class gains nothing.
    /// </summary>
    public static List<int> DueFeats(World w, Creature c, int cls)
    {
        var due = new List<int>();
        var t = w.Resources.TwoDA(Table);
        var feats = w.Resources.TwoDA("feat");
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!t.Get(i, "What").Equals(Feats, StringComparison.OrdinalIgnoreCase)) continue;
            int baseClass = t.GetInt(i, "Base", -1);
            string match = t.Get(i, "Match");
            if (baseClass < 0 || match.Length == 0 || (t.GetInt(i, "Class", -1) != cls && baseClass != cls)) continue;
            int own = CreatureRules.EffectiveClassLevel(c, baseClass), more = Levels(w, c, Feats, baseClass, match);
            if (own <= 0 || more <= 0) continue;
            var granted = CreatureRules.ClassTable(w, baseClass, "FeatsTable");
            for (int r = 0; r < granted.RowCount; r++)
            {
                int feat = granted.GetInt(r, "FeatIndex", -1), at = granted.GetInt(r, "GrantedOnLevel", -1);
                if (feat < 0 || granted.GetInt(r, "List", -1) != 3 || at < 1 || at > own + more || !ProgressionRules.RowApplies(w, granted, r)) continue;
                if (!feats.Get(feat, "LABEL").Contains(match, StringComparison.OrdinalIgnoreCase)) continue;
                if (!c.Feats.Contains(feat) && !due.Contains(feat)) due.Add(feat);
            }
        }
        // Familiar powers that are abilities to use (scry on familiar, PHB p.53): a COMPFEAT row's Base is the master
        // level it comes at and Match the feat. Any class level can bring it, arcane ones count too.
        int familiar = FamiliarPowerLevel(w, c);
        for (int i = 0; familiar > 0 && i < t.RowCount; i++)
            if (t.Get(i, "What").Equals(CompanionFeat, StringComparison.OrdinalIgnoreCase) && familiar >= t.GetInt(i, "Base", int.MaxValue)
                && t.GetInt(i, "Match", -1) is var feat and >= 0 && !c.Feats.Contains(feat) && !due.Contains(feat)) due.Add(feat);
        return due;
    }

    [ThreadStatic] static (uint Creature, int Class, int Extra) _script;

    /// <summary>
    /// While the script of one of the stacked feats runs (wild shape), GetLevelByClass for the base class answers with
    /// the stacking levels added: the script works out forms and duration from it. Dispose to end.
    /// </summary>
    public static IDisposable? ScriptScope(World w, GameObject caster, int feat)
    {
        if (feat < 0 || caster is not Creature c) return null;
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return null;
        string label = w.Resources.TwoDA("feat").Get(feat, "LABEL");
        for (int i = 0; i < t.RowCount; i++)
        {
            if (!t.Get(i, "What").Equals(Feats, StringComparison.OrdinalIgnoreCase)) continue;
            int baseClass = t.GetInt(i, "Base", -1);
            string match = t.Get(i, "Match");
            if (match.Length == 0 || !label.Contains(match, StringComparison.OrdinalIgnoreCase) || CreatureRules.EffectiveClassLevel(c, baseClass) <= 0) continue;
            int more = Levels(w, c, Feats, baseClass, match);
            if (more <= 0) continue;
            var outer = _script;
            _script = (c.Id, baseClass, more);
            return new Scope(outer);
        }
        return null;
    }

    /// <summary>What GetLevelByClass adds for the creature whose stacked feat's script is running.</summary>
    public static int ScriptLevels(Creature c, int cls) => _script.Extra > 0 && _script.Creature == c.Id && _script.Class == cls ? _script.Extra : 0;

    sealed class Scope((uint, int, int) outer) : IDisposable
    {
        public void Dispose() => _script = outer;
    }

    // ------------------------------------------------------------------ arcane spell failure
    /// <summary>Whether a feat of the creature's takes away the arcane spell failure of this body armour.</summary>
    public static bool IgnoresArmourFailure(World w, Creature c, Item armour, int ac)
    {
        var t = w.Resources.TwoDA(FailureTable);
        for (int i = 0; i < t.RowCount; i++)
            if (ac <= t.GetInt(i, "MaxAC", 0) && (t.GetInt(i, "Metal", 0) == 1 || !IsMetal(armour, ac, TorsoOf(armour)))
                && CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) return true;
        return false;
    }

    /// <summary>
    /// Whether body armour is metal: the item's own word (OW_METAL 1 or -1) first; otherwise by its torso model. Padded, leather
    /// and hide armour carry no studs and are not metal (PHB p.35: what a druid may wear); studded leather is (ACBONUS 3, the
    /// base game's torso 22 and 29, as against the hide armour's 43 and 44), and so is everything from the chain shirt up.
    /// Armour that is not metal for its make (dragonhide, wood, root) says so with OW_METAL -1 on the item.
    /// </summary>
    public static bool IsMetalBody(World w, Item item) =>
        item.Locals.Ints.GetValueOrDefault(ForkWeatherSystem.MetalLocal) == 0 && ForkArmor.Metal(w, item) is { } table
            ? table : IsMetal(item, CreatureRules.ArmourItemAC(w, item), TorsoOf(item));

    /// <summary>The base game's parts_chest rows of hide armour (ACBONUS 3 like studded leather, which is metal).</summary>
    static readonly int[] HideTorsos = [43, 44];

    static int TorsoOf(Item item) => item.Template.Has("ArmorPart_Torso") ? (int)CreatureFactory.Wide(item.Template, "ArmorPart_Torso") : -1;

    static bool IsMetal(Item item, int ac, int torso = -1) =>
        item.Locals.Ints.GetValueOrDefault(ForkWeatherSystem.MetalLocal) is not 0 and var said ? said > 0
        : ac >= 4 || ac == 3 && Array.IndexOf(HideTorsos, torso) < 0;

    // ------------------------------------------------------------------ the druid's armour
    /// <summary>
    /// Tabletop rules: a character of a class held to the druid's armour who wears metal armour, or carries a shield
    /// marked as metal, loses divine spells and the class's supernatural and spell-like abilities, while wearing it
    /// and for 24 hours after (PHB p.35: the game clock's hours, kept on the creature as OW_DRUIDARMOR_UNTIL).
    /// </summary>
    public static bool ArmourForbidden(World w, Creature c)
    {
        if (w.Resources.TwoDA(Table).RowCount == 0 || !ForkClassRules.Pnp(w) || !w.Pnp(PnpRule.DruidArmour) || Levels(w, c, DruidArmor) <= 0) return false;
        return c.Equipment.TryGetValue(EquipSlot.Chest, out var worn) && Offends(w, worn, EquipSlot.Chest)
            || c.Equipment.TryGetValue(EquipSlot.LeftHand, out var held) && Offends(w, held, EquipSlot.LeftHand)
            || AfterArmour(w, c);
    }

    /// <summary>Within the 24 hours after the metal came off. A mark more than 24 hours ahead of the clock (the clock went
    /// back: another module, an older save) can't be waited out, so it is dropped.</summary>
    static bool AfterArmour(World w, Creature c)
    {
        int until = c.Locals.Ints.GetValueOrDefault(ArmourUntilLocal);
        if (until <= w.Clock.TotalHours) return false;
        if (until - w.Clock.TotalHours <= ArmourHours) return true;
        c.Locals.Ints.Remove(ArmourUntilLocal);
        return false;
    }

    /// <summary>The game hour (GameClock.TotalHours) until which armour taken off still holds the creature's powers back.</summary>
    public const string ArmourUntilLocal = "OW_DRUIDARMOR_UNTIL";
    public const int ArmourHours = 24;

    /// <summary>Armour or a shield the creature's vows forbid came off: the powers come back 24 game hours later.</summary>
    public static void Unequipped(World w, Creature c, Item item, int bit)
    {
        if (bit is not (EquipSlot.Chest or EquipSlot.LeftHand) || !Offends(w, item, bit)
            || w.Resources.TwoDA(Table).RowCount == 0 || !ForkClassRules.Pnp(w) || !w.Pnp(PnpRule.DruidArmour) || Levels(w, c, DruidArmor) <= 0) return;
        c.Locals.Ints[ArmourUntilLocal] = (int)Math.Min(int.MaxValue, w.Clock.TotalHours + ArmourHours);
        if (c.IsPC) w.Output?.SendMessage(c, ArmourAfterMessage);
    }

    public const string ArmourAfterMessage = "Your nature powers return 24 hours after you took off the metal.";

    /// <summary>Whether the armour stops the spells of this (divine) class: a row without Base stops them all.</summary>
    public static bool ArmourStopsSpells(World w, Creature c, int spellClass)
    {
        if (!ArmourForbidden(w, c)) return false;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "What").Equals(DruidArmor, StringComparison.OrdinalIgnoreCase)
                && CreatureRules.EffectiveClassLevel(c, t.GetInt(i, "Class", -1)) > 0
                && t.GetInt(i, "Base", -1) is var only && (only < 0 || only == spellClass)) return true;
        return false;
    }

    /// <summary>Tells a player who has just put on armour or a shield their vows forbid.</summary>
    public static void Equipped(World w, Creature c, Item item, int bit)
    {
        if (c.IsPC && bit is EquipSlot.Chest or EquipSlot.LeftHand && Offends(w, item, bit) && ArmourForbidden(w, c))
            w.Output?.SendMessage(c, ArmourMessage);
    }

    static bool Offends(World w, Item item, int bit) => bit == EquipSlot.Chest
        ? IsMetalBody(w, item)
        : item.Locals.Ints.GetValueOrDefault(ForkWeatherSystem.MetalLocal) == 0 && ForkShield.Metal(w, item) is { } table ? table : IsMetalShield(item);

    /// <summary>baseitems.2da rows of the game's small and large shields: their cost and weight (9 gp 6 lb, 20 gp 15 lb)
    /// are the PHB's light and heavy steel shields (p.123), while the tower shield is the PHB's great wooden shield.</summary>
    public const int SmallShield = 14, LargeShield = 56;

    /// <summary>The item's own word (OW_METAL 1, or -1 for a wooden one) first; otherwise the small and large shields are
    /// steel and everything else in the left hand (the tower shield, a weapon) is not metal.</summary>
    public static bool IsMetalShield(Item item) =>
        item.Locals.Ints.GetValueOrDefault(ForkWeatherSystem.MetalLocal) is not 0 and var said
            ? said > 0 : item.BaseItem is SmallShield or LargeShield;

    /// <summary>Whether the armour takes this feat away: a feat with a spell that such a class grants, or one it stacks levels for.</summary>
    public static bool ArmourForbids(World w, Creature c, int feat)
    {
        if (!ArmourForbidden(w, c)) return false;
        var feats = w.Resources.TwoDA("feat");
        if (feats.GetInt(feat, "SPELLID", -1) < 0 || feat is NwRules.FeatAnimalCompanion or NwRules.FeatSummonFamiliar) return false;   // calling them is extraordinary
        if (feat == PrcDruidShifting.FeatTrueForm) return false;   // the way back out of a shape is never taken away
        // PRC puts its general feats (the horse menu, End Spell Effects, the maneuvers...) in every class's table, the druid's
        // too: they aren't nature powers, so a plain druid keeps them (request 477).
        if (ProgressionRules.IsUniversalClassFeat(w, feat)) return false;
        var t = w.Resources.TwoDA(Table);
        string label = feats.Get(feat, "LABEL");
        for (int i = 0; i < t.RowCount; i++)
        {
            int cls = t.GetInt(i, "Class", -1);
            if (CreatureRules.EffectiveClassLevel(c, cls) <= 0 || Levels(w, c, DruidArmor) <= 0) continue;
            if (t.Get(i, "What").Equals(Feats, StringComparison.OrdinalIgnoreCase))
            {
                string match = t.Get(i, "Match");
                if (match.Length > 0 && label.Contains(match, StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (t.Get(i, "What").Equals(CompanionFeat, StringComparison.OrdinalIgnoreCase))
            {
                if (t.GetInt(i, "Match", -1) == feat) return true;
            }
            else if (t.Get(i, "What").Equals(DruidArmor, StringComparison.OrdinalIgnoreCase))
            {
                // Only the class's own powers: a feat another of the creature's classes (one not held to the vows) also
                // lists (PRC's shared rows: combat maneuvers, ending one's own spells...) stays.
                var granted = CreatureRules.ClassTable(w, cls, "FeatsTable");
                for (int r = 0; r < granted.RowCount; r++)
                    if (granted.GetInt(r, "FeatIndex", -1) == feat && ProgressionRules.RowApplies(w, granted, r)) return !FromOtherClass(w, c, t, feat);
            }
        }
        return false;
    }

    static bool FromOtherClass(World w, Creature c, OpenWinter.Aurora.Formats.TwoDA t, int feat)
    {
        foreach (var cl in c.Classes)
        {
            bool vowed = false;
            for (int i = 0; i < t.RowCount && !vowed; i++)
                vowed = t.GetInt(i, "Class", -1) == cl.Class && t.Get(i, "What").Equals(DruidArmor, StringComparison.OrdinalIgnoreCase);
            if (vowed) continue;
            var granted = CreatureRules.ClassTable(w, cl.Class, "FeatsTable");
            for (int r = 0; r < granted.RowCount; r++)
                if (granted.GetInt(r, "FeatIndex", -1) == feat) return true;
        }
        return false;
    }

    public const string ArmourMessage ="You can't cast divine spells or use your nature powers in metal armor.";

    /// <summary>Whether the metal is still on (armour in the chest slot, a steel shield in the left hand), as opposed to only its 24 hours after.</summary>
    public static bool MetalWorn(World w, Creature c) =>
        c.Equipment.TryGetValue(EquipSlot.Chest, out var worn) && Offends(w, worn, EquipSlot.Chest)
        || c.Equipment.TryGetValue(EquipSlot.LeftHand, out var held) && Offends(w, held, EquipSlot.LeftHand);

    /// <summary>Game hours left of the 24 after the metal came off (0 when none, or while it is still on).</summary>
    public static int LingerHours(World w, Creature c) =>
        MetalWorn(w, c) ? 0 : Math.Max(0, c.Locals.Ints.GetValueOrDefault(ArmourUntilLocal) - (int)w.Clock.TotalHours);

    /// <summary>What a blocked cast tells the player: the metal still on, or only the days after taking it off.</summary>
    public static string BlockedMessage(World w, Creature c) =>
        LingerHours(w, c) is > 0 and var hours
            ? $"你已脱下金属护甲，但还要再过 {hours} 游戏小时才能施展神术、使用自然能力。" : ArmourMessage;

    // ------------------------------------------------------------------ companion familiar
    /// <summary>The master level the companion's familiar powers follow (arcane caster levels plus the class's), or 0.</summary>
    public static int FamiliarPowerLevel(World w, Creature master)
    {
        if (w.Resources.TwoDA(Table).RowCount == 0) return 0;
        int own = Levels(w, master, CompanionFamiliar);
        if (own <= 0) return 0;
        var classes = w.Resources.TwoDA("classes");
        foreach (var cc in master.Classes)
            if (classes.GetInt(cc.Class, "SpellCaster") != 0 && classes.GetInt(cc.Class, "Arcane") != 0) own += cc.Level;
        return own;
    }

    /// <summary>Tabletop rules: the character gave their familiar up for the companion. Classic rules keep both.</summary>
    public static bool NoFamiliar(World w, Creature master) => ForkClassRules.Pnp(w) && FamiliarPowerLevel(w, master) > 0;

    public const string NoFamiliarMessage = "Your animal companion is your familiar now; you can't call another.";

    /// <summary>The animal companion at the master's side, if any.</summary>
    public static Creature? CompanionOf(World w, Creature master) => w.AllObjects.OfType<Creature>()
        .FirstOrDefault(x => x.Master == master.Id && x.AssociateType == NwRules.AssociateCompanion && !x.IsDestroyed && !x.IsDead);

    static Creature? MasterOf(World w, Creature c) =>
        c.AssociateType == NwRules.AssociateCompanion && w.Get(c.Master) is Creature m ? m : null;

    /// <summary>
    /// A newly called animal companion that is also a familiar: Intelligence 6 at master level 1-2 and one more every
    /// two levels (PHB p.53), Improved Evasion, and it counts as a magical beast.
    /// </summary>
    public static void Empower(World w, Creature master, Creature companion)
    {
        int level = FamiliarPowerLevel(w, master);
        if (level <= 0) return;
        int before = companion.Abilities[NwRules.AbilityInt];
        companion.Abilities[NwRules.AbilityInt] = Math.Max(before, 5 + (level + 1) / 2);
        MoreSkills(companion, before);
        if (!companion.Feats.Contains(FeatImprovedEvasion)) companion.Feats.Add(FeatImprovedEvasion);
        // Empathic link, speak with master (master level 5), speak with animals of its kind (7) (PHB p.53; request
        // 176: the engine acts on these under the tabletop rules only, so they are set under both)
        master.Locals.Ints[ForkFamiliarBond.LinkLocal] = 1;
        if (level >= SpeakMasterFrom) companion.Locals.Ints[ForkFamiliarBond.MasterLocal] = 1;
        else companion.Locals.Ints.Remove(ForkFamiliarBond.MasterLocal);
        if (level >= SpeakKindFrom) companion.Locals.Ints[ForkFamiliarBond.KindLocal] = ForkFamiliarBond.AppearanceBase + companion.AppearanceType;
        else companion.Locals.Ints.Remove(ForkFamiliarBond.KindLocal);
        // Races of the Wild: the animal becomes a magical beast. Any other companion (an elemental) keeps its type.
        if (companion.Race != RaceAnimal) return;
        companion.Locals.Ints[RaceLocal] = companion.Race;
        companion.Race = RaceMagicalBeast;
    }

    /// <summary>
    /// The skill points a higher Intelligence brings an animal (2 + modifier, at least 1, a hit die): half to Listen,
    /// half to Spot, neither past hit dice + 3.
    /// </summary>
    static void MoreSkills(Creature companion, int before)
    {
        static int PerDie(int score) => Math.Max(1, 2 + (int)Math.Floor((score - 10) / 2.0));
        int dice = companion.Classes.Sum(x => x.Level);
        int points = dice * (PerDie(companion.Abilities[NwRules.AbilityInt]) - PerDie(before));
        int[] ranked = [Society.PerceptionSystem.SkillListen, Society.PerceptionSystem.SkillSpot];
        while (points > 0)
        {
            int skill = ranked.OrderBy(k => companion.Skills[k]).First();
            if (companion.Skills[skill] >= dice + 3) return;
            companion.Skills[skill]++;
            points--;
        }
    }

    /// <summary>
    /// The master gained a level: the companion at their side gets its new powers at once, and by the tabletop rules the
    /// familiar of one who has just become a companion familiar's master leaves (without the loss of experience).
    /// </summary>
    public static void LevelGained(World w, Creature master)
    {
        if (FamiliarPowerLevel(w, master) <= 0) return;
        if (CompanionOf(w, master) is { } companion)
        {
            Empower(w, master, companion);
            w.MarkChanged(companion);
        }
        if (!NoFamiliar(w, master)) return;
        foreach (var old in w.AllObjects.OfType<Creature>().ToList())
            if (old.Master == master.Id && old.AssociateType == NwRules.AssociateFamiliar && !old.IsDestroyed) w.Destroy(old);
    }

    [ThreadStatic] static uint _kind;

    /// <summary>
    /// While a harmless spell of the master's runs, their companion familiar answers GetRacialType with the kind it had
    /// before: such spells work on it as on an animal. Dispose to end.
    /// </summary>
    public static IDisposable? HarmlessScope(World w, GameObject caster, int spell)
    {
        if (caster is not Creature c || w.Resources.TwoDA(Table).RowCount == 0) return null;
        uint now = !SpellTable.Hostile(w, spell) && FamiliarPowerLevel(w, c) > 0 ? c.Id : 0;
        if (now == _kind) return null;
        var outer = _kind;
        _kind = now;
        return new KindScope(outer);
    }

    sealed class KindScope(uint outer) : IDisposable
    {
        public void Dispose() => _kind = outer;
    }

    [ThreadStatic] static (uint Creature, int Race) _as;

    /// <summary>While a spell cast on the partner instead of the caster runs, scripts see the partner as the caster's kind
    /// (PHB p.53: shared even if the spell wouldn't affect its kind). Dispose to end.</summary>
    public static IDisposable AsRaceScope(Creature c, int race)
    {
        var outer = _as;
        _as = (c.Id, race);
        return new RaceScope(outer);
    }

    sealed class RaceScope((uint, int) outer) : IDisposable
    {
        public void Dispose() => _as = outer;
    }

    /// <summary>The race scripts see: the creature's own, but see <see cref="HarmlessScope"/> and <see cref="AsRaceScope"/>.</summary>
    public static int ScriptRace(Creature c) => _as.Creature == c.Id && _as.Creature != 0 ? _as.Race : _kind != 0 && c.AssociateType == NwRules.AssociateCompanion && c.Master == _kind
        && c.Race == RaceMagicalBeast && c.Locals.Ints.TryGetValue(RaceLocal, out int before) ? before : c.Race;

    /// <summary>A companion familiar's spell resistance: master level + 5 from master level 11.</summary>
    public static int SpellResistance(World w, Creature c)
    {
        if (c.AssociateType != NwRules.AssociateCompanion || MasterOf(w, c) is not { } master) return 0;
        int level = FamiliarPowerLevel(w, master);
        return level >= ResistanceFrom ? level + 5 : 0;
    }

    /// <summary>Alertness: the master counts as having the feat while the companion familiar is within arm's reach.</summary>
    public static bool Alert(World w, Creature master) =>
        FamiliarPowerLevel(w, master) > 0 && CompanionOf(w, master) is { } near && near.Area != null && near.Area == master.Area
        && Vector3.Distance(near.Position, master.Position) <= ForkCompanion.Touch;

    /// <summary>
    /// Share Spells: a spell the master casts on themself also takes effect on the companion familiar within 5 feet.
    /// Called once the spell has gone off on its caster.
    /// </summary>
    public static void Share(World w, Creature caster, SpellCastInfo info, int spell, int feat)
    {
        if (info.Target != caster.Id || feat >= 0) return;
        bool familiar = FamiliarPowerLevel(w, caster) > 0;
        // 280: a druid's or ranger's companion under the PnP table: spells only, and the master may turn it off
        if (!familiar && !(ForkCompanionTables.Active(w) && SpellTable.UserType(w, spell) == 1)) return;
        if (ForkClassRules.Pnp(w) && caster.Locals.Ints.GetValueOrDefault(ForkCompanion.ShareOffLocal) != 0) return;
        if (CompanionOf(w, caster) is not { } other || other.Area == null || other.Area != caster.Area
            || caster.Locals.Objects.GetValueOrDefault(ForkCompanion.DragonLocal, GameObject.InvalidId) == other.Id
            || Vector3.Distance(caster.Position, other.Position) > ForkCompanion.Touch) return;
        var again = info.Copy();
        again.Target = other.Id;
        again.TargetLocation = other.Location;
        // PHB p.36: shared even if the spell wouldn't affect its kind
        using (ForkClassRules.Pnp(w) ? AsRaceScope(other, caster.Race) : null)
            w.System<SpellSystem>().RunImpact(caster, again);
        ForkCompanion.MarkShared(other, caster, spell);
    }

    /// <summary>
    /// How far apart the two may get before what was shared ends, or null when this isn't a companion familiar:
    /// 5 feet by the tabletop rules, never under the classic ones.
    /// </summary>
    public static float? SharedReach(World w, Creature companion) =>
        MasterOf(w, companion) is { } master && (FamiliarPowerLevel(w, master) > 0 || ForkCompanionTables.Active(w))
            ? ForkClassRules.Pnp(w) ? ForkCompanion.Touch : float.MaxValue : null;

    // ------------------------------------------------------------------ deliver touch spells (PHB p.53)
    /// <summary>Master's local int: 1 = the companion familiar delivers the master's touch spells (set by the class's toggle feat).</summary>
    public const string DeliverLocal = "OW_DELIVER_TOUCH";
    /// <summary>The tag of the emitter and the held charge (Rules.ForkSpellEmitter).</summary>
    public const string DeliverTag = "OW_DELIVER_TOUCH";

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, Dictionary<uint, uint>> _deliverTo = new();

    /// <summary>
    /// A cast is starting (before Rules.ForkSpellEmitter.Begin). A master of 3rd level or more who has asked for it and
    /// is touching the companion familiar as a touch spell is cast at another makes the companion its toucher: the
    /// companion holds the charge. The master casting any other spell loses a charge the companion still holds for them.
    /// Both rule sets.
    /// </summary>
    public static void BeforeCast(World w, GameObject owner, int spell, GameObject? target)
    {
        if (owner is not Creature master || FamiliarPowerLevel(w, master) <= 0) return;
        ForkSpellEmitter.Clear(w, master, DeliverTag);     // one left from a cast that never went off
        var companion = CompanionOf(w, master);
        if (companion != null && ForkSpellEmitter.Held(w, companion) is { Tag: DeliverTag } c && c.Caster == master.Id)
        {
            ForkSpellEmitter.Drop(w, companion);
            _deliverTo.GetOrCreateValue(w).Remove(companion.Id);
        }
        if (companion == null || master.Locals.Ints.GetValueOrDefault(DeliverLocal) == 0 || FamiliarPowerLevel(w, master) < 3) return;
        if (target == null || target == master || target == companion || ForkSpellEmitter.Get(w, master) != null) return;
        if (!SpellTable.Table(w).Get(spell, "Range").Trim().Equals("T", StringComparison.OrdinalIgnoreCase)) return;
        if (companion.Area == null || companion.Area != master.Area || Vector3.Distance(master.Position, companion.Position) > ForkCompanion.Touch) return;
        ForkSpellEmitter.Set(w, master, companion, 1, 0, emitterSenses: true, DeliverTag);
    }

    /// <summary>
    /// The companion took the charge and the target was out of its reach: it goes after the target, attacking a foe
    /// (the hit delivers it) or walking up to anyone else, who gets the charge when the companion reaches them.
    /// </summary>
    public static void Delivering(World w, GameObject holder, GameObject? target, int spell)
    {
        if (holder is not Creature companion || target is not Creature { IsDead: false } to || ForkSpellEmitter.Held(w, companion) is not { Tag: DeliverTag }) return;
        ActionQueues.Clear(w, companion);
        if (SpellTable.Hostile(w, spell)) { companion.Actions.Add(new AttackAction { Target = to.Id }); return; }
        companion.Actions.Add(new MoveAction { TargetObject = to.Id, Target = to.Position, Run = true, Range = 1f });
        _deliverTo.GetOrCreateValue(w)[companion.Id] = to.Id;
        w.After(0.5, () => WatchDelivery(w, companion.Id), persist: false);
    }

    static void WatchDelivery(World w, uint id)
    {
        var map = _deliverTo.GetOrCreateValue(w);
        if (!map.TryGetValue(id, out var toId)) return;
        if (w.Get(id) is not Creature { IsDead: false } companion || ForkSpellEmitter.Held(w, companion) is not { Tag: DeliverTag }
            || w.Get(toId) is not Creature { IsDead: false } to || to.Area != companion.Area) { map.Remove(id); return; }
        if (Vector3.Distance(companion.Position, to.Position) <= ForkSpellEmitter.Reach)
        {
            map.Remove(id);
            ForkSpellEmitter.Deliver(w, companion, to);
            return;
        }
        w.After(0.5, () => WatchDelivery(w, id), persist: false);
    }
}
