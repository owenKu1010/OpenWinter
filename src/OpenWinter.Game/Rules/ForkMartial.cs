using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A15 (a fork addition): the martial adepts' choices that PRC8 asked in its own conversations, done by the engine by
/// Tome of Battle (2006) — Sudden Recovery (p.33), Psychic Renewal (p.31), the warblade's Weapon Aptitude (p.24), the
/// eternal blade's Eternal Training (p.69) and the jade phoenix mage's spell-fuelled abilities (Arcane Wrath, the
/// augmented Mystic Phoenix and Firebird stances, p.75–76). The system is chosen by itself (<see cref="ForkSystems"/> code
/// <see cref="System"/>, tabletop rules only, the native version by default since C's panel, zh-modern db03d0ed); while PRC8's is played nothing here is used.
/// Readying, learning, the warblade's and swordsage's recovery and Adaptive Style were native before (PrcManeuvers,
/// ManeuverRecovery, ManeuverPlanner) and stay as they are.
/// </summary>
public static class ForkMartial
{
    /// <summary>The ForkSystems code of the native martial choices.</summary>
    public const string System = "MARTIAL";

    public const int FeatSuddenRecovery = 4242, FeatPsychicRenewal = 2890, FeatWeaponAptitude = 3538, FeatEternalTraining = 24127;
    /// <summary>PRC8 spells.2da rows the entry feats cast (they opened the conversations, or used the spell chosen in them).</summary>
    public const int SpellJpmSelect = 19287, SpellArcaneWrath = 19292, SpellMysticPhoenixAugmented = 19298,
        SpellFirebirdAugmented = 19302, SpellEternalSelect = 19308;
    public const int ClassCrusader = 234, ClassSwordsage = 235, ClassWarblade = 236, ClassJadePhoenixMage = 192, ClassEternalBlade = 196;
    /// <summary>Devoted Spirit and Diamond Mind, the disciplines Eternal Training teaches from (discipline bits as PRC8's tables).</summary>
    public const int EternalDisciplines = 2 | 4;

    /// <summary>"Until you rest" marks (cleared by every rest, CreatureRules.Rest).</summary>
    public const string SuddenUsed = "OW_UNTIL_REST_TOB_SUDDEN", AptitudeUsed = "OW_UNTIL_REST_TOB_APT", EternalUsed = "OW_UNTIL_REST_TOB_ETBL";
    /// <summary>The eternal blade's per-encounter mark (PRC8's name, cleared at an encounter's start by ManeuverRecovery).</summary>
    public const string EternalEncounter = "ETBL_Eternal_Training_Expended";
    /// <summary>A maneuver Eternal Training lent for this encounter, and its class.</summary>
    public const string EternalTemp = "OW_TOB_ETBL_TEMP", EternalTempClass = "OW_TOB_ETBL_TEMPCLS";
    /// <summary>PRC8's marks of the jade phoenix stances turned to their other use (its stance scripts set them).</summary>
    public const string MysticOn = "ToB_JPM_MystP", FirebirdOn = "ToB_JPM_FireB";
    public const string WrathLocal = "OW_TOB_WRATH", WrathUntil = "OW_TOB_WRATH_UNTIL";
    public const string FirebirdLevel = "OW_TOB_FIREBIRD", FirebirdUntil = "OW_TOB_FIREBIRD_UNTIL", FirebirdDc = "OW_TOB_FIREBIRD_DC";
    public const string MysticTag = "OW_TOB_JPM_MYSTIC", WrathTag = "OW_NEXT_ATTACK|OW_TOB_WRATH", EternalRaceTag = "OW_TOB_ETBL_RACE";

    /// <summary>Why a request was refused (0 done). The client shows its own text for each.</summary>
    public enum Error
    {
        None = 0, Off = 1, NoFeat = 2, Used = 3, Action = 4, NotExpended = 5, Focus = 6, Points = 7, Weapon = 8, NotCarried = 9,
        Proficiency = 10, InCombat = 11, Encounter = 12, Race = 13, Maneuver = 14, Slot = 15, Stance = 16, Busy = 17,
    }

    public static bool On(World w) => ForkSystems.On(w, System);

    static int Now() => (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    // ------------------------------------------------------------------ recovering one maneuver

    /// <summary>Whether the maneuver is readied and expended by that class (what the recovering feats need).</summary>
    public static bool Expended(World w, Creature c, int cls, int spell) =>
        PrcManeuvers.Exists(w, cls) && CreatureRules.ClassLevel(c, cls) > 0
        && PrcManeuvers.Readied(w, c, cls).Contains(spell) && PrcManeuvers.Expended(w, c, cls).Contains(spell);

    /// <summary>A swift action now (under the tabletop turns; always under the classic ones).</summary>
    static bool Swift(World w, Creature c) => TurnEconomy.Check(w, c, TurnEconomy.Swift, TurnEconomy.PnpMode) is null;

    /// <summary>
    /// Sudden Recovery (ToB p.33): once a day, as a swift action, one expended maneuver is readied again. Crusaders
    /// have no expended maneuver to pick (their granted ones are dealt anew), so it is for warblades and swordsages.
    /// </summary>
    public static Error SuddenRecovery(World w, Creature c, int cls, int spell)
    {
        if (!On(w)) return Error.Off;
        if (!CreatureRules.HasFeat(w, c, FeatSuddenRecovery, ignoreUses: true)) return Error.NoFeat;
        if (c.Locals.Ints.GetValueOrDefault(SuddenUsed) != 0) return Error.Used;
        if (!Expended(w, c, cls, spell)) return Error.NotExpended;
        if (!Swift(w, c)) return Error.Action;
        TurnEconomy.Note(w, c, TurnEconomy.Swift);
        c.Locals.Ints[SuddenUsed] = 1;
        c.Locals.Touch(SuddenUsed);
        Recovered(w, c, cls, spell);
        return Error.None;
    }

    /// <summary>
    /// Psychic Renewal (ToB p.31): expending psionic focus and power points equal to the maneuver's level, as a swift
    /// action, recovers one expended maneuver. No limit a day but the points and the focus.
    /// </summary>
    public static Error PsychicRenewal(World w, Creature c, int cls, int spell)
    {
        if (!On(w)) return Error.Off;
        if (!CreatureRules.HasFeat(w, c, FeatPsychicRenewal, ignoreUses: true)) return Error.NoFeat;
        if (!Expended(w, c, cls, spell)) return Error.NotExpended;
        if (!PsionicFocus.Has(c)) return Error.Focus;
        int cost = Math.Max(0, ManeuverLearning.Entry(w, cls, spell)?.Level ?? 0);
        if (SoulknifeRules.PowerPoints(w, c) < cost) return Error.Points;
        if (!Swift(w, c)) return Error.Action;
        TurnEconomy.Note(w, c, TurnEconomy.Swift);
        PsionicFocus.Expend(w, c);
        SoulknifeRules.DrainPowerPoints(w, c, cost);
        Recovered(w, c, cls, spell);
        return Error.None;
    }

    static void Recovered(World w, Creature c, int cls, int spell)
    {
        if (ManeuverRecovery.RecoverOne(w, c, cls, spell)) ManeuverRecovery.VitalRecovery(w, c);
        w.Output?.FloatingText(c, "1 maneuver recovered.", false);
        w.MarkChanged(c);
    }

    // ------------------------------------------------------------------ Weapon Aptitude

    public const int ClassFighter = 4;

    /// <summary>
    /// Weapon Aptitude's first half (ToB p.24): for feats that ask for fighter levels (Weapon Specialization...) the warblade's
    /// level minus 2 counts as fighter levels, stacking with real ones. The extra fighter levels a feat's MinLevelClass check
    /// adds for <paramref name="cls"/> (0 unless it is the fighter and the native version is played).
    /// </summary>
    public static int FighterLevelsFor(World w, Creature c, int cls) =>
        cls == ClassFighter && On(w) ? Math.Max(0, CreatureRules.ClassLevel(c, ClassWarblade) - 2) : 0;

    /// <summary>The base item columns of feats that are taken for one weapon (Weapon Focus and its kin).</summary>
    public static readonly string[] WeaponFeatColumns =
    [
        "WeaponFocusFeat", "WeaponSpecializationFeat", "WeaponImprovedCriticalFeat", "EpicWeaponFocusFeat",
        "EpicWeaponSpecializationFeat", "EpicWeaponOverwhelmingCriticalFeat", "EpicWeaponDevastatingCriticalFeat", "WeaponOfChoiceFeat",
    ];

    /// <summary>The weapon feats of a base item the character took itself (its own feat list, not items' or effects'), column by column.</summary>
    public static List<(string Column, int Feat)> OwnWeaponFeats(World w, Creature c, int baseItem)
    {
        var list = new List<(string, int)>();
        var items = w.Resources.TwoDA("baseitems");
        if (baseItem < 0 || baseItem >= items.RowCount) return list;
        foreach (var column in WeaponFeatColumns)
            if (Feat(items, baseItem, column) is >= 0 and var feat && c.Feats.Contains(feat)) list.Add((column, feat));
        return list;
    }

    static int Feat(OpenWinter.Aurora.Formats.TwoDA items, int row, string column) =>
        items.ColumnIndex(column) >= 0 && !items.IsEmpty(row, column) ? items.GetInt(row, column, -1) : -1;

    /// <summary>The base items the character has weapon feats for (what Weapon Aptitude can move).</summary>
    public static List<int> AptitudeWeapons(World w, Creature c)
    {
        var list = new List<int>();
        var items = w.Resources.TwoDA("baseitems");
        for (int row = 0; row < items.RowCount; row++)
            if (OwnWeaponFeats(w, c, row).Count > 0) list.Add(row);
        return list;
    }

    /// <summary>A weapon of that base item the character carries (the practice needs one in hand).</summary>
    public static Item? Carried(World w, Creature c, int baseItem) =>
        w.Inventory.AllItems(c).FirstOrDefault(i => !i.IsDestroyed && i.BaseItem == baseItem);

    /// <summary>Whether the character is proficient with the weapon (the tabletop categories when the module has them, else the base item's ReqFeat).</summary>
    public static bool Proficient(World w, Creature c, Item weapon)
    {
        var needed = ForkWeaponProf.Feats(w, weapon, c);
        if (needed.Length == 0)
        {
            var items = w.Resources.TwoDA("baseitems");
            var list = new List<int>();
            for (int i = 0; i < 5; i++) if (Feat(items, weapon.BaseItem, "ReqFeat" + i) is >= 0 and var f) list.Add(f);
            needed = list.ToArray();
        }
        return needed.Length == 0 || needed.Any(f => CreatureRules.HasFeat(w, c, f, ignoreUses: true));
    }

    /// <summary>
    /// Weapon Aptitude (ToB p.24): each day (here: once between rests, out of combat — the hour's practice) the warblade
    /// moves the feats taken for one weapon to another it carries and is proficient with. All of one weapon's feats move
    /// together, so Weapon Specialization still finds its Weapon Focus; a feat with no counterpart for the new weapon (Weapon
    /// of Choice for a weapon that has none) refuses the whole move. The level history moves with them, so levelling down and
    /// up again keeps the new weapon.
    /// </summary>
    public static Error WeaponAptitude(World w, Creature c, int fromBase, int toBase)
    {
        if (!On(w)) return Error.Off;
        if (!CreatureRules.HasFeat(w, c, FeatWeaponAptitude, ignoreUses: true)) return Error.NoFeat;
        if (c.InCombat) return Error.InCombat;
        if (c.Locals.Ints.GetValueOrDefault(AptitudeUsed) != 0) return Error.Used;
        var items = w.Resources.TwoDA("baseitems");
        if (fromBase == toBase || toBase < 0 || toBase >= items.RowCount) return Error.Weapon;
        var moving = OwnWeaponFeats(w, c, fromBase);
        if (moving.Count == 0) return Error.Weapon;
        if (Carried(w, c, toBase) is not { } weapon) return Error.NotCarried;
        if (!Proficient(w, c, weapon)) return Error.Proficiency;
        var map = new Dictionary<int, int>();
        foreach (var (column, feat) in moving)
        {
            if (Feat(items, toBase, column) is not (>= 0 and var to)) return Error.Weapon;
            if (c.Feats.Contains(to)) return Error.Weapon;   // already has it for the new weapon: nothing to move it to
            map[feat] = to;
        }
        for (int i = 0; i < c.Feats.Count; i++)
            if (map.TryGetValue(c.Feats[i], out int to)) c.Feats[i] = to;
        foreach (var level in c.Template.GetList("LvlStatList"))
            foreach (var f in level.GetList("FeatList"))
                if (f.Field("Feat") is { } field && map.TryGetValue((int)f.GetInt("Feat"), out int to))
                    field.Value = Convert.ChangeType(to, field.Value.GetType());
        c.Locals.Ints[AptitudeUsed] = 1;
        c.Locals.Touch(AptitudeUsed);
        w.MarkChanged(c);
        return Error.None;
    }

    // ------------------------------------------------------------------ Eternal Training

    /// <summary>Uses a day (ToB p.69): one, and one more at 3rd, 5th, 7th and 9th eternal blade level.</summary>
    public static int EternalUsesPerDay(int level) => level <= 0 ? 0 : 1 + new[] { 3, 5, 7, 9 }.Count(l => level >= l);

    public static int EternalUsesLeft(World w, Creature c) =>
        Math.Max(0, EternalUsesPerDay(CreatureRules.ClassLevel(c, ClassEternalBlade)) - c.Locals.Ints.GetValueOrDefault(EternalUsed));

    /// <summary>The martial adept class a lent maneuver goes to: the creature's highest of crusader, swordsage and warblade.</summary>
    public static int BladeClass(World w, Creature c) =>
        PrcManeuvers.Classes.Where(k => PrcManeuvers.Exists(w, k) && CreatureRules.ClassLevel(c, k) > 0)
            .OrderByDescending(k => CreatureRules.ClassLevel(c, k)).FirstOrDefault(-1);

    /// <summary>The Devoted Spirit and Diamond Mind maneuvers (not stances) the eternal blade could be lent now, by level.</summary>
    public static Dictionary<int, List<int>> EternalManeuvers(World w, Creature c)
    {
        int cls = BladeClass(w, c);
        if (cls < 0) return new();
        var known = c.Classes.First(x => x.Class == cls).KnownSpells.SelectMany(l => l).ToHashSet();
        return ManeuverLearning.ChoicesByLevel(w, cls, PrcManeuvers.InitiatorLevel(w, c, cls), false, known, EternalDisciplines);
    }

    static Error EternalCommon(World w, Creature c)
    {
        if (!On(w)) return Error.Off;
        if (CreatureRules.ClassLevel(c, ClassEternalBlade) <= 0 || !CreatureRules.HasFeat(w, c, FeatEternalTraining, ignoreUses: true)) return Error.NoFeat;
        if (c.Locals.Ints.GetValueOrDefault(EternalEncounter) != 0) return Error.Encounter;
        if (EternalUsesLeft(w, c) <= 0) return Error.Used;
        return Error.None;
    }

    static void EternalSpend(Creature c)
    {
        c.Locals.Ints[EternalUsed] = c.Locals.Ints.GetValueOrDefault(EternalUsed) + 1;
        c.Locals.Ints[EternalEncounter] = 1;
        c.Locals.Touch(EternalUsed);
        c.Locals.Touch(EternalEncounter);
    }

    /// <summary>
    /// Eternal Training, the first benefit: an insight bonus equal to the Intelligence modifier (if any) on attack and damage
    /// rolls against one kind of creature (racialtypes row; humanoids and outsiders are chosen by their subtype rows), for the
    /// encounter. Removed when the encounter ends or the next begins.
    /// </summary>
    public static Error EternalRace(World w, Creature c, int race)
    {
        if (EternalCommon(w, c) is not Error.None and var why) return why;
        var races = w.Resources.TwoDA("racialtypes");
        if (race < 0 || race >= races.RowCount || races.IsEmpty(race, "Label")) return Error.Race;
        EternalSpend(c);
        Watch(w);
        int bonus = Math.Max(0, CreatureRules.AbilityModifier(w, c, NwRules.AbilityInt));
        var k = Scripting.EffectConstants.Of(w);
        var system = w.System<EffectSystem>();
        system.RemoveWhere(c, e => e.Tag == EternalRaceTag);
        if (bonus > 0)
        {
            var hit = new Scripting.Effect { Type = CombatK.EffectAttackIncrease, SubType = k.Extraordinary, Creator = c.Id, Tag = EternalRaceTag, VersusRace = race, SpellId = ManeuverRecovery.SpellEternalTrainingRace };
            hit.Ints[0] = bonus; hit.Ints[1] = CombatK.AttackBonusMisc;
            system.Apply(hit, k.Permanent, c, 0f);
            if (DamageCostRow(w, bonus) is > 0 and var row)
            {
                var dmg = new Scripting.Effect { Type = CombatK.EffectDamageIncrease, SubType = k.Extraordinary, Creator = c.Id, Tag = EternalRaceTag, VersusRace = race, SpellId = ManeuverRecovery.SpellEternalTrainingRace };
                dmg.Ints[0] = row; dmg.Ints[1] = CombatK.DamageBaseWeapon;
                system.Apply(dmg, k.Permanent, c, 0f);
            }
        }
        w.MarkChanged(c);
        return Error.None;
    }

    /// <summary>
    /// Eternal Training, the second benefit: one Devoted Spirit or Diamond Mind maneuver whose prerequisites the character
    /// meets is known and readied at once for the encounter, recovered the usual way, and forgotten when it ends.
    /// It goes to the creature's martial adept class (<see cref="BladeClass"/>), from that class's list.
    /// </summary>
    public static Error EternalManeuver(World w, Creature c, int spell)
    {
        if (EternalCommon(w, c) is not Error.None and var why) return why;
        int cls = BladeClass(w, c);
        if (cls < 0) return Error.Maneuver;
        var cc = c.Classes.First(x => x.Class == cls);
        var known = cc.KnownSpells.SelectMany(l => l).ToHashSet();
        if (ManeuverLearning.WhySpell(w, cls, PrcManeuvers.InitiatorLevel(w, c, cls), spell, false, known, EternalDisciplines) is not null
            || ManeuverLearning.Entry(w, cls, spell) is not { } m) return Error.Maneuver;
        ForgetLent(w, c);
        EternalSpend(c);
        Watch(w);
        cc.KnownSpells[Math.Clamp(m.Level, 0, 9)].Add(spell);
        PrcManeuvers.AddReadied(c, cls, spell);
        c.Locals.Ints[EternalTemp] = spell;
        c.Locals.Ints[EternalTempClass] = cls;
        w.MarkChanged(c);
        return Error.None;
    }

    /// <summary>Takes back the maneuver Eternal Training lent and its insight bonus (the encounter is over).</summary>
    public static void ForgetLent(World w, Creature c)
    {
        w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == EternalRaceTag);
        int spell = c.Locals.Ints.GetValueOrDefault(EternalTemp), cls = c.Locals.Ints.GetValueOrDefault(EternalTempClass);
        if (spell <= 0) return;
        c.Locals.Ints.Remove(EternalTemp);
        c.Locals.Ints.Remove(EternalTempClass);
        if (c.Classes.FirstOrDefault(x => x.Class == cls) is { } cc)
            foreach (var level in cc.KnownSpells) level.Remove(spell);
        PrcManeuvers.RemoveReadied(c, cls, spell);
        w.MarkChanged(c);
    }

    // ------------------------------------------------------------------ jade phoenix mage

    /// <summary>The arcane classes whose prepared spells or slots can fuel a jade phoenix ability, and what is left at each level (1–9).</summary>
    public static List<(int Class, int Level, int Count)> ArcaneFuel(World w, Creature c)
    {
        var list = new List<(int, int, int)>();
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            int cls = c.Classes[ci].Class;
            if (!w.Resources.TwoDA("classes").Get(cls, "SpellCaster").Equals("1", StringComparison.Ordinal)) continue;
            if (!Progression.ForkVariantEffects.IsArcane(w, c, cls)) continue;
            for (int level = 1; level <= 9; level++)
                if (Fuel(w, c, ci, level) is var n and > 0) list.Add((cls, level, n));
        }
        return list;
    }

    static int Fuel(World w, Creature c, int ci, int level)
    {
        var cc = c.Classes[ci];
        if (CreatureRules.MemorizesSpells(w, cc.Class)) return level < cc.Memorized.Length ? cc.Memorized[level].Count(m => m.Ready) : 0;
        return CreatureRules.SlotsLeft(w, c, ci, level);
    }

    /// <summary>Spends one prepared spell (the first ready one) or one slot of that arcane class at that level; the class's casting ability modifier, or null when there is none.</summary>
    static int? Burn(World w, Creature c, int cls, int level)
    {
        int ci = c.Classes.FindIndex(x => x.Class == cls);
        if (ci < 0 || level < 1 || level > 9 || !Progression.ForkVariantEffects.IsArcane(w, c, cls) || Fuel(w, c, ci, level) <= 0) return null;
        var cc = c.Classes[ci];
        if (CreatureRules.MemorizesSpells(w, cls))
            Spells.SpellSlots.Spend(w, c, new Spells.SpellSlot { Kind = Spells.SlotKind.Memorized, ClassIndex = ci, Class = cls, SlotLevel = level, SpellLevel = level, SlotIndex = cc.Memorized[level].FindIndex(m => m.Ready) });
        else
            Spells.SpellSlots.Spend(w, c, new Spells.SpellSlot { Kind = Spells.SlotKind.Known, ClassIndex = ci, Class = cls, SlotLevel = level, SpellLevel = level });
        int ability = NwRules.AbilityFromLabel(w.Resources.TwoDA("classes").Get(cls, "SpellcastingAbil"));
        return ability >= 0 ? CreatureRules.AbilityModifier(w, c, ability) : 0;
    }

    public enum JpmAbility { Wrath = 1, Mystic = 2, Firebird = 3 }

    /// <summary>
    /// A jade phoenix mage spends a prepared arcane spell or slot of <paramref name="level"/> from <paramref name="cls"/>:
    /// <list type="bullet">
    /// <item>Arcane Wrath (1st level, swift action): +4 on the next attack before the next turn and, if it hits, 1d10 damage a spell level;</item>
    /// <item>Mystic Phoenix stance turned (2nd): damage reduction twice the spell level (at most 10)/evil while it lasts;</item>
    /// <item>Firebird stance turned (6th): for a minute every creature within 10 feet takes 1d6 a spell level at the start of each of
    /// its turns, half fire and half raw magic, Reflex DC 14 + the casting ability modifier for half.</item>
    /// </list>
    /// The stances themselves (turning them, their constant benefits) are PRC8's stance scripts, which set <see cref="MysticOn"/> and <see cref="FirebirdOn"/>.
    /// </summary>
    public static Error JadePhoenix(World w, Creature c, JpmAbility ability, int cls, int level)
    {
        if (!On(w)) return Error.Off;
        int jpm = CreatureRules.ClassLevel(c, ClassJadePhoenixMage);
        int needs = ability switch { JpmAbility.Wrath => 1, JpmAbility.Mystic => 2, JpmAbility.Firebird => 6, _ => 99 };
        if (jpm < needs) return Error.NoFeat;
        if (ability == JpmAbility.Mystic && c.Locals.Ints.GetValueOrDefault(MysticOn) == 0) return Error.Stance;
        if (ability == JpmAbility.Firebird && c.Locals.Ints.GetValueOrDefault(FirebirdOn) == 0) return Error.Stance;
        if (ability == JpmAbility.Wrath && !Swift(w, c)) return Error.Action;
        int ci = c.Classes.FindIndex(x => x.Class == cls);
        if (ci < 0 || level < 1 || level > 9 || Fuel(w, c, ci, level) <= 0 || !Progression.ForkVariantEffects.IsArcane(w, c, cls)) return Error.Slot;
        if (ability == JpmAbility.Wrath) TurnEconomy.Note(w, c, TurnEconomy.Swift);
        int modifier = Burn(w, c, cls, level) ?? 0;
        var k = Scripting.EffectConstants.Of(w);
        var system = w.System<EffectSystem>();
        switch (ability)
        {
            case JpmAbility.Wrath:
                Watch(w);
                system.RemoveWhere(c, e => e.Tag == WrathTag);
                var hit = new Scripting.Effect { Type = CombatK.EffectAttackIncrease, SubType = k.Supernatural, Creator = c.Id, Tag = WrathTag, SpellId = SpellArcaneWrath };
                hit.Ints[0] = 4; hit.Ints[1] = CombatK.AttackBonusMisc;
                system.Apply(hit, k.Temporary, c, 6f);
                c.Locals.Ints[WrathLocal] = level;
                c.Locals.Ints[WrathUntil] = Now() + 6;
                break;
            case JpmAbility.Mystic:
                system.RemoveWhere(c, e => e.Tag == MysticTag);
                var dr = new Scripting.Effect { Type = k.DamageReduction, SubType = k.Supernatural, Creator = c.Id, Tag = MysticTag, SpellId = SpellMysticPhoenixAugmented };
                dr.Ints[0] = Math.Min(10, 2 * level);
                dr.Strings[ForkReduction.BypassString] = "Evil";
                system.Apply(dr, k.Permanent, c, 0f);
                break;
            case JpmAbility.Firebird:
                c.Locals.Ints[FirebirdLevel] = level;
                c.Locals.Ints[FirebirdUntil] = Now() + 60;
                c.Locals.Ints[FirebirdDc] = 14 + modifier;
                break;
        }
        w.MarkChanged(c);
        return Error.None;
    }

    /// <summary>Each round of a player in combat (PrcManeuvers.OnRoundStart): the Firebird aura burns, the turned stances' extras end with them.</summary>
    public static void OnRoundStart(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(WrathUntil) is > 0 and var wrath && wrath <= Now()) { c.Locals.Ints.Remove(WrathLocal); c.Locals.Ints.Remove(WrathUntil); }
        if (c.Locals.Ints.GetValueOrDefault(MysticOn) == 0 && c.Effects.Any(e => e.Tag == MysticTag))
            w.System<EffectSystem>().RemoveWhere(c, e => e.Tag == MysticTag);
        int level = c.Locals.Ints.GetValueOrDefault(FirebirdLevel);
        if (level <= 0) return;
        if (c.Locals.Ints.GetValueOrDefault(FirebirdUntil) <= Now() || c.Locals.Ints.GetValueOrDefault(FirebirdOn) == 0 || c.IsDead)
        {
            c.Locals.Ints.Remove(FirebirdLevel); c.Locals.Ints.Remove(FirebirdUntil); c.Locals.Ints.Remove(FirebirdDc);
            return;
        }
        FirebirdBurn(w, c, level, c.Locals.Ints.GetValueOrDefault(FirebirdDc, 14));
    }

    /// <summary>10 feet, in metres.</summary>
    public const float FirebirdRadius = 3.048f;

    public static void FirebirdBurn(World w, Creature c, int level, int dc)
    {
        if (c.Area is not { } area) return;
        foreach (var t in area.Objects.OfType<Creature>().Where(x => x != c && !x.IsDead && Vector3.Distance(x.Position, c.Position) <= FirebirdRadius).ToList())
        {
            int amount = w.System<CombatSystem>().Dice.Roll(level, 6);
            if (CreatureRules.RollSave(w, t, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, c) != CreatureRules.SaveFailed) amount /= 2;
            if (amount <= 0) continue;
            int fire = amount / 2;
            HitPoints.Damage(w, t, c.Id, new Dictionary<int, int> { [CombatK.DamageFire] = fire, [CombatK.DamageMagical] = amount - fire });
        }
    }

    // ------------------------------------------------------------------ watching the combat

    static readonly ConditionalWeakTable<World, object> Watched = [];

    /// <summary>Hooks the attack and leaving combat once per world: Arcane Wrath's dice, and the end of what lasts an encounter.</summary>
    static void Watch(World w)
    {
        if (Watched.TryGetValue(w, out _)) return;
        Watched.Add(w, new object());
        var combat = w.System<CombatSystem>();
        combat.AttackResolved += o => Struck(w, o);
        combat.CombatLeft += c => ForgetLent(w, c);
    }

    static void Struck(World w, AttackOutcome o)
    {
        if (o.Context.Attacker is not Creature c || c.Locals.Ints.GetValueOrDefault(WrathLocal) is not (> 0 and var level)) return;
        c.Locals.Ints.Remove(WrathLocal);
        c.Locals.Ints.Remove(WrathUntil);
        if (!o.Hit || o.Context.Target is not { } target) return;
        int amount = w.System<CombatSystem>().Dice.Roll(level, 10);
        HitPoints.Damage(w, target, c.Id, amount, CombatK.DamageMagical);
    }

    static int DamageCostRow(World w, int amount)
    {
        var t = w.Resources.TwoDA("iprp_damagecost");
        int best = 0, bestDie = 0;
        for (int r = 1; r < t.RowCount; r++)
            if (t.GetInt(r, "NumDice", -1) == 0 && t.GetInt(r, "Die", 0) is var die && die <= amount && die > bestDie) (best, bestDie) = (r, die);
        return best;
    }
}
