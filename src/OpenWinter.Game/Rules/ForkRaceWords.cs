using System.Runtime.CompilerServices;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Illumian words (Races of Destiny p. 54), a fork addition; the module local OW_RULES_CLASSIC turns them all off. The module's
/// scripts switch them on with creature locals: OW_WORDS is the set of words the creature's two sigils spell (the bits below), and
/// an ability asks for one with OW_WORD_REQ (a bit), read after the ability's script has run. OW_WORD_LEVEL is the slot level the
/// player picked (1-9) for the words that give up a slot or leave one empty, OW_WORD_META the metamagic of Naenhoon.
/// A slot given up is a spontaneous slot or a slot with nothing prepared in it, never a prepared spell. The daily uses are the
/// ability's feat uses, given back when the word can't be used. Until the start of the next turn is one round (6 seconds).
/// While its sigils are put out (OW_SIGILS_OUT, set by the module's ability) the creature has none of the words' benefits.
/// </summary>
public static class ForkRaceWords
{
    public const int Aeshkrau = 1, Aeshoon = 2, Aeshuur = 4, Hoonkrau = 8, Hoonvaul = 16, Naenaesh = 32, Naenhoon = 64, Naenkrau = 128,
        Uurhoon = 256, Uurkrau = 512, Uurnaen = 1024, Vaulaesh = 2048, Vaulkrau = 4096, Vaulnaen = 8192, Vauluur = 16384;
    /// <summary>Requests that are not a word: mark the picked level to be left empty at the next rest, pick the next level, pick the next metamagic.</summary>
    public const int LeaveEmpty = 1 << 20, NextLevel = 1 << 21, NextMeta = 1 << 22;

    public const string WordsLocal = "OW_WORDS", RequestLocal = "OW_WORD_REQ", LevelLocal = "OW_WORD_LEVEL", MetaLocal = "OW_WORD_META",
        EmptyWanted = "OW_WORD_EMPTY", EmptyKept = "OW_WORD_KEPT", SpentLocal = "OW_WORD_SPENT_", ArmedMeta = "OW_WORD_ARMED", OutLocal = "OW_SIGILS_OUT";
    const double Round = 6.0;

    /// <summary>What lasts a round or so; it is not saved.</summary>
    sealed class State
    {
        public readonly Dictionary<int, (int Value, double Until)> On = new();
        public readonly Dictionary<uint, double> Dodge = new();   // Aeshuur: the creatures it hurt
        public int FreeLevel;                                     // Vaulnaen: the next prepared spell of this level keeps its slot
    }
    static readonly ConditionalWeakTable<Creature, State> States = new();

    public static bool Tabletop(World w) => w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) == 0;
    /// <summary>Whether the creature's sigils shine (and the rules are the tabletop's).</summary>
    static bool Lit(World w, Creature c) => Tabletop(w) && c.Locals.Ints.GetValueOrDefault(OutLocal) == 0;
    public static bool Has(World w, Creature c, int word) => (c.Locals.Ints.GetValueOrDefault(WordsLocal) & word) != 0 && Lit(w, c);

    /// <summary>The value of a word that is in force, 0 otherwise.</summary>
    public static int Active(World w, Creature c, int word) =>
        States.TryGetValue(c, out var s) && s.On.TryGetValue(word, out var v) && v.Until > w.Time && Lit(w, c) ? v.Value : 0;

    static void Start(World w, Creature c, int word, int value, double seconds) =>
        States.GetOrCreateValue(c).On[word] = (value, w.Time + seconds);

    internal static void Set(Creature c, string local, int value)
    {
        if (c.Locals.Ints.GetValueOrDefault(local) == value) return;
        if (value == 0) c.Locals.Ints.Remove(local); else c.Locals.Ints[local] = value;
        c.Locals.Touch(local);
    }

    static void Say(World w, Creature c, string text) { if (c.HasPlayer) w.Output?.SendMessage(c, text); }

    // ---------------------------------------------------------------- slots

    /// <summary>Slots of a level the creature could give up in one class: spontaneous uses left, or prepared slots with nothing in them.</summary>
    public static int FreeSlots(World w, Creature c, int ci, int level)
    {
        if (ci < 0 || ci >= c.Classes.Count || level is < 1 or > 9) return 0;
        var cc = c.Classes[ci];
        if (NewBook(w, c, cc.Class) is { } book) return Math.Max(0, int.TryParse(PrcPsionics.ReadText(w, c, $"{book}_{level}"), out int left) ? left : 0);
        if (!CreatureRules.IsSpellCaster(w, cc.Class)) return 0;
        if (!CreatureRules.MemorizesSpells(w, cc.Class) || w.FiveESpellPrep) return CreatureRules.SlotsLeft(w, c, ci, level);
        int filled = cc.Memorized[level].Count(m => m.Spell >= 0);
        return Math.Max(0, CreatureRules.SpellSlots(w, c, cc.Class, level) - filled - c.Locals.Ints.GetValueOrDefault($"{SpentLocal}{ci}_{level}"));
    }

    /// <summary>
    /// Request 461 item 4: the name of the array PRC's newspellbook keeps the class's casts left in (PRC inc_newspellbook, "NewSpellbookMem_" + the
    /// class; one entry per spell level for a spontaneous book, written as a persistant_array_ string list), or null when the creature has no
    /// such array for the class or the class prepares its spells (a prepared PRC book keeps counts per spell, not per level, and is not supported).
    /// </summary>
    public static string? NewBook(World w, Creature c, int cls)
    {
        string name = "NewSpellbookMem_" + cls.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return PrcPsionics.Read(w, c, name) > 0 && !CreatureRules.MemorizesSpells(w, cls) ? name : null;
    }

    /// <summary>Gives up one slot of the level.</summary>
    public static bool SpendSlot(World w, Creature c, int level)
    {
        CreatureRules.EnsureInit(w, c);
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            if (FreeSlots(w, c, ci, level) <= 0) continue;
            if (ForkCheat.NoCost(c)) return true;
            if (NewBook(w, c, c.Classes[ci].Class) is { } book)
            {
                PrcPsionics.WriteText(w, c, $"{book}_{level}", (FreeSlots(w, c, ci, level) - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                return true;
            }
            if (!CreatureRules.MemorizesSpells(w, c.Classes[ci].Class) || w.FiveESpellPrep)
                c.SpellSlotsLeft[(ci, level)] = Math.Max(0, CreatureRules.SlotsLeft(w, c, ci, level) - 1);
            else Set(c, $"{SpentLocal}{ci}_{level}", c.Locals.Ints.GetValueOrDefault($"{SpentLocal}{ci}_{level}") + 1);
            w.MarkChanged(c);
            return true;
        }
        return false;
    }

    /// <summary>A rest: what was given up comes back, and the empty slots the player asked to leave are left for the day.</summary>
    public static void OnRest(World w, Creature c)
    {
        foreach (var key in c.Locals.Ints.Keys.Where(k => k.StartsWith(SpentLocal, StringComparison.Ordinal)).ToList()) Set(c, key, 0);
        Set(c, EmptyKept, 0);
        Set(c, ArmedMeta, 0);
        if (States.TryGetValue(c, out var s)) s.FreeLevel = 0;
        ForkRaceFeats.OnRest(c);
        int wanted = c.Locals.Ints.GetValueOrDefault(EmptyWanted), kept = 0, most = Has(w, c, Uurnaen) ? 1 : 2;
        if (wanted == 0 || !Tabletop(w)) return;
        for (int level = 9; level >= 1 && most > 0; level--)
        {
            if ((wanted & (1 << level)) == 0) continue;
            for (int ci = 0; ci < c.Classes.Count; ci++)
            {
                if (!CreatureRules.MemorizesSpells(w, c.Classes[ci].Class) || w.FiveESpellPrep || FreeSlots(w, c, ci, level) <= 0) continue;
                Set(c, $"{SpentLocal}{ci}_{level}", 1);      // it can't be given up for something else as well
                kept |= 1 << level;
                most--;
                break;
            }
        }
        Set(c, EmptyKept, kept);
    }

    static bool Keeps(World w, Creature c, int word, int level) =>
        level is >= 1 and <= 9 && (c.Locals.Ints.GetValueOrDefault(EmptyKept) & (1 << level)) != 0 && Has(w, c, word);

    // ---------------------------------------------------------------- the abilities

    /// <summary>Does what an ability's script asked for. True when there was a request.</summary>
    public static bool Take(World w, Creature c, int feat)
    {
        if (!c.Locals.Ints.TryGetValue(RequestLocal, out int req)) return false;
        Set(c, RequestLocal, 0);
        var why = Tabletop(w) ? Do(w, c, req) : "Illumian words do nothing under the classic rules.";
        if (why == null) return true;
        Say(w, c, why);
        if (feat >= 0) CreatureRules.AdjustFeatUses(w, c, feat, 1);
        return true;
    }

    static int Level(Creature c) => Math.Clamp(c.Locals.Ints.GetValueOrDefault(LevelLocal), 1, 9);

    /// <summary>Does it; why it can't be done, or null.</summary>
    static string? Do(World w, Creature c, int req)
    {
        switch (req)
        {
            case NextLevel:
                Set(c, LevelLocal, Level(c) % 9 + 1);
                Say(w, c, $"Spell slot level for Illumian words: {Level(c)}.");
                return null;
            case LeaveEmpty:
            {
                int bit = 1 << Level(c), wanted = c.Locals.Ints.GetValueOrDefault(EmptyWanted) ^ bit;
                Set(c, EmptyWanted, wanted);
                Say(w, c, (wanted & bit) != 0 ? $"A level {Level(c)} spell slot will be left empty at your next rest (you need a slot with nothing prepared in it)." : $"A level {Level(c)} spell slot will no longer be left empty.");
                return null;
            }
            case NextMeta: return PickMeta(w, c);
        }
        if (!Lit(w, c)) return "Your sigils are put out.";
        if (!Has(w, c, req)) return "Your power sigils do not form this Illumian word.";
        bool free = req == Vaulnaen;
        int cost = req == Vaulkrau ? TurnEconomy.Immediate : TurnEconomy.Swift;
        if (!free && TurnEconomy.Check(w, c, cost, TurnEconomy.PnpMode) != null) return "You have already used your swift or immediate action this round.";
        int level = Level(c);
        switch (req)
        {
            case Hoonvaul or Uurhoon or Vaulaesh or Vaulkrau or Vaulnaen or Vauluur:
                if (!SpendSlot(w, c, level)) return $"You have no level {level} spell slot to sacrifice (slots with a prepared spell do not count).";
                if (free) States.GetOrCreateValue(c).FreeLevel = level;
                else Start(w, c, req, level, req == Uurhoon ? 60.0 * level : Round);
                break;
            case Aeshoon:
            {
                int wis = CreatureRules.AbilityModifier(w, c, NwRules.AbilityWis);
                if (wis <= 0) return "You have no Wisdom bonus.";
                if (!SpendTurning(w, c, 1)) return "You have no uses of turn (or rebuke) undead left.";
                Start(w, c, req, wis, Round);
                break;
            }
            case Hoonkrau:
                if (!SpendTurning(w, c, 1)) return "You have no uses of turn (or rebuke) undead left.";
                // To the end of the next turn. Turning helps healing, rebuking helps harming.
                Start(w, c, req, CreatureRules.GoodEvil(c.GoodEvil) == NwRules.AlignEvil ? 2 : 1, Round * 2);
                break;
            case Naenhoon:
            {
                int meta = c.Locals.Ints.GetValueOrDefault(MetaLocal);
                if (meta == 0 || !ForkMetaMagic.HasFeats(w, c, meta)) return "Choose a metamagic you know first.";
                if (!SpendTurning(w, c, Math.Max(1, ForkMetaMagic.TotalCost(w, null, meta)))) return "You do not have enough uses of turn (or rebuke) undead left.";
                Set(c, ArmedMeta, meta);
                break;
            }
            default: return "This Illumian word works by itself.";
        }
        if (!free) TurnEconomy.Note(w, c, cost);
        Say(w, c, "The Illumian word takes effect.");
        return null;
    }

    static bool SpendTurning(World w, Creature c, int times)
    {
        if (!CreatureRules.HasFeat(w, c, NwRules.FeatTurnUndead, ignoreUses: true) || CreatureRules.RemainingFeatUses(w, c, NwRules.FeatTurnUndead) < times) return false;
        CreatureRules.AdjustFeatUses(w, c, NwRules.FeatTurnUndead, -times);
        return true;
    }

    static string? PickMeta(World w, Creature c)
    {
        var known = new[] { 1, 2, 4, 8, 16, 32 }.Concat(ForkMetaMagic.Listed(w).Select(m => m.Meta)).Distinct().Where(m => ForkMetaMagic.HasFeats(w, c, m)).ToList();
        if (known.Count == 0) return "You have no metamagic feats.";
        int next = known[(known.IndexOf(c.Locals.Ints.GetValueOrDefault(MetaLocal)) + 1) % known.Count];
        Set(c, MetaLocal, next);
        int feat = ForkMetaMagic.FeatsOf(w, next).First();
        string by = ForkMetaMagic.HeightenBy(next) is > 0 and var n ? $" +{n}" : "";
        Say(w, c, $"Metamagic for Naenhoon: {Progression.ProgressionRules.FeatName(w, feat)}{by} (costs {Math.Max(1, ForkMetaMagic.TotalCost(w, null, next))} turning uses).");
        return null;
    }

    // ---------------------------------------------------------------- spells

    /// <summary>Naenhoon's metamagic for the spell being cast, used up with it; 0 when the spell can't take it or has it already.</summary>
    public static int TakeMeta(World w, Creature c, int spell, int slotMeta)
    {
        int meta = c.Locals.Ints.GetValueOrDefault(ArmedMeta);
        if (meta == 0 || !Lit(w, c)) return 0;
        int flags = ForkMetaMagic.Base(meta);
        if ((ForkMetaMagic.Base(slotMeta) & flags) != 0 || (SpellTable.MetaMagicMask(w, spell) & flags) != flags) return 0;
        Set(c, ArmedMeta, 0);
        return meta;
    }

    /// <summary>Naenaesh: a spell of a level with a slot left empty is cast as if prepared with Still Spell.</summary>
    public static int FreeStill(World w, Creature c, SpellSlot slot) =>
        slot.Kind == SlotKind.Memorized && Keeps(w, c, Naenaesh, slot.SlotLevel) ? NwRules.MetaStill : 0;

    /// <summary>What a spell's save DC gains: Naenkrau (a slot of its level left empty) and the levels Heighten Spell added.</summary>
    public static int SaveDC(World w, Creature c, SpellCastInfo info, int spellLevel, int meta) =>
        (info.CastItem == GameObject.InvalidId && Keeps(w, c, Naenkrau, spellLevel) ? 1 : 0) + (Tabletop(w) ? Math.Min(ForkMetaMagic.HeightenBy(meta), 9 - Math.Clamp(spellLevel, 0, 9)) : 0);

    /// <summary>Vaulnaen: whether this prepared spell is cast from the slot given up, and so stays prepared.</summary>
    public static bool CastFromGivenUp(World w, Creature c, SpellSlot slot)
    {
        if (slot.Kind != SlotKind.Memorized || !States.TryGetValue(c, out var s) || s.FreeLevel == 0 || s.FreeLevel != slot.SlotLevel || !Lit(w, c)) return false;
        s.FreeLevel = 0;
        return true;
    }

    /// <summary>Aeshkrau, Uurkrau: the better of the casting ability and Strength (Dexterity) for bonus spells.</summary>
    public static int BonusSpellModifier(World w, Creature c, int modifier)
    {
        if (!c.Locals.Ints.ContainsKey(WordsLocal)) return modifier;
        if (Has(w, c, Aeshkrau)) modifier = Math.Max(modifier, CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr));
        if (Has(w, c, Uurkrau)) modifier = Math.Max(modifier, CreatureRules.AbilityModifier(w, c, NwRules.AbilityDex));
        return modifier;
    }

    /// <summary>Uurhoon: the Dexterity modifier on caster level checks against spell resistance.</summary>
    public static int Penetration(World w, Creature c) =>
        Active(w, c, Uurhoon) > 0 ? Math.Max(0, CreatureRules.AbilityModifier(w, c, NwRules.AbilityDex)) : 0;

    /// <summary>Hoonkrau: 1d8 more from a cure spell (by turning) or an inflict spell (by rebuking).</summary>
    public static int CureOrInflict(World w, GameObject? caster, int spell, bool heal)
    {
        if (caster is not Creature c || spell < 0 || Active(w, c, Hoonkrau) != (heal ? 1 : 2)) return 0;
        var label = w.Resources.TwoDA("spells").Get(spell, "Label").Replace("_", "");
        string word = heal ? "Cure" : "Inflict";
        return label.StartsWith(word, StringComparison.OrdinalIgnoreCase) || label.StartsWith("Mass" + word, StringComparison.OrdinalIgnoreCase)
            ? Random.Shared.Next(1, 9) : 0;
    }

    /// <summary>Locals PRC's scripts read while a spell's impact script runs: save DC and spell penetration adjustments, and the turning bonus (Hoonvaul).</summary>
    public static IEnumerable<(string Local, int Amount)> ImpactLocals(World w, Creature c, SpellCastInfo info, int meta)
    {
        if (!Tabletop(w)) yield break;
        int level = info.DomainLevel > 0 ? info.DomainLevel : info.ClassType != NwRules.ClassInvalid ? CreatureRules.SpellLevelFor(w, c, info.ClassType, info.SpellId) : -1;
        if (info.FeatId < 0 && SaveDC(w, c, info, level, meta) is > 0 and var dc) yield return ("PRC_DC_ADJUSTMENT", dc);
        if (info.FeatId < 0 && Penetration(w, c) is > 0 and var sp) yield return ("MagicPowerAura", sp);
        if (Active(w, c, Hoonvaul) is > 0 and var turn) yield return ("OW_TURN_BONUS", turn);
    }

    // ---------------------------------------------------------------- fighting and saves

    /// <summary>Aeshuur: the blow was a sneak attack or a critical hit that hurt.</summary>
    public static void OnHurt(World w, Creature c, GameObject target, bool sneakOrCritical)
    {
        if (sneakOrCritical && Has(w, c, Aeshuur)) States.GetOrCreateValue(c).Dodge[target.Id] = w.Time + Round;
    }

    /// <summary>Aeshuur's dodge bonus against an attacker it hurt.</summary>
    public static int DodgeAgainst(World w, Creature c, Creature attacker) =>
        States.TryGetValue(c, out var s) && s.Dodge.TryGetValue(attacker.Id, out double until) && until > w.Time && Has(w, c, Aeshuur) ? 2 : 0;

    /// <summary>Vaulaesh's insight bonus to armour class.</summary>
    public static int ArmorClass(World w, Creature c) => Active(w, c, Vaulaesh);

    static bool UnarmedOrSneak(CreatureCombatRules rules, AttackContext a) => a.Unarmed || rules.Stats(a.Weapon).Unarmed || rules.SneakAttackApplies(a, out _, out _);

    public static int AttackBonus(World w, CreatureCombatRules rules, AttackContext a)
    {
        int b = Active(w, a.Attacker, Hoonvaul) is > 0 and var smite && rules.SmiteApplies(a) ? smite : 0;
        for (int level = 2; level >= 1; level--)
            if (Keeps(w, a.Attacker, Uurnaen, level) && UnarmedOrSneak(rules, a)) return b + level;
        return b;
    }

    /// <summary>Damage added to each roll: Hoonvaul on a smite, Vaulaesh and Aeshoon with a weapon the creature has Weapon Focus for.</summary>
    public static int DamageBonus(World w, CreatureCombatRules rules, AttackContext a, WeaponStats s)
    {
        int b = Active(w, a.Attacker, Hoonvaul) is > 0 and var smite && rules.SmiteApplies(a) ? smite : 0;
        int focused = Active(w, a.Attacker, Vaulaesh) + Active(w, a.Attacker, Aeshoon);
        return focused > 0 && rules.HasWeaponFeat(a.Attacker, s, WeaponFeat.Focus) ? b + focused : b;
    }

    /// <summary>Vauluur: dice of extra damage (d6) on an unarmed strike or a sneak attack.</summary>
    public static int ExtraDice(World w, CreatureCombatRules rules, AttackContext a) =>
        Active(w, a.Attacker, Vauluur) is > 0 and var n && UnarmedOrSneak(rules, a) ? n : 0;

    /// <summary>Uurhoon on Reflex saves, and Vaulkrau on the next save (used up).</summary>
    public static int SaveBonus(World w, Creature c, int save)
    {
        int b = save == NwRules.SaveReflex && Active(w, c, Uurhoon) > 0 ? Math.Max(0, CreatureRules.AbilityModifier(w, c, NwRules.AbilityWis)) : 0;
        if (Active(w, c, Vaulkrau) is not (> 0 and var v)) return b;
        States.GetOrCreateValue(c).On.Remove(Vaulkrau);
        return b + v;
    }
}

/// <summary>
/// The other race abilities that come with feats (a fork addition, off under OW_RULES_CLASSIC): devil-touched feats (Fiendish
/// Codex II p. 81-83; fork_devil.2da: Feat; Uses, 1 when its daily uses are the number of devil-touched feats and 2 for once a day;
/// HP per devil-touched feat; Natural, 1 for Devil's Flesh; Darkvision feet) and the daily limits of spellscale meditations
/// (Races of the Dragon p. 25).
/// </summary>
public static class ForkRaceFeats
{
    // ---- devil-touched feats

    static int Rows(World w) => w.Resources.TwoDA("fork_devil").RowCount is > 0 and var n && ForkRaceWords.Tabletop(w) ? n : 0;

    static bool Owns(World w, Creature c, int row) =>
        w.Resources.TwoDA("fork_devil").GetInt(row, "Feat", -1) is >= 0 and var f && CreatureRules.HasFeat(w, c, f, ignoreUses: true);

    /// <summary>How many devil-touched feats the creature has.</summary>
    public static int DevilFeats(World w, Creature c)
    {
        int n = 0;
        for (int r = Rows(w) - 1; r >= 0; r--) if (Owns(w, c, r)) n++;
        return n;
    }

    /// <summary>A devil-touched feat's uses per day, or -1 when the feat is not one of them (or has no uses).</summary>
    public static int DevilUses(World w, Creature c, int feat)
    {
        var t = w.Resources.TwoDA("fork_devil");
        for (int r = Rows(w) - 1; r >= 0; r--)
            if (t.GetInt(r, "Feat", -1) == feat)
                return t.GetInt(r, "Uses", 0) switch { 1 => Math.Max(1, DevilFeats(w, c)), 2 => 1, _ => -1 };
        return -1;
    }

    static int Sum(World w, Creature c, string column)
    {
        var t = w.Resources.TwoDA("fork_devil");
        int total = 0;
        for (int r = Rows(w) - 1; r >= 0; r--) if (t.GetInt(r, column, 0) is not 0 and var v && Owns(w, c, r)) total += v;
        return total;
    }

    /// <summary>Devil's Stamina.</summary>
    public static int HitPoints(World w, Creature c) => Sum(w, c, "HP") is > 0 and var each ? each * DevilFeats(w, c) : 0;
    /// <summary>Devil's Flesh: half the number of devil-touched feats.</summary>
    public static int NaturalArmor(World w, Creature c) => Sum(w, c, "Natural") > 0 ? DevilFeats(w, c) / 2 : 0;
    /// <summary>Devil's Sight: feet of darkvision, on top of what the creature has.</summary>
    public static int Darkvision(World w, Creature c) => Sum(w, c, "Darkvision");

    const int SkillPersuade = 12, SkillIntimidate = 24;
    /// <summary>Devil's Flesh: the bonus on Intimidate.</summary>
    public static int SkillBonus(World w, Creature c, int skill) => skill == SkillIntimidate ? NaturalArmor(w, c) : 0;
    /// <summary>Devil's Flesh: the penalty on Persuade checks against a good creature.</summary>
    public static int SkillVersus(World w, Creature c, GameObject? versus, int skill) =>
        skill == SkillPersuade && versus is Creature t && CreatureRules.GoodEvil(t.GoodEvil) == NwRules.AlignGood ? -NaturalArmor(w, c) : 0;

    /// <summary>Devil's Sight: blindsight for a while, an effect with this tag.</summary>
    public const string BlindsightTag = "OW_BLINDSIGHT_30";
    public static int Blindsight(World w, Creature c) => c.Effects.Any(e => e.Tag == BlindsightTag) && ForkRaceWords.Tabletop(w) ? 30 : 0;

    /// <summary>Devil's Tongue: the target is flat-footed while it has an effect with this tag.</summary>
    public const string FlatFootedTag = "OW_FLATFOOTED";
    public static bool FlatFooted(World w, Creature c) => c.Effects.Any(e => e.Tag == FlatFootedTag) && ForkRaceWords.Tabletop(w);

    /// <summary>Devil's Favor, declared before the roll: 1 the next attack, 2 the next save, 4 the next check; +2 once.</summary>
    public const string FavorLocal = "OW_DEVIL_FAVOR";
    public const int FavorAttack = 1, FavorSave = 2, FavorCheck = 4;

    public static int TakeFavor(World w, Creature c, int kind)
    {
        int now = c.Locals.Ints.GetValueOrDefault(FavorLocal);
        if ((now & kind) == 0 || !ForkRaceWords.Tabletop(w)) return 0;
        ForkRaceWords.Set(c, FavorLocal, now & ~kind);
        if (c.HasPlayer) w.Output?.SendMessage(c, "Devil's Favor: +2 on this roll.");
        return 2;
    }

    // ---- spellscale meditations

    /// <summary>Set by the meditation's script: the metamagic it lends (a METAMAGIC bit) with its uses a day, and how many counterspells a day. The engine keeps what is left.</summary>
    public const string MeditationMeta = "OW_MED_META", MeditationUses = "OW_MED_USES", MeditationLeft = "OW_MED_LEFT",
        CounterUses = "OW_MED_COUNTERS", CounterLeft = "OW_MED_COUNTERS_LEFT", MeditatedLocal = "OW_MED_DONE";

    /// <summary>A rest: a new meditation may be chosen. The uses belong to the meditation (its script sets them), so a rest inside its 24 hours gives none back.</summary>
    public static void OnRest(Creature c) => ForkRaceWords.Set(c, MeditatedLocal, 0);

    static bool Lends(World w, Creature c, int meta)
    {
        int lent = c.Locals.Ints.GetValueOrDefault(MeditationMeta);
        if (lent == 0 || c.Locals.Ints.GetValueOrDefault(MeditationUses) == 0 || (ForkMetaMagic.Base(meta) & lent) == 0 || !ForkRaceWords.Tabletop(w)) return false;
        // Any of the spell's metamagics that is lent and that the creature has no feat of its own for: its own feat has no limit.
        return ForkMetaMagic.Components(meta).Any(m => (ForkMetaMagic.Base(m) & lent) != 0 && !ForkMetaMagic.FeatsOf(w, m).All(c.Feats.Contains));
    }

    /// <summary>A lent metamagic whose uses for the day are gone.</summary>
    public static bool MeditationSpent(World w, Creature c, int meta) => meta != 0 && Lends(w, c, meta) && c.Locals.Ints.GetValueOrDefault(MeditationLeft) <= 0;

    public static void SpendMeditation(World w, Creature c, int meta)
    {
        if (meta != 0 && Lends(w, c, meta)) ForkRaceWords.Set(c, MeditationLeft, Math.Max(0, c.Locals.Ints.GetValueOrDefault(MeditationLeft) - 1));
    }

    /// <summary>
    /// Improved Counterspell from Aasterinian's meditation: the lowest spell of the same school, at least one level higher than the
    /// one being countered, that the creature has a slot for. Null when it can't (or has no uses left).
    /// </summary>
    public static SpellSlot? Counter(World w, Creature c, int spell, int level)
    {
        if (c.Locals.Ints.GetValueOrDefault(CounterLeft) <= 0 || !ForkRaceWords.Tabletop(w)) return null;
        int school = SpellTable.School(w, spell);
        if (school == SpellTable.SchoolGeneral) return null;
        SpellSlot? best = null;
        foreach (var cc in c.Classes)
            for (int l = level + 1; l <= 9; l++)
                foreach (int s in cc.Memorized[l].Where(m => m.Spell >= 0 && m.Ready).Select(m => m.Spell).Concat(cc.KnownSpells[l]).Distinct().ToList())
                {
                    if (SpellTable.School(w, s) != school || CreatureRules.SpellLevelFor(w, c, cc.Class, s) <= level) continue;
                    if (SpellSlots.Find(w, c, s, SpellSlots.MetaAny, cc.Class, 0, false, anyMetaInClass: true) is { } slot
                        && (best == null || slot.SlotLevel < best.SlotLevel)) best = slot;
                }
        if (best != null) ForkRaceWords.Set(c, CounterLeft, c.Locals.Ints[CounterLeft] - 1);
        return best;
    }
}
