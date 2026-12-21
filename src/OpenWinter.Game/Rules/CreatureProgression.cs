using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>Experience, level loss and alignment.</summary>
public static partial class CreatureRules
{
    /// <summary>
    /// The highest character level. The original's cap of 40 is lifted: without one set, the levels end where their
    /// experience no longer fits (<see cref="NoLevelCap"/>). NWNX_MAXLEVEL_MAX sets a cap of 40 or more.
    /// </summary>
    public static readonly int MaxLevel = MaxLevelFrom(Environment.GetEnvironmentVariable("NWNX_MAXLEVEL_MAX"));

    public const int StandardMaxLevel = 40;

    /// <summary>The last level whose experience is a 32-bit number: what "no cap" comes to.</summary>
    public const int NoLevelCap = 2072;

    /// <summary>The last level exptable.2da decides; the ones after it go by the Epic Level Handbook's formula.</summary>
    public const int LastTableLevel = 20;

    /// <summary>The level cap a NWNX_MAXLEVEL_MAX value gives: 40 or more; without a usable one there is none.</summary>
    public static int MaxLevelFrom(string? value) =>
        int.TryParse(value?.Trim(), out int n) && n is >= StandardMaxLevel and <= NoLevelCap ? n : NoLevelCap;

    /// <summary>
    /// XP needed to reach a character level: exptable.2da up to level 20 (a level it has no experience for can't be
    /// reached), then level x (level - 1) / 2 x 1000 (Epic Level Handbook, table 1-2).
    /// </summary>
    public static int XPForLevel(World w, int level)
    {
        if (level <= 1) return 0;
        if (level > LastTableLevel) return level > NoLevelCap ? int.MaxValue : level * (level - 1) / 2 * 1000;
        var t = w.Resources.TwoDA("exptable");
        int row = level - 1;
        // 0xFFFFFFFF, the original's mark for a level that isn't there, reads as -1.
        return row < t.RowCount && t.GetInt(row, "XP", -1) is >= 0 and var xp ? xp : int.MaxValue;
    }

    /// <summary>The highest level an amount of XP allows.</summary>
    public static int LevelForXP(World w, int xp)
    {
        int level = 1;
        while (level < MaxLevel && XPForLevel(w, level + 1) is var need and < int.MaxValue && need <= xp) level++;
        return level;
    }

    /// <summary>True when the creature has enough XP for its next level (the level-up itself is the player's choice).</summary>
    public static bool CanLevelUp(World w, Creature c) => !ForkSimulacrum.Is(c) && c.TotalLevel < MaxLevel && NextLevelXP(w, c) is var need and < int.MaxValue && c.Experience >= need;

    /// <summary>The experience the next level asks: a dragon's level-adjustment steps (request 671) have each used one up.</summary>
    public static int NextLevelXP(World w, Creature c) => XPForLevel(w, c.TotalLevel + 1 + c.Locals.Ints.GetValueOrDefault(ForkDragons.LaStepsLocal));

    /// <summary>
    /// SetXP: sets experience. Raising it only makes level-ups available; lowering it below the
    /// current level's requirement removes levels (using the character's level history).
    /// A player is told the change as the original does (levelup scene): "Experience Points Gained:  N" or
    /// "Experience Points Lost:  N" (TLK 8263 / 8264), and, when a level first becomes available, TLK 8302 in
    /// the chat with "*Level Up!*" (TLK 53242) over the head and gui_level_up (both client side).
    /// </summary>
    public static void SetXP(World w, Creature c, int xp)
    {
        EnsureInit(w, c);
        xp = Math.Max(0, xp);
        // NWNX_ON_SET_EXPERIENCE: a skip keeps the experience, or sets its result instead (nwnx_events_creature).
        if (Nwnx.NwnxEvent.Begin(w, "NWNX_ON_SET_EXPERIENCE", c)?.Add("XP", xp) is { } ev)
        {
            bool skipped = ev.Before();
            if (!skipped) SetXPNow(w, c, xp);
            else if (ev.HasResult && int.TryParse(ev.Result, out var r)) SetXPNow(w, c, Math.Max(0, r));
            ev.After();
            return;
        }
        SetXPNow(w, c, xp);
    }

    static void SetXPNow(World w, Creature c, int xp)
    {
        bool couldLevel = CanLevelUp(w, c);
        int before = c.Experience;
        c.Experience = xp;
        Combat.ForkDeeds.Gained(w, c, before, xp);
        int allowed = LevelForXP(w, xp);
        bool lost = false;
        // The Hit Dice a template gave (a lycanthrope's) are not the player's levels: they stay while experience drops.
        while (c.TotalLevel - TemplateLevels(c) > allowed && c.TotalLevel > 1 && LevelDown(w, c)) lost = true;
        if (lost) SyncHitPoints(w, c);
        if (c.IsPC)
        {
            if (xp != before)
                w.Output?.SendFeedback(c, xp > before ? $"{Tlk(w, 8263, "Experience Points Gained: ")} {xp - before}" : $"{Tlk(w, 8264, "Experience Points Lost: ")} {before - xp}", FeedbackKind.Message, xp > before ? 182 : 183);
            bool canLevel = CanLevelUp(w, c);
            bool ready = canLevel && !couldLevel;
            w.Output?.Notify("xp-changed", c, new
            {
                xp,
                level = c.TotalLevel,
                nextLevelXp = c.TotalLevel < MaxLevel ? NextLevelXP(w, c) : -1,
                canLevelUp = canLevel,
                levelLost = lost,
                // A level just became available: the client floats this over the player and plays gui_level_up.
                levelUpReady = ready,
                creature = c.Id,
                feedback = ready ? Tlk(w, 53242, "Level Up!") : "",
            }, c);
            if (ready) w.Output?.SendFeedback(c, Tlk(w, 8302, "Your character has gained enough experience to advance a level."), FeedbackKind.Message, 11);
        }
        if (lost) w.MarkChanged(c);
    }

    // Module TLK overrides (SetTlkOverride) apply, as to every engine string.
    static string Tlk(World w, int strref, string fallback) => w.TlkStringOverridden(strref) is { Length: > 0 } s ? s : fallback;

    /// <summary>
    /// Adds XP (non-positive amounts are ignored). Not scaled by the module XP scale, like the original. GiveXPToCreature
    /// and kill experience pass <paramref name="multiclassPenalty"/>: the original takes 20% off for each class out of
    /// step (killxp2: a wizard 1 / rogue 1 / fighter 3 elf given 100 got 80, given 7 got 5).
    /// </summary>
    public static void GiveXP(World w, Creature c, int amount, bool multiclassPenalty = false)
    {
        if (multiclassPenalty) amount = (int)decimal.Truncate(amount * MulticlassXPFactor(w, c));
        if (amount <= 0) return;
        if (ForkResonance.Split(w, c, amount)) return;   // request 597 item 10: a group in psionic resonance shares it
        AddXP(w, c, amount);
    }

    internal static void AddXP(World w, Creature c, int amount)
    {
        if (amount <= 0) return;
        long total = (long)c.Experience + amount;
        SetXP(w, c, (int)Math.Min(int.MaxValue, total));
    }

    /// <summary>
    /// The multiclass experience factor: 20% off for each class more than one level below the highest, counting only
    /// classes with classes.2da XPPenalty (not prestige classes) and leaving out the race's favoured class
    /// (racialtypes.2da Favored; "****" means the highest class). Measured once: an elf wizard 1 / rogue 1 /
    /// fighter 3 gets 80% (killxp, killxp2).
    /// A class a feat makes favoured (fork_favored.2da) is left out as well; the race keeps its own.
    /// </summary>
    public static decimal MulticlassXPFactor(World w, Creature c)
    {
        var classes = w.Resources.TwoDA("classes");
        var (favored, highest) = FavoredClasses(w, c);
        // A feat may make a class a favoured one besides the race's (fork_favored.2da).
        var byFeat = ForkFavored.Classes(w, c);
        var counted = c.Classes.Where(cc => cc.Level > 0 && !favored.Contains(cc.Class) && !byFeat.Contains(cc.Class) && classes.GetInt(cc.Class, "XPPenalty", 0) != 0)
            .Select(cc => cc.Level).OrderByDescending(l => l).ToList();
        // With no fixed favoured class, the highest class is the favoured one.
        if (highest && counted.Count > 0) counted.RemoveAt(0);
        if (counted.Count < 2) return 1m;
        int top = counted[0];
        int behind = counted.Count(l => top - l > 1);
        return Math.Max(0m, 1m - 0.2m * behind);
    }

    /// <summary>
    /// A race's second favoured class (a fork addition, tabletop rules): racialtypes.2da ForkPnpFavored2, a classes.2da row;
    /// -1 without one and under classic rules. Both count (a reborn dragonborn keeps its race's and gains fighter).
    /// </summary>
    public static int SecondFavoredClass(World w, int race) =>
        ForkRaceGaps.Tabletop(w) ? w.Resources.TwoDA("racialtypes").GetInt(race, "ForkPnpFavored2", -1) : -1;

    /// <summary>
    /// The creature's favoured classes: its race's (Favored or ForkPnpFavored, and ForkPnpFavored2) and those of a race laid
    /// over it (<see cref="ForkRaceOverlay"/>), which add to its own. Highest: one of them is "any", the highest class.
    /// </summary>
    public static (HashSet<int> Fixed, bool Highest) FavoredClasses(World w, Creature c)
    {
        var races = w.Resources.TwoDA("racialtypes");
        var set = new HashSet<int>();
        bool highest = false;
        void Add(int race)
        {
            int favored = race < races.RowCount ? ForkRacePnp.RaceInt(w, race, "Favored", "ForkPnpFavored", -1) : -1;
            if (favored < 0) highest = true;
            else set.Add(favored);
            if (race < races.RowCount && SecondFavoredClass(w, race) is >= 0 and var second) set.Add(second);
        }
        Add(c.Race);
        if (ForkRaceGaps.Tabletop(w) && ForkRaceOverlay.Of(c) is >= 0 and var over && over != c.Race) Add(over);
        return (set, highest);
    }

    /// <summary>Loses the most recent level between NWNX_ON_LEVEL_DOWN_BEFORE and _AFTER.</summary>
    public static bool LevelDown(World w, Creature c)
    {
        var ev = LevelDownBefore(w, c);
        bool ok = RemoveLastLevel(w, c);
        // 降级：招式的授予/已消耗/准备名单都作废（否则会留着已经不会的招式）
        if (ok && c.IsPC)
            foreach (int mc in new[] { 234, 235, 236 })
            {
                OpenWinter.Game.Rules.ManeuverLearning.TrimKnown(w, c, mc);   // 超编的招式退回去
                OpenWinter.Game.Rules.PrcManeuvers.Sanitize(w, c, mc);
            }
        ev?.After();
        return ok;
    }

    /// <summary>NWNX_ON_LEVEL_DOWN's _BEFORE half, for level losses made some other way (the caller runs After).</summary>
    public static Nwnx.NwnxEvent? LevelDownBefore(World w, Creature c)
    {
        var ev = Nwnx.NwnxEvent.Begin(w, "NWNX_ON_LEVEL_DOWN", c);
        ev?.Before();
        return ev;
    }

    /// <summary>The level history field that marks a level a template gave (its label), not one the character chose (request 363).</summary>
    public const string TemplateLevelField = "OwTemplate";

    /// <summary>How many of the creature's levels a template gave.</summary>
    public static int TemplateLevels(Creature c) => c.Template.GetList("LvlStatList").Count(e => e.Has(TemplateLevelField));

    /// <summary>Undoes the most recent level the character took from the level history (LvlStatList), leaving the Hit Dice templates gave. False if there is none to undo.</summary>
    public static bool RemoveLastLevel(World w, Creature c)
    {
        var history = c.Template.GetList("LvlStatList");
        if (history.Count == 0 || history.Count != c.TotalLevel) return false;
        int at = history.FindLastIndex(e => !e.Has(TemplateLevelField));
        return at >= 0 && RemoveLevelAt(w, c, at);
    }

    /// <summary>Undoes the level at that place in the level history, whichever it is (a template's Hit Die taken back).</summary>
    public static bool RemoveLevelAt(World w, Creature c, int at)
    {
        var history = c.Template.GetList("LvlStatList");
        if (history.Count == 0 || history.Count != c.TotalLevel || at < 0 || at >= history.Count) return false;
        var entry = history[at];
        int cls = (int)entry.GetInt("LvlStatClass");
        int ci = ClassIndex(c, cls);
        if (ci < 0) return false;

        Progression.GreatAbilities.Migrate(w, c);
        var cc = c.Classes[ci];
        cc.Level--;
        if (cc.Level <= 0 && ForkRaceCast.Levels(w, c, cc.Class) == 0) c.Classes.RemoveAt(ci);
        c.BaseHitPoints -= (int)entry.GetInt("LvlStatHitDie");
        var skills = entry.GetList("SkillList");
        for (int i = 0; i < skills.Count && i < c.Skills.Length; i++)
            c.Skills[i] = Math.Max(0, c.Skills[i] - (sbyte)skills[i].GetInt("Rank"));
        foreach (var f in entry.GetList(Progression.ForkPickGroups.RepeatField))
            Progression.ForkPickGroups.AddRepeat(c, (int)f.GetInt("Feat"), -1);
        foreach (var f in entry.GetList("FeatList"))
        {
            int feat = (int)f.GetInt("Feat");
            if (c.Feats.Remove(feat) && Progression.GreatAbilities.Ability(feat) is >= 0 and var great) c.Abilities[great]--;
            c.FeatUses.Remove(feat);
        }
        if (entry.Has("LvlStatAbility"))
        {
            int ab = (int)entry.GetInt("LvlStatAbility");
            if (ab >= 0 && ab < 6) c.Abilities[ab]--;
        }
        // 进阶职业推高本职时学的法术记在本职（OwLearnInto）
        var learntInto = entry.Has("OwLearnInto") ? c.Classes.FirstOrDefault(k => k.Class == (int)entry.GetInt("OwLearnInto")) : cc.Level > 0 ? cc : null;
        if (learntInto != null)
            for (int lvl = 0; lvl < 10; lvl++)
                foreach (var k in entry.GetList($"KnownList{lvl}"))
                    learntInto.KnownSpells[lvl].Remove((int)k.GetInt("Spell"));
        // The class this level raised by choice learnt the level's spells (a level recorded without OwLearnInto).
        var raisedClasses = entry.Has("OwLearnInto") ? new List<CreatureClass>() : new[] { CastAdvanceField, CastAdvanceDivineField }.Where(entry.Has)
            .Select(f => c.Classes.FirstOrDefault(k => k.Class == (int)entry.GetInt(f))).OfType<CreatureClass>().ToList();
        if (raisedClasses.Count > 0)
            for (int lvl = 0; lvl < 10; lvl++)
                foreach (var k in entry.GetList($"KnownList{lvl}"))
                    raisedClasses.FirstOrDefault(r => r.KnownSpells[lvl].Contains((int)k.GetInt("Spell")))?.KnownSpells[lvl].Remove((int)k.GetInt("Spell"));
        foreach (var k in c.Classes) k.CastAdvance = null;
        // Invocations, utterances and mysteries of the level: out of the class's known spells (PRC8's own arrays: PrcKnownLearning.LevelLost).
        if (entry.Has(PrcKnownLearning.LevelField))
            PrcKnownLearning.LevelLost(w, c, cls, at + 1, entry.GetList(PrcKnownLearning.LevelField).Select(k => (int)k.GetInt("Spell")).ToList());
        if (entry.Has("OwSpSwapClass"))
            SpontaneousLearning.UndoSwap(c, (int)entry.GetInt("OwSpSwapClass"), (int)entry.GetInt("OwSpSwapLevel", -1),
                (int)entry.GetInt("OwSpSwapForget", -1), (int)entry.GetInt("OwSpSwapLearn", -1));
        ForkSpellLists.TakeBack(c, entry);
        history.RemoveAt(at);
        ForkClassAdvance.Forget(c);
        Progression.ForkVariantEffects.SetLocals(w, c);   // fork_variant SetLocal: a variant the lost level carried ends (request 418)
        ForkTemplateClass.Sync(w, c);                    // a template class goes back a stage (request 549)
        return true;
    }

    /// <summary>
    /// The benefits of a full rest (ForceRest): effects end (all but permanent supernatural and unyielding
    /// ones), then hit points, spells, spell-like abilities and feat uses are restored.
    /// </summary>
    /// <summary>Request 780: an effect whose tag begins with this stays through a rest (it can still be dispelled), tabletop rules.</summary>
    public const string KeepThroughRestTag = "OW_KEEP_REST";

    public static bool KeptThroughRest(World w, Scripting.Effect e) =>
        e.Tag.StartsWith(KeepThroughRestTag, StringComparison.Ordinal) && Combat.ForkClassRules.Pnp(w);

    public static void Rest(World w, Creature c)
    {
        EnsureInit(w, c);
        var k = Scripting.EffectConstants.Of(w);
        w.System<EffectSystem>().RemoveWhere(c, e => e.SubType != k.Unyielding && !(e.SubType == k.Supernatural && e.DurationType == k.Permanent) && !KeptThroughRest(w, e));
        // A polymorph that resting ended changes the creature back at once.
        w.System<EffectSystem>().FinishPolymorphEnd(c);
        ForkBonuses.Rested(w, c);
        ForkForms.Rested(w, c);
        ForkRunescars.Rested(c);
        LegacyAbilities.Rested(w, c);                        // request 694: a legacy item's uses of the day
        ForkMadness.Refresh(w, c);
        SyncHitPoints(w, c);
        // Where time doesn't pass there is no natural healing: rest gives back spells and uses, not hit points (DMG 3.5 p.148).
        if (ForkPlaneTraits.Timeless(w, c)) c.CurrentHitPoints = Math.Min(c.CurrentHitPoints, c.MaxHitPoints);
        else
        {
            Nonlethal.Clear(w, c);
            // Full hit points: the maximum (a creature over it, as a polymorph can leave one, comes down to it); a living construct heals nothing by resting (request 485).
            c.CurrentHitPoints = ForkConstruct.NoNaturalHealing(w, c) ? Math.Min(c.CurrentHitPoints, c.MaxHitPoints) : c.MaxHitPoints;
            if (c.CurrentHitPoints >= 0 && !c.IsPC) ForkConstruct.Up(w, c);
        }
        RestoreSpells(w, c);
        RestoreFeatUses(w, c);
        w.Inventory.RestoreUsesPerDay(c);                    // 每日次数的物品属性（祝福之鞘等）休息回满
        Progression.ForkChoice.Rested(w, c);                 // request 670: choices made anew after a rest
        // How long the rest stood for, for whoever follows a rest by its "until you rest" mark (request 177).
        ForkRestTime.Mark(w, c);
        ForkFatigue.SleptInArmour(w, c);
        // A module's "until you rest" marks (a fork convention, e.g. a fallen companion that can't be called back yet).
        foreach (var name in c.Locals.Ints.Keys.Where(k => k.StartsWith("OW_UNTIL_REST_", StringComparison.Ordinal)).ToList())
            c.Locals.Ints.Remove(name);
        // A bonded companion's own affairs move on with each rest (Dragonkith's lair troubles).
        if (c.Locals.Objects.ContainsKey(Combat.ForkCompanion.DragonLocal)) w.Scripts?.Run(Combat.ForkCompanion.RestScript, c.Id);
        ForkRaceWords.OnRest(w, c);
        ForkLegacyCost.Rested(w, c);   // request 760
        w.MarkChanged(c);
    }

    // ------------------------------------------------------------------ alignment

    /// <summary>ALIGNMENT_LAWFUL/NEUTRAL/CHAOTIC for a law/chaos value (70+ lawful, 30- chaotic).</summary>
    public static int LawChaos(int value) => value >= 70 ? NwRules.AlignLawful : value <= 30 ? NwRules.AlignChaotic : NwRules.AlignNeutral;
    public static int GoodEvil(int value) => value >= 70 ? NwRules.AlignGood : value <= 30 ? NwRules.AlignEvil : NwRules.AlignNeutral;

    /// <summary>
    /// AdjustAlignment. With bAllPartyMembers the subject's party (other players in its party
    /// faction) shift by half as much.
    /// </summary>
    public static void AdjustAlignment(World w, Creature c, int alignment, int shift, bool allParty)
    {
        Shift(w, c, alignment, shift);
        if (!allParty || !c.IsPC) return;
        foreach (var other in Society.PartyService.Of(w).PartyOf(c))
            if (other != c) Shift(w, other, alignment, shift / 2);
    }

    static void Shift(World w, Creature c, int alignment, int shift)
    {
        int lc = c.LawfulChaotic, ge = c.GoodEvil;
        switch (alignment)
        {
            case NwRules.AlignAll: lc += shift; ge += shift; break;
            case NwRules.AlignLawful: lc += shift; break;
            case NwRules.AlignChaotic: lc -= shift; break;
            case NwRules.AlignGood: ge += shift; break;
            case NwRules.AlignEvil: ge -= shift; break;
            case NwRules.AlignNeutral:
                lc = TowardNeutral(lc, shift);
                ge = TowardNeutral(ge, shift);
                break;
            default: return;
        }
        lc = Math.Clamp(lc, 0, 100);
        ge = Math.Clamp(ge, 0, 100);
        if (lc == c.LawfulChaotic && ge == c.GoodEvil) return;
        int oldLc = c.LawfulChaotic, oldGe = c.GoodEvil;
        c.LawfulChaotic = lc;
        c.GoodEvil = ge;
        Combat.KensaiRules.Wielded(w, c);
        if (!c.HasPlayer || w.Output == null) return;
        if (ge != oldGe) w.Output.SendMessage(c, $"Your alignment has shifted towards {(ge > oldGe ? "Good" : "Evil")}.");
        if (lc != oldLc) w.Output.SendMessage(c, $"Your alignment has shifted towards {(lc > oldLc ? "Law" : "Chaos")}.");
        if (GoodEvil(ge) != GoodEvil(oldGe) || LawChaos(lc) != LawChaos(oldLc))
            w.Output.Notify("alignment-changed", c, new { lawChaos = lc, goodEvil = ge }, c);
    }

    static int TowardNeutral(int value, int shift)
    {
        shift = Math.Abs(shift);
        return value < 50 ? Math.Min(50, value + shift) : value > 50 ? Math.Max(50, value - shift) : 50;
    }
}
