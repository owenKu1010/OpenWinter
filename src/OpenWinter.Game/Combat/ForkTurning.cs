using System.Numerics;
using System.Text.Json.Nodes;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Turning and rebuking undead under the tabletop rules (PH p.159; a fork addition, the module local OW_RULES_CLASSIC
/// keeps the PRC script nw_s2_turndead). The engine does it in place of the script for the Turn Undead feat:
///
/// Turning level: cleric + Sacred Exorcist levels, paladin −3, blackguard −2, +1 Improved Turning, +4 with the
/// phylactery of undead turning (neck item tagged prc_turnphyl), plus the local WOLTurning. Check: d20 + Charisma
/// (+2 Heartwarder, +4 Master of Energy) +2 with 5 ranks of Knowledge (religion) +2 Glory, −2 shaken, ±4 hallow
/// (local HallowTurn), +3 consecrate / −3 desecrate, +3 near Consecrated Presence, and the local OW_TURN_BONUS (also on
/// the damage). The book's table gives the most HD it reaches; turning damage 2d6 + level + Charisma (+1d6 Glory) is how
/// many HD in all. Undead within 60 feet that the turner has line of effect to, nearest first, not friends, not already
/// turned; HD + turn resistance (−4 Turn Submission); immune with Turning Immunity / Immunity to Rebuking.
///
/// Good turners (and paladins) turn: HD ≤ half the level are destroyed, the rest flee 10 rounds (EffectTurned, tag
/// OW_TURNED); the turner stepping closer within 10 feet ends it. Evil ones (and blackguards) rebuke: the undead cower 10
/// rounds (dazed, −2 AC, no Dexterity; tag OW_COWER), and those of HD ≤ half the level are commanded while the commanded
/// HD stay within the level; a rebuker's check at least the one that turned an undead dispels that turning instead.
/// A neutral cleric chooses once (local OW_REBUKES: 1 rebukes, 2 turns), players and manual henchmen in a window.
///
/// Turners with PRC abilities this doesn't cover keep the script (see <see cref="Legacy"/>).
/// </summary>
public sealed class ForkTurning : IWorldSystem
{
    public const string TurnedTag = "OW_TURNED", CowerTag = "OW_COWER", CommandTag = "OW_COMMANDED", RebukesLocal = "OW_REBUKES",
        BonusLocal = "OW_TURN_BONUS", HallowLocal = "HallowTurn", LegacyLocal = "WOLTurning", SunLocal = "UsingSunDomain",
        WindowId = "ow_turning", Phylactery = "prc_turnphyl";
    public const int RaceUndead = 24, ClassCleric = 2, ClassPaladin = 6, ClassBlackguard = 31, ClassSacredExorcist = 409,
        FeatImprovedTurning = 3055, FeatHeartPassion = 3235, FeatMasterOfEnergy = 2816, FeatGloryPower = 25141, FeatGloryBonus = 25133,
        FeatConsecratedPresence = 27050, FeatTurningImmunity = 3593, FeatImmuneRebuke = 23518, FeatTurnSubmission = 23517,
        FeatArchlich = 22700, SpellConsecrate = 2167, KnowledgeSynergy = 5, Rounds = 10;
    public const float Cornered = 0.3f, Range = 18.29f, Approach = 3.05f, PresenceRange = 6.1f, Round = 6f;
    static readonly int[] Desecrate = [2342, 3987, 3988];

    /// <summary>PRC classes that turn in their own ways: dread necromancer, true necromancer, soldier of light, master of
    /// shrouds, morninglord, eldritch disciple, sacred purifier, ur-priest, shaman, hospitaler.</summary>
    static readonly int[] LegacyClasses = [187, 151, 118, 175, 205, 184, 50, 42, 207, 174];
    /// <summary>Undead Mastery, Maximize / Empower / Exalted / Azure / Epic Planar Turning, archlich, Light of Aurifar, Faith in the Frost.</summary>
    static readonly int[] LegacyFeats = [3446, 3315, 24172, 3126, 3168, 8874, 854, 22700, 5264, 4249];
    /// <summary>Seek Eternal Rest and Tenebrous on the turner, Holy Fire on an undead.</summary>
    const int SpellSeekEternalRest = 3936, VestigeTenebrous = 19037, SpellHolyFire = 3961;

    readonly World _world;
    float _wait;
    /// <summary>Undead turned here: who turned them, the check, and how far the turner was.</summary>
    readonly Dictionary<uint, (uint Turner, int Check, float Distance, Vector3 From)> _turned = new();

    /// <summary>Turned undead that must flee or die (fork_turnkind Flee): where each was at the last look, and whether it has been seen moving.</summary>
    readonly Dictionary<uint, (Vector3 At, bool Moved)> _doomed = new();

    public ForkTurning(World world)
    {
        _world = world;
        world.ObjectRemoved += o => { _turned.Remove(o.Id); _doomed.Remove(o.Id); };
    }

    /// <summary>Whether the engine turns for this cast (tabletop rules, the Turn Undead feat, nothing the script still has to do).</summary>
    public static bool Handles(World w, GameObject caster, SpellCastInfo info) =>
        caster is Creature c && info.FeatId == NwRules.FeatTurnUndead && info.CastItem == GameObject.InvalidId && ForkClassRules.Pnp(w) && !Legacy(w, c);

    /// <summary>A turner the script still serves: PRC classes or feats this doesn't cover, or their locals and spells.</summary>
    public static bool Legacy(World w, Creature c)
    {
        if (LegacyClasses.Any(cls => CreatureRules.EffectiveClassLevel(c, cls) > 0)) return true;
        if (LegacyFeats.Any(f => CreatureRules.HasFeat(w, c, f, ignoreUses: true))) return true;
        if (c.Locals.Ints.GetValueOrDefault("UsingZoneOfAnimation") != 0 || c.Locals.Ints.GetValueOrDefault("vMaximizeNextTurn") != 0
            || c.Locals.Ints.GetValueOrDefault("VoPFeat3168") != 0) return true;
        if (c.Effects.Any(e => e.SpellId is SpellSeekEternalRest or VestigeTenebrous)) return true;
        return c.Area != null && c.Area.Objects.OfType<Creature>().Any(o => o.Effects.Any(e => e.SpellId == SpellHolyFire) && Distance(c, o) <= Range);
    }

    static float Distance(GameObject a, GameObject b) => Vector3.Distance(a.Position, b.Position);

    int D(int sides) => _world.System<CombatSystem>().Dice.Roll(sides);

    public const string LevelTable = "fork_turnlevel";

    /// <summary>
    /// What fork_turnlevel.2da adds to the turning level (request 352): one row per class, Class (the class), Offset
    /// (levels that don't count, default 0; the paladin's 3) and Divisor (levels per point, default 1; 2 = half). A
    /// class's level L counts (L − Offset) / Divisor, never below 0. Rows for cleric, paladin, blackguard and sacred
    /// exorcist are not needed (the engine counts those itself). Optional AllHd 1: a creature with a level of the class counts all its hit dice as L. Both rule sets; scripts read it with OW_GetTurnLevel.
    /// </summary>
    public static int TableLevel(World w, Creature c)
    {
        var t = w.Resources.TwoDA(LevelTable);
        int sum = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            int cls = t.GetInt(i, "Class", -1);
            if (cls < 0) continue;
            int has = CreatureRules.EffectiveClassLevel(c, cls);
            if (has > 0 && t.GetInt(i, "AllHd", 0) != 0) has = c.TotalLevel;   // request 456, 16: a creature of the class turns by all its hit dice
            int level = has - Math.Max(0, t.GetInt(i, "Offset", 0));
            if (level > 0) sum += level / Math.Max(1, t.GetInt(i, "Divisor", 1));
        }
        return sum;
    }

    /// <summary>The turning level (class levels that turn, and what adds to them).</summary>
    public static int Level(World w, Creature c)
    {
        int level = CreatureRules.EffectiveClassLevel(c, ClassCleric) + CreatureRules.EffectiveClassLevel(c, ClassSacredExorcist)
            + Math.Max(0, CreatureRules.EffectiveClassLevel(c, ClassPaladin) - 3) + Math.Max(0, CreatureRules.EffectiveClassLevel(c, ClassBlackguard) - 2)
            + TableLevel(w, c);
        if (CreatureRules.HasFeat(w, c, FeatImprovedTurning, ignoreUses: true)) level++;
        if (c.Equipment.Values.Any(i => string.Equals(i.Tag, Phylactery, StringComparison.OrdinalIgnoreCase))) level += 4;
        return level + c.Locals.Ints.GetValueOrDefault(LegacyLocal);
    }

    /// <summary>Charisma for turning: the modifier, Heartwarder +2, Master of Energy +4, consecrate +3, desecrate −3.</summary>
    public static int Charisma(World w, Creature c)
    {
        int cha = CreatureRules.AbilityModifier(w, c, 5);
        if (CreatureRules.HasFeat(w, c, FeatHeartPassion, ignoreUses: true)) cha += 2;
        if (CreatureRules.HasFeat(w, c, FeatMasterOfEnergy, ignoreUses: true)) cha += 4;
        if (c.Effects.Any(e => e.SpellId == SpellConsecrate)) cha += 3;
        if (c.Effects.Any(e => Desecrate.Contains(e.SpellId))) cha -= 3;
        return cha;
    }

    static bool Glory(World w, Creature c) => CreatureRules.HasFeat(w, c, FeatGloryPower, ignoreUses: true) || CreatureRules.HasFeat(w, c, FeatGloryBonus, ignoreUses: true);

    /// <summary>Zone integer (request 432, <c>ZoneSetInt</c>): the modifier to turning undead inside the zone (Hallow +4, Desecrate −4); a rebuking or commanding check gets the opposite. Tabletop rules only.</summary>
    public const string ZoneTurnLocal = "OW_ZONE_TURN";

    /// <summary>The turning modifier of the zones the turner stands in (the highest positive plus the lowest negative).</summary>
    public static int ZoneModifier(World w, Creature c)
    {
        int high = 0, low = 0;
        if (c.Area != null && ForkRaceGaps.Tabletop(w)) WorldObjects.AreaZones.Mark(c.Area, c.Position, ZoneTurnLocal, ref high, ref low);
        return high + low;
    }

    /// <summary>What the check adds to d20 + Charisma, apart from hallow (which depends on turning or rebuking).</summary>
    public static int CheckBonus(World w, Creature c)
    {
        int bonus = c.Locals.Ints.GetValueOrDefault(BonusLocal) + ForkClassRules.AbilityCheckPenalty(c);
        int religion = w.System<SkillSystem>().Added("KnowReligion");
        if (religion >= 0 && SkillSystem.Ranks(c, religion) >= KnowledgeSynergy) bonus += 2;
        if (Glory(w, c)) bonus += 2;
        if (c.Area != null && c.Area.Objects.OfType<Creature>().Any(o => !o.IsDead && Distance(c, o) <= PresenceRange
            && CreatureRules.HasFeat(w, o, FeatConsecratedPresence, ignoreUses: true))) bonus += 3;
        return bonus;
    }

    /// <summary>The most HD a check reaches (PH table 4-15).</summary>
    public static int MaxHitDice(int level, int check) => level + check switch
    {
        <= 0 => -4, <= 3 => -3, <= 6 => -2, <= 9 => -1, <= 12 => 0, <= 15 => 1, <= 18 => 2, <= 21 => 3, _ => 4,
    };

    /// <summary>HD for turning: hit dice and turn resistance, −4 with Turn Submission.</summary>
    public static int HitDice(World w, Creature t)
    {
        int hd = t.TotalLevel;
        foreach (var e in CreatureRules.Effects(t))
        {
            if (e.Type == 78) hd += e.Ints[0];
            else if (e.Type == 77) hd -= e.Ints[0];
        }
        foreach (var (_, _, p) in CreatureRules.EquippedProperties(t))
            if (p.Type == 73) hd += CreatureRules.PropertyValue(w, p);
        if (CreatureRules.HasFeat(w, t, FeatTurnSubmission, ignoreUses: true)) hd -= 4;
        return hd + ResistanceBonus(w, t);
    }

    /// <summary>Whether the turner rebukes: evil, a blackguard without other turning, or a neutral who chose it. Null: a neutral player still has to choose.</summary>
    public static bool? Rebukes(World w, Creature c)
    {
        if (ForkTemplates.ForcesRebuke(w, c)) return true;   // request 719, 8
        if (c.GoodEvil <= 30) return true;
        if (c.GoodEvil >= 70) return false;
        if (CreatureRules.EffectiveClassLevel(c, ClassCleric) == 0)
            return CreatureRules.EffectiveClassLevel(c, ClassBlackguard) > 0 && CreatureRules.EffectiveClassLevel(c, ClassPaladin) == 0;
        return c.Locals.Ints.GetValueOrDefault(RebukesLocal) switch
        {
            1 => true,
            2 => false,
            _ => c.IsPC || HenchmanChoice.IsManual(c) ? null : false,
        };
    }

    public static bool Cowering(Creature t) => t.Effects.Any(e => e.Tag == CowerTag);

    /// <summary>
    /// fork_turnkind.2da (Feat, Race, Only; request 393, E16), tabletop rules: a turner with Feat also turns or rebukes creatures
    /// of that race (a racialtypes.2da row: vermin, dragons ...); Only 1 = in place of undead, which it then no longer affects.
    /// </summary>
    public const string KindTable = "fork_turnkind";

    /// <summary>Whether the turner's turning reaches this creature: undead, or the races its feats name (and no undead if they say only).</summary>
    public static bool Turnable(World w, Creature turner, Creature o)
    {
        bool undead = true, named = false;
        var t = w.Resources.TwoDA(KindTable);
        for (int i = 0; i < t.RowCount; i++)
        {
            int race = t.GetInt(i, "Race", -1);
            if (race < 0 || !CreatureRules.HasFeat(w, turner, t.GetInt(i, "Feat", -1), ignoreUses: true)) continue;
            if (t.GetInt(i, "Only", 0) != 0) undead = false;
            named |= o.IsRace(race);
        }
        return named || undead && o.IsRace(RaceUndead);
    }

    /// <summary>
    /// fork_turnkind.2da Flee 1 (request 407, the Ravenloft cleric): a row the turner has the Feat of, for a creature of its Race,
    /// makes what would be destroyed (twice the turner's level in hit dice) flee at double speed instead, and die only when
    /// cornered (see <see cref="Step"/>).
    /// </summary>
    public static bool Flees(World w, Creature turner, Creature o)
    {
        var t = w.Resources.TwoDA(KindTable);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Flee", 0) != 0 && t.GetInt(i, "Race", -1) is >= 0 and var race && o.IsRace(race)
                && CreatureRules.HasFeat(w, turner, t.GetInt(i, "Feat", -1), ignoreUses: true)) return true;
        return false;
    }

    public const string ResistTable = "fork_turnresist";

    /// <summary>
    /// fork_turnresist.2da (request 407; tabletop rules): extra Turn Resistance for the creatures it names, added to the hit dice
    /// they count as. Every row that fits adds: Race (racialtypes row; empty = any), Feat and Local (a creature int variable that must
    /// be non-zero; both empty = no condition), Bonus (default 1), Wis 1 = the Wisdom modifier if it is more than Bonus.
    /// Ravenloft: a row Race 24 Bonus 1 (all undead), and one Race 24 with the undead lords' Feat, Bonus 1, Wis 1.
    /// No table, no bonus.
    /// </summary>
    public static int ResistanceBonus(World w, Creature t)
    {
        var table = w.Resources.TwoDA(ResistTable);
        int sum = 0;
        for (int i = 0; i < table.RowCount; i++)
        {
            if (table.GetInt(i, "Race", -1) is >= 0 and var race && !t.IsRace(race)) continue;
            if (table.GetInt(i, "Feat", -1) is >= 0 and var feat && !CreatureRules.HasFeat(w, t, feat, ignoreUses: true)) continue;
            string local = table.Get(i, "Local");
            if (local.Length > 0 && local != "****" && t.Locals.Ints.GetValueOrDefault(local) == 0) continue;
            int bonus = table.GetInt(i, "Bonus", 1);
            if (table.GetInt(i, "Wis", 0) != 0) bonus = Math.Max(bonus, CreatureRules.AbilityModifier(w, t, 4));
            sum += bonus;
        }
        return sum;
    }

    /// <summary>Turns or rebukes for the Turn Undead feat (its use is already spent).</summary>
    public void Turn(Creature c)
    {
        var w = _world;
        bool? choice = Rebukes(w, c);
        if (choice is not { } rebukes)
        {
            CreatureRules.AdjustFeatUses(w, c, NwRules.FeatTurnUndead, 1);
            Offer(w, c);
            return;
        }
        int spent = Pass(c, rebukes);
        // Ravenloft (request 407, Players Handbook p.48): a good or neutral cleric who turned nothing may reroll as a rebuke (an evil one the other
        // way round), and either way the Dark Powers check the attempt at 10% (fork_turnkind Retry 1 on a Feat the turner has).
        if (spent == 0 && CanRetry(w, c))
        {
            Tell(c, rebukes ? "驱散失败，改为尝试驱散。" : "驱散失败，改为尝试震慑。");
            Pass(c, !rebukes);
            PowersCheck(c);
        }
    }

    /// <summary>fork_turnkind.2da Retry (1: any class; or class numbers separated by commas, such as 2 for the cleric only): a row whose Feat the turner has lets a failed turning be rerolled the other way, at the cost of a powers check.</summary>
    public static bool CanRetry(World w, Creature c)
    {
        var t = w.Resources.TwoDA(KindTable);
        for (int i = 0; i < t.RowCount; i++)
        {
            string retry = t.Get(i, "Retry").Trim();
            if (retry.Length == 0 || retry == "****" || retry == "0" || !CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) continue;
            if (retry == "1") return true;   // 1: any class
            foreach (var part in retry.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (int.TryParse(part, out int cls) && cls != 1 && CreatureRules.EffectiveClassLevel(c, cls) > 0) return true;
        }
        return false;
    }

    /// <summary>Ravenloft's powers check at 10%: counted in OW_POWERS_CHECKS, a failure also in OW_POWERS_FAILS (for the module's scripts to answer).</summary>
    void PowersCheck(Creature c)
    {
        c.Locals.Ints[PowersChecksLocal] = c.Locals.Ints.GetValueOrDefault(PowersChecksLocal) + 1;
        if (D(100) > 10) return;
        c.Locals.Ints[PowersFailsLocal] = c.Locals.Ints.GetValueOrDefault(PowersFailsLocal) + 1;
        Tell(c, "黑暗力量察觉了你的举动。");
    }

    /// <summary>Request 407, the Ravenloft clerics' other dubious acts: the chance, in percent, that a powers check at <paramref name="percent"/> fails for this creature.
    /// A good or neutral cleric who may reroll a turning (fork_turnkind Retry) fails it at double the chance (never above 100); evil ones and everyone else at the stated one. 0 under classic rules.</summary>
    public static int PowersChance(World w, Creature c, int percent)
    {
        if (percent <= 0 || !ForkRaceGaps.Tabletop(w)) return 0;
        return c.GoodEvil > 30 && CanRetry(w, c) ? Math.Min(100, percent * 2) : Math.Min(100, percent);
    }

    /// <summary>The check itself (OpenWinter.PowersCheck): rolled against <see cref="PowersChance"/>, counted in OW_POWERS_CHECKS, a failure also in OW_POWERS_FAILS. Returns true when it failed.</summary>
    public static bool PowersCheckFor(World w, Creature c, int percent)
    {
        int chance = PowersChance(w, c, percent);
        if (chance <= 0) return false;
        c.Locals.Ints[PowersChecksLocal] = c.Locals.Ints.GetValueOrDefault(PowersChecksLocal) + 1;
        if (w.System<CombatSystem>().Dice.Roll(100) > chance) return false;
        c.Locals.Ints[PowersFailsLocal] = c.Locals.Ints.GetValueOrDefault(PowersFailsLocal) + 1;
        return true;
    }

    public const string PowersChecksLocal = "OW_POWERS_CHECKS", PowersFailsLocal = "OW_POWERS_FAILS";

    /// <summary>
    /// Request 719, 9 (a Chosen of Deneir's advanced turning): one use of turn undead against that creature alone, bonus added to
    /// the turning check and the turning damage; the caller has made the touch attack. 1 done, 0 no use left (or no turn undead),
    /// -1 not a creature the turner's turning reaches, -2 a neutral who has yet to choose, -5 classic rules.
    /// </summary>
    public int TurnOne(Creature c, Creature target, int bonus)
    {
        var w = _world;
        if (!ForkClassRules.Pnp(w)) return -5;
        if (target == c || target.IsDead || target.IsDestroyed || target.Area != c.Area || !Turnable(w, c, target)) return -1;
        if (Rebukes(w, c) is not { } rebukes) { Offer(w, c); return -2; }
        if (CreatureRules.RemainingFeatUses(w, c, NwRules.FeatTurnUndead) <= 0) return 0;
        CreatureRules.AdjustFeatUses(w, c, NwRules.FeatTurnUndead, -1);
        Pass(c, rebukes, target, bonus);
        return 1;
    }

    /// <summary>One pass of turning (or rebuking): returns the hit dice it affected.</summary>
    int Pass(Creature c, bool rebukes, Creature? only = null, int bonus = 0)
    {
        var w = _world;
        int level = Level(w, c), cha = Charisma(w, c);
        int hallow = (c.Locals.Ints.GetValueOrDefault(HallowLocal) != 0 ? rebukes ? -4 : 4 : 0) + (rebukes ? -ZoneModifier(w, c) : ZoneModifier(w, c));
        int check = D(20) + cha + CheckBonus(w, c) + hallow + bonus;
        int max = MaxHitDice(level, check);
        int budget = D(6) + D(6) + level + cha + c.Locals.Ints.GetValueOrDefault(BonusLocal) + (Glory(w, c) ? D(6) : 0) + bonus;
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        Visual(c, k[rebukes ? "VFX_FNF_LOS_EVIL_30" : "VFX_FNF_LOS_HOLY_30"]);
        string Name(Creature o) => o.Name.Resolve(w.Resources.Talk);
        Tell(c, $"{(rebukes ? "震慑不死" : "驱散不死")}：检定 {check}，可影响生命骰 ≤ {max}，共 {budget} 生命骰。");
        int commanded = w.AllObjects.OfType<Creature>().Where(o => o.Master == c.Id && o.Effects.Any(e => e.Tag == CommandTag)).Sum(o => HitDice(w, o));
        bool sun = c.Locals.Ints.GetValueOrDefault(SunLocal) != 0;
        int spent = 0;
        var targets = c.Area?.Objects.OfType<Creature>()
            .Where(o => o != c && (only == null || o == only) && !o.IsDead && !o.IsDestroyed && Turnable(w, c, o) && Distance(c, o) <= Range
                && !w.Factions.IsFriend(c, o) && Society.LineOfSight.Between(w, c, o))
            .OrderBy(o => Distance(c, o)).ToList() ?? [];
        foreach (var t in targets)
        {
            int hd = HitDice(w, t);
            if (hd > max || spent + hd > budget) continue;
            bool turned = t.Effects.Any(e => e.Tag == TurnedTag);
            bool alwaysTurned = CreatureRules.HasFeat(w, t, FeatArchlich, ignoreUses: true)
                || string.Equals(t.ResRef, "prc_xagya001", StringComparison.OrdinalIgnoreCase);
            bool rebuke = rebukes && !alwaysTurned;
            if (turned)
            {
                // A rebuker can dispel another's turning: a check at least the one that turned it.
                if (!rebuke || !_turned.TryGetValue(t.Id, out var by) || by.Turner == c.Id || check < by.Check) continue;
                spent += hd;
                fx.RemoveWhere(t, e => e.Tag == TurnedTag);
                _turned.Remove(t.Id);
                Tell(c, $"{Name(t)} 不再被驱散。");
                continue;
            }
            if (CreatureRules.HasFeat(w, t, rebuke ? FeatImmuneRebuke : FeatTurningImmunity, ignoreUses: true)) continue;
            if (rebuke && t.Effects.Any(e => e.Tag is CowerTag or CommandTag)) continue;
            spent += hd;
            Signal(c, t);
            bool half = 2 * hd <= level;
            if (!sun && !rebuke && half && Flees(w, c, t))
            {
                Visual(t, k["VFX_IMP_SUNSTRIKE"]);
                fx.Apply(Link([New(k, "TURNED", c, 4), New(k, "VISUALEFFECT", c, k["VFX_DUR_MIND_AFFECTING_FEAR"]), New(k, "VISUALEFFECT", c, k["VFX_DUR_CESSATE_NEGATIVE"]),
                    New(k, "MOVEMENT_SPEED_INCREASE", c, 100)], TurnedTag), k.Temporary, t, Rounds * Round);
                _turned[t.Id] = (c.Id, check, Distance(c, t), c.Position);
                _doomed[t.Id] = (t.Position, false);
                Tell(c, $"{Name(t)} 惊恐逃窜，被困住就会被摧毁。");
            }
            else if (sun || !rebuke && half)
            {
                Visual(t, k["VFX_IMP_SUNSTRIKE"]);
                var death = New(k, "DEATH", c, 0, 1);
                fx.Apply(death, k.Instant, t, 0);
                Tell(c, $"{Name(t)} 被摧毁。");
            }
            else if (!rebuke)
            {
                Visual(t, k["VFX_IMP_SUNSTRIKE"]);
                fx.Apply(Link(New(k, "TURNED", c, 4), New(k, "VISUALEFFECT", c, k["VFX_DUR_MIND_AFFECTING_FEAR"]), New(k, "VISUALEFFECT", c, k["VFX_DUR_CESSATE_NEGATIVE"]), TurnedTag),
                    k.Temporary, t, Rounds * Round);
                _turned[t.Id] = (c.Id, check, Distance(c, t), c.Position);
            }
            else if (half && commanded + hd <= level)
            {
                commanded += hd;
                Visual(t, k["VFX_IMP_DOMINATE_S"]);
                var command = New(k, "CUTSCENE_DOMINATED", c, 21);
                command.Tag = CommandTag;
                fx.Apply(command, k.Permanent, t, 0);
                Tell(c, $"{Name(t)} 听你号令。");
            }
            else
            {
                fx.Apply(Link(New(k, "DAZED", c, 5), New(k, "AC_DECREASE", c, 2, k["AC_DODGE_BONUS"], k["AC_VS_DAMAGE_TYPE_ALL"]),
                    New(k, "VISUALEFFECT", c, k["VFX_DUR_MIND_AFFECTING_FEAR"]), New(k, "VISUALEFFECT", c, k["VFX_DUR_CESSATE_NEGATIVE"]), CowerTag),
                    k.Temporary, t, Rounds * Round);
            }
            // request 630: Azure Turning, positive energy on what the turning turns or destroys
            if (!rebuke && !t.IsDead && Rules.ForkBonuses.Extra(w, c, "TurnDamage") is > 0 and var sear)
            {
                int hurt = 0;
                for (int i = 0; i < Math.Min(sear, 50); i++) hurt += D(8);
                fx.Apply(New(k, "DAMAGE", c, hurt, CombatK.DamagePositive, 0), k.Instant, t, 0);
            }
        }
        if (rebukes && commanded > 0) Tell(c, $"号令中的不死生物：{commanded} / {level} 生命骰。");
        return spent;
    }

    Effect New(EffectConstants k, string type, Creature creator, params int[] ints)
    {
        var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = creator.Id, IgnoreImmunity = true, SpellId = -1 };
        for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
        return e;
    }

    Effect Link(Effect first, Effect second, Effect third, string tag) => Link([first, second, third], tag);
    Effect Link(Effect first, Effect second, Effect third, Effect fourth, string tag) => Link([first, second, third, fourth], tag);

    Effect Link(Effect[] effects, string tag)
    {
        foreach (var e in effects) e.Tag = tag;
        var link = effects[0].Copy(false);
        link.Linked.Clear();
        foreach (var e in effects) link.Linked.Add(e.Copy(false));
        link.LinkId = _world.System<EffectSystem>().NewLinkId();
        foreach (var leaf in link.Linked) leaf.LinkId = link.LinkId;
        return link;
    }

    void Visual(Creature on, int vfx)
    {
        var k = EffectConstants.Of(_world);
        if (vfx < 0) return;
        var e = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, Creator = on.Id };
        e.Ints[0] = vfx;
        _world.System<EffectSystem>().Apply(e, k.Instant, on, 0);
    }

    void Tell(Creature c, string text)
    {
        var player = c.IsPC ? c : _world.Get<Creature>(c.Master) is { IsPC: true } master ? master : null;
        if (player != null) _world.Output?.SendMessage(player, text);
    }

    /// <summary>The undead hears of it as of a harmful spell (EventSpellCastAt), so it knows who did it.</summary>
    void Signal(Creature c, Creature t)
    {
        int spell = c.LastSpell?.SpellId ?? -1;
        var ctx = new EventContext().Set("SpellCaster", c.Id).Set("SpellId", spell).Set("SpellHarmful", 1);
        _world.After(0, () =>
        {
            if (t.IsDestroyed) return;
            t.LastSpellCaster = c.Id;
            t.LastSpellCastAt = spell;
            t.LastSpellHarmful = true;
            Society.SocietyService.SetLastHostileActor(_world, t, c);
            _world.RunEvent(t, "ScriptSpellAt", ctx);
        });
    }

    /// <summary>The turner stepping closer to an undead it turned, within 10 feet, ends the turning (standing there doesn't).</summary>
    public void Step(float dt)
    {
        if (_turned.Count == 0 || (_wait += dt) < 0.5f) return;
        _wait = 0;
        var fx = _world.System<EffectSystem>();
        foreach (var (id, seen) in _doomed.ToList())
        {
            if (_world.Get<Creature>(id) is not { } d || !d.Effects.Any(e => e.Tag == TurnedTag)) { _doomed.Remove(id); continue; }
            bool moving = Vector3.Distance(d.Position, seen.At) > Cornered;
            if (!moving && seen.Moved && !d.IsDead)
            {
                // It ran and now cannot: cornered.
                _doomed.Remove(id);
                var k = EffectConstants.Of(_world);
                Visual(d, k["VFX_IMP_SUNSTRIKE"]);
                fx.Apply(New(k, "DEATH", d, 0, 1), k.Instant, d, 0);
                if (_turned.TryGetValue(id, out var by) && _world.Get<Creature>(by.Turner) is { } turner)
                    Tell(turner, $"{d.Name.Resolve(_world.Resources.Talk)} 无路可逃，被摧毁。");
                continue;
            }
            _doomed[id] = (d.Position, seen.Moved || moving);
        }
        foreach (var (id, by) in _turned.ToList())
        {
            if (_world.Get<Creature>(id) is not { } t || !t.Effects.Any(e => e.Tag == TurnedTag)) { _turned.Remove(id); continue; }
            if (_world.Get<Creature>(by.Turner) is not { } c || c.Area != t.Area) continue;
            float now = Distance(c, t);
            bool moved = Vector3.Distance(c.Position, by.From) > 0.1f;
            if (moved && now <= Approach && now < by.Distance - 0.05f)
            {
                fx.RemoveWhere(t, e => e.Tag == TurnedTag);
                _turned.Remove(id);
                Tell(c, $"你逼近了 {t.Name.Resolve(_world.Resources.Talk)}，驱散效果结束。");
                continue;
            }
            _turned[id] = (by.Turner, by.Check, now, c.Position);
        }
    }

    /// <summary>A neutral cleric's one choice: turn or rebuke (PH p.33).</summary>
    public static void Offer(World w, Creature c)
    {
        if ((c.IsPC ? c : HenchmanChoice.IsManual(c) ? w.Get<Creature>(c.Master) : null) is not { IsPC: true } player) return;
        var rows = new JsonArray();
        if (c != player) rows.Add((JsonNode)Label(c.Name.Resolve(w.Resources.Talk)));
        rows.Add((JsonNode)Label("中立的牧师要选一次：驱散不死，还是震慑不死？"));
        rows.Add((JsonNode)Label("之后不能再改。这次的次数已退回。"));
        rows.Add((JsonNode)new JsonObject { ["type"] = "button", ["id"] = $"turn_{c.Id}", ["label"] = "驱散（摧毁或驱逐不死生物）", ["width"] = 340f, ["height"] = 30f });
        rows.Add((JsonNode)new JsonObject { ["type"] = "button", ["id"] = $"rebuke_{c.Id}", ["label"] = "震慑（威吓或号令不死生物）", ["width"] = 340f, ["height"] = 30f });
        var window = new JsonObject
        {
            ["version"] = 1, ["title"] = "驱散不死", ["geometry"] = new JsonObject { ["x"] = -1f, ["y"] = -1f, ["w"] = 400f, ["h"] = 240f },
            ["resizable"] = true, ["collapsed"] = false, ["closable"] = true, ["transparent"] = false, ["border"] = true,
            ["root"] = new JsonObject { ["type"] = "col", ["children"] = rows },
        };
        w.System<NuiService>().Create(player, window, "", WindowId, "");
    }

    static JsonObject Label(string text) => new() { ["type"] = "label", ["value"] = text, ["text_halign"] = 1, ["text_valign"] = 0, ["height"] = 26f };

    public static void Clicked(World w, Creature player, string type, string element)
    {
        if (type != "click") return;
        int at = element.LastIndexOf('_');
        if (at < 0 || !uint.TryParse(element[(at + 1)..], out uint id) || w.Get<Creature>(id) is not { } c
            || c != player && (c.Master != player.Id || !HenchmanChoice.IsManual(c))) return;
        string what = element[..at];
        if (what is not ("turn" or "rebuke") || c.Locals.Ints.GetValueOrDefault(RebukesLocal) != 0) return;
        c.Locals.Ints[RebukesLocal] = what == "rebuke" ? 1 : 2;
        c.Locals.Touch(RebukesLocal);
        var nui = w.System<NuiService>();
        if (nui.Find(player, WindowId) is { } open) nui.Destroy(player, open.Token);
        w.Output?.SendMessage(player, what == "rebuke" ? "你选择了震慑不死。" : "你选择了驱散不死。");
    }
}
