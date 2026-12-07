using System.Globalization;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Standing bonuses scripts give a creature (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it
/// off). Each is kept under its source, so giving it again replaces it instead of adding to it. They stack as in D&amp;D 3.5:
/// of one type the best counts, except dodge, circumstance and untyped bonuses, which add up over different sources;
/// penalties add up over different sources. One source never counts twice for the same thing. A bonus may have conditions
/// (a feat, levels in a class): it counts only while the creature meets them all, whether or not a script takes it back.
/// The engine's limits on ability, saving throw and skill bonuses are for items and effects, and don't count these.
/// An enhancement bonus to an ability doesn't stack with those of worn items (a creature's skin isn't worn: modules keep
/// class abilities there). Bonuses from effects have no types here, and simply add.
/// </summary>
public static class ForkBonuses
{
    /// <summary>The creature local (string) that holds the bonuses kept with the character.</summary>
    public const string KeptLocal = "OW_GRANTS";
    public const int MaxSourceLength = 64, MaxConditions = 4;

    public enum Lasts
    {
        /// <summary>Until the character leaves the game (a saved game keeps it).</summary>
        Session,
        /// <summary>Until it rests or leaves.</summary>
        Rest,
        /// <summary>With the character.</summary>
        Keep,
    }

    public enum Result { Done = 1, NotApplicable = 2, BadItem = -1, BadType = -2, BadSource = -3, BadDuration = -4, NoSkill = -5 }

    static readonly string[] Types =
    {
        "alchemical", "armor", "circumstance", "competence", "deflection", "dodge", "enhancement", "inherent", "insight",
        "luck", "morale", "natural", "profane", "racial", "resistance", "sacred", "shield", "size", "untyped",
    };
    /// <summary>Is this one of the book's bonus types.</summary>
    public static bool IsType(string type) => Array.IndexOf(Types, type) >= 0;

    static readonly string[] Abilities = { "Str", "Dex", "Con", "Int", "Wis", "Cha" };
    static readonly string[] Saves = { "AllSaves", "Fortitude", "Reflex", "Will" };
    const string AllSkills = "AllSkills", SkillPrefix = "Skill:", Enhancement = "enhancement";
    /// <summary>Ability checks (request 64): "Check:Str" … "Check:Cha", and "Check:All" for every one of them.</summary>
    const string CheckPrefix = "Check:", AllChecks = "Check:All";
    static readonly string[] Checks = Abilities.Select(a => CheckPrefix + a).ToArray();
    /// <summary>
    /// Request 335: "Attack" and "Damage" (attack rolls, weapon damage), each with conditions on the blow after a '|',
    /// split by ',', all to hold: Melee, Ranged, Natural, Unarmed, Weapon, Race:row, Subtype:name, Align:Good|Evil|Lawful|Chaotic,
    /// Incorporeal. "AbilityDamage": less of each ability damage taken. "Resist:Trip", "Resist:BullRush", "Resist:Overrun":
    /// on the checks against being tripped, bull rushed or overrun.
    /// </summary>
    /// <summary>
    /// Request 345 (psionic disciplines): "AC" (counts as a deflection bonus to armour class, the types stacking as
    /// everywhere here), "Initiative", "Speed" (feet more on a 30-foot move, 10 for +33%), "Trained:row" (the skill may be
    /// used as if trained: GetHasSkill says yes and its check isn't refused). A condition "Focus" holds only while the
    /// creature is psionically focused (PRC_PsionicFocus), however it got it.
    /// </summary>
    const string AcItem = "AC", InitiativeItem = "Initiative", SpeedItem = "Speed", TrainedPrefix = "Trained:", FocusCondition = "Focus";
    const string AttackItem = "Attack", DamageItem = "Damage", AbilityDamageItem = "AbilityDamage";
    /// <summary>
    /// Request 451: "FallReduce" (feet a fall counts shorter, on top of Slow Fall), "SwimSpeed" (a swim speed in feet, or the best of it and
    /// the race's), "PowerPointAbility" (that many points more on the manifesting ability, for the extra power points only).
    /// A "Damage|…" item with the condition "As:Fire" (also Acid, Cold, Electrical, Sonic, Divine, Magical, Negative, Positive) is that many points of
    /// that type of damage, not plain: it counts against the target's resistance and immunity to it, and isn't in <see cref="ToDamage"/>.
    /// </summary>
    const string FallReduceItem = "FallReduce", SwimSpeedItem = "SwimSpeed", PowerPointAbilityItem = "PowerPointAbility", AsPrefix = "As:";
    internal static readonly (string Name, int Type)[] DamageTypes =
    {
        ("Acid", Combat.CombatK.DamageAcid), ("Cold", Combat.CombatK.DamageCold), ("Divine", Combat.CombatK.DamageDivine),
        ("Electrical", Combat.CombatK.DamageElectrical), ("Fire", Combat.CombatK.DamageFire), ("Magical", Combat.CombatK.DamageMagical),
        ("Negative", Combat.CombatK.DamageNegative), ("Positive", Combat.CombatK.DamagePositive), ("Sonic", Combat.CombatK.DamageSonic),
    };
    /// <summary>
    /// Request 455 (1): "Immune:Confusion" (and Fear, Sleep, Charm ... the names of IMMUNITY_TYPE_*; any value above 0): the creature is
    /// immune to that while the bonus counts, so with the condition Focus only while it is psionically focused.
    /// </summary>
    const string ImmunePrefix = "Immune:";
    /// <summary>Request 633: no IMMUNITY_TYPE_* of the game; what would exhaust the creature only fatigues it.</summary>
    const int ExhaustionImmunity = 1000;
    public static bool NoExhaustion(World w, Creature c) => Immune(w, c, ExhaustionImmunity);
    static readonly (string Name, int Type)[] ImmunityNames =
    {
        ("Mind", 1), ("Poison", 2), ("Disease", 3), ("Fear", 4), ("Trap", 5), ("Paralysis", 6), ("Blindness", 7), ("Deafness", 8), ("Slow", 9), ("Entangle", 10),
        ("Silence", 11), ("Stun", 12), ("Sleep", 13), ("Charm", 14), ("Dominate", 15), ("Confusion", 16), ("Cursed", 17), ("Dazed", 18), ("AbilityDecrease", 19),
        ("AttackDecrease", 20), ("DamageDecrease", 21), ("DamageImmunityDecrease", 22), ("AcDecrease", 23), ("MovementSpeedDecrease", 24), ("SavingThrowDecrease", 25),
        ("SpellResistanceDecrease", 26), ("SkillDecrease", 27), ("Knockdown", 28), ("NegativeLevel", 29), ("SneakAttack", 30), ("CriticalHit", 31), ("DeathMagic", 32), ("Exhaustion", ExhaustionImmunity),
    };
    /// <summary>A bonus that lasts until its giver's next turn (request 455 (2)): the condition Until:NextTurn:&lt;hex object id&gt; becomes Turn:id:round:ms.</summary>
    const string TurnCondition = "Turn";
    static readonly ConditionalWeakTable<Creature, int[]> Rounds = new();
    /// <summary>Turn-based combat: a creature's turn begins, so what lasted until it ends.</summary>
    public static void TurnBegan(Creature c) => Rounds.GetValue(c, _ => new int[1])[0]++;
    static int Round(Creature c) => Rounds.TryGetValue(c, out var r) ? r[0] : 0;
    /// <summary>
    /// Request 396 (psionic domain auras): "Grapple", "Trip", "Bullrush", "Disarm" (a bonus on that maneuver's check, making it
    /// or resisting it), "CritThreat" (the threat range of the creature's weapons grows by that many numbers, once, not doubled
    /// by Improved Critical), "HardnessHalf" (any value above 0: what it strikes counts half its hardness) and "Penetration"
    /// (a bonus on the caster level check to beat spell or power resistance, with conditions on the target after a '|':
    /// Type:Outsider, Race:row, Subtype:name, Align:Evil, e.g. "Penetration|Type:Outsider").
    /// </summary>
    const string CritThreatItem = "CritThreat", HardnessHalfItem = "HardnessHalf", HardnessCutItem = "HardnessCut", HardnessIgnoreItem = "HardnessIgnore", StrikeAsItem = "StrikeAs", WeaponShatterItem = "WeaponShatter", PenetrationItem = "Penetration", CasterLevelTake10Item = "CasterLevelTake10";
    /// <summary>
    /// Request 421 (divine mind auras): "SpellDC" (more on the save DC of the spells and powers the creature casts, the whole
    /// DC or only those whose descriptors include one of the named, "SpellDC|Descriptor:Light", "SpellDC|Descriptor:Darkness":
    /// each condition is one descriptor, all to be among the spell's) and "FatigueIgnore" (any value above 0: the creature
    /// feels none of the harm of fatigue or exhaustion while it lasts; it is still fatigued, FatigueLevel says so).
    /// </summary>
    const string SpellDcItem = "SpellDC", FatigueIgnoreItem = "FatigueIgnore", IgnoreIncorporealMissItem = "IgnoreIncorporealMiss", DescriptorPrefix = "Descriptor:";
    /// <summary>prc_spells.2da Descriptor bits (PRC8's DESCRIPTOR_*) by name.</summary>
    static readonly (string Name, int Bit)[] DescriptorBits =
    {
        ("Acid", 0x1), ("Air", 0x2), ("Chaotic", 0x4), ("Cold", 0x8), ("Darkness", 0x10), ("Death", 0x20), ("Earth", 0x40), ("Electricity", 0x80),
        ("Evil", 0x100), ("Fear", 0x200), ("Fire", 0x400), ("Force", 0x800), ("Good", 0x1000), ("LanguageDependent", 0x2000), ("Lawful", 0x4000),
        ("Light", 0x8000), ("MindAffecting", 0x10000), ("Sonic", 0x20000), ("Water", 0x40000),
    };
    /// <summary>The prc_spells.2da Descriptor bit of a descriptor name (0 when it has none there: Shadow, Negative and the like come from fork_spelldesc).</summary>
    public static int DescriptorBit(string name) => DescriptorBits.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Bit;
    /// <summary>Request 423: "Penetration|Element:Air" (also Earth, Fire, Water) is no bonus on resistance checks: the creature's blows count as having that element against damage reduction.</summary>
    static readonly string[] Elements = { "Air", "Earth", "Fire", "Water" };
    static readonly string[] ManeuverItems = { "Grapple", "Trip", "Bullrush", "Disarm" };
    static readonly string[] Resists = { "Resist:Trip", "Resist:BullRush", "Resist:Overrun", "Resist:Grapple", "Resist:Disarm", "Resist:Sunder" };
    public const char SunderMove = 's';
    static readonly string[] BlowConditions = { "Melee", "Ranged", "Natural", "Unarmed", "Weapon", "Incorporeal", "VsHurt", "VsAttackerOfAlly", "Charge", "Favored", "Within30", "LowerHD", "Higher" };
    /// <summary>The conditions on the blow itself (the others are about the target alone, and a "Penetration" item may have those).</summary>
    static readonly string[] StrikeAsNames = { "Good", "Evil", "Lawful", "Chaotic", "Magic", "Silver", "ColdIron", "Adamantine" };
    static readonly string[] OnlyBlows = { "Melee", "Ranged", "Natural", "Unarmed", "Weapon", "VsAttackerOfAlly", "Charge", "Within30", "Higher" };
    /// <summary>
    /// Request 630 (incarnum feats). With conditions on the blow: "CritConfirm" (on the roll that confirms a threat), "CritDamage"
    /// (on a critical hit's weapon damage, multiplied with it). Plain: "PrecisionDamage" (once on a blow with sneak attack, sudden
    /// strike, skirmish or other precision dice), "StunDamage", "StunDC" (Stunning Fist), "SmiteDamage", "SmiteUses" (uses a day
    /// of the smite feats), "FavoredSkill" (on the favoured enemy skills against a favoured enemy), "TurnDamage" (d8 of damage to
    /// each undead a turning affects), "PowerPoints", "RunSpeed" (feet), "RunCheck", "RunKeepDex" (above 0), "RunAooAC" (armour
    /// class against attacks of opportunity while running), "DodgeTarget" (dodge armour class against the creature local object
    /// OW_DODGE_TARGET, or the one being attacked), "Feint", "ExpertiseAC" (no more than the Combat Expertise penalty),
    /// "PowerAttackDamage" (no more than the Power Attack penalty), "Overrun", "Sunder" (the attacker's checks), "Dispel" (the
    /// dispel check), and two for scripts to read: "HealingLevel" (class levels more for lay on hands), "MassiveSave".
    /// </summary>
    public const string CritConfirmItem = "CritConfirm", CritDamageItem = "CritDamage", DodgeTargetLocal = "OW_DODGE_TARGET";
    public static readonly string[] FeatHookItems =
    {
        "PrecisionDamage", "StunDamage", "StunDC", "SmiteDamage", "SmiteUses", "FavoredSkill", "TurnDamage", "PowerPoints", "RunSpeed", "RunCheck",
        "RunKeepDex", "RunAooAC", "DodgeTarget", "Feint", "ExpertiseAC", "PowerAttackDamage", "Overrun", "Sunder", "Dispel", "HealingLevel", "MassiveSave",
        "SpellDamageAcid", "SpellDamageCold", "SpellDamageElectrical", "SpellDamageFire", "SpellDamageSonic",   // request 734
    };

    /// <summary>
    /// Request 675 (binder): "HP" (maximum hit points more or less, while the source lasts; current hit points move with the maximum as with Constitution) and
    /// "SlipperyMind" (any value above 0: PHB p.51, see <see cref="ForkSlipperyMind"/>). The blow condition "LowerHD": the target has fewer Hit Dice than the attacker.
    /// </summary>
    const string HitPointsItem = "HP", SlipperyMindItem = "SlipperyMind";

    [ThreadStatic] static bool _countingHitPoints;

    public static int ToHitPoints(World w, Creature c)
    {
        // A condition on an HP bonus may itself ask for the maximum (HPBelow): while it is being worked out the bonuses count for nothing.
        if (_countingHitPoints || !HasAny(w, c)) return 0;
        _countingHitPoints = true;
        try { return Sum(w, c, HitPointsItem, null); }
        finally { _countingHitPoints = false; }
    }

    public static bool SlipperyMind(World w, Creature c) => HasAny(w, c) && Sum(w, c, SlipperyMindItem, null) > 0;

    /// <param name="While">The conditions, "Feat:3235;Class:87:5", or "".</param>
    sealed record Bonus(string Source, string Item, string Type, int Value, Lasts Lasts, string While);

    sealed class Parsed
    {
        public string? Session, Kept;
        public List<Bonus> All = new();
    }

    static readonly ConditionalWeakTable<Creature, Parsed> Cache = new();
    static readonly List<Bonus> None = new();

    static bool Tabletop(World w) => w.System<SkillSystem>().PnpRules;

    /// <summary>Whether the creature has any: nothing else is worked out for one that doesn't.</summary>
    static bool HasOwn(Creature c) => c.SessionBonuses is { Length: > 0 } || c.Locals.Strings.ContainsKey(KeptLocal);

    /// <summary>Whether the creature may have any: its own, or the module has a fork_feat_grant table.</summary>
    static bool HasAny(World w, Creature c) => HasOwn(c) || w.Resources.TwoDA(GrantTable).RowCount > 0 || w.Resources.TwoDA(RageTable).RowCount > 0;

    static List<Bonus> Own(Creature c)
    {
        if (!HasOwn(c)) return None;
        var cache = Cache.GetOrCreateValue(c);
        var kept = c.Locals.Strings.GetValueOrDefault(KeptLocal);
        if (!ReferenceEquals(cache.Session, c.SessionBonuses) || !ReferenceEquals(cache.Kept, kept))
        {
            (cache.Session, cache.Kept) = (c.SessionBonuses, kept);
            cache.All = Read(c.SessionBonuses).Concat(Read(kept, Lasts.Keep)).ToList();
        }
        return cache.All;
    }

    public const string GrantTable = "fork_feat_grant";

    /// <summary>
    /// What the creature has besides what scripts gave it: the rows of fork_feat_grant.2da (Feat, Item, Type, Amount, Cond;
    /// request 380) of the feats it holds, each as a bonus that lasts as long as the feat does. Item and Type are what
    /// <see cref="Grant"/> takes ("Damage|Melee,Race:24", "Attack", "Initiative", "AC", "Skill:8"...), Cond the conditions
    /// ("Feat:3235;Class:87:5;Focus" and, on the creature's weapon, Wield:row[,row] = it wields a weapon of one of those
    /// baseitems.2da rows in its main hand). Several rows of one feat are different sources.
    /// </summary>
    const string RageTable = "fork_rage", RageCondition = "Rage", HpBelowCondition = "HPBelow", TerrainCondition = "Terrain", TwoLightCondition = "TwoLight";
    static readonly (string Col, string Item, string Type)[] RageColumns = { ("Str", "Str", "morale"), ("Con", "Con", "morale"), ("Will", "Will", "morale"), ("AC", "AC", "untyped"), ("Ref", "Reflex", "morale"), ("AttackPenalty", "Attack", "untyped") };

    static List<Bonus> Of(World w, Creature c)
    {
        var own = Own(c);
        var t = w.Resources.TwoDA(GrantTable);
        var rage = w.Resources.TwoDA(RageTable);
        if (t.RowCount == 0 && rage.RowCount == 0) return own;
        List<Bonus>? all = null;
        // Request 380 ④ fork_rage (Feat Str Con Will AC): while raging, morale bonuses to Str, Con, Will saves, and an AC change (signed).
        for (int r = 0; r < rage.RowCount; r++)
        {
            int feat = rage.GetInt(r, "Feat", -1);
            if (feat < 0 || !c.Feats.Contains(feat)) continue;
            foreach (var (col, item, type) in RageColumns)
                if (rage.GetInt(r, col, 0) is not 0 and var v) (all ??= own.ToList()).Add(new Bonus($"rage/{feat}/{r}/{col}", item, type, v, Lasts.Keep, rage.Get(r, "Trigger").Trim() is { Length: > 0 } trigger && trigger != "****" ? RageCondition + ";" + trigger : RageCondition));
        }
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1);
            if (feat < 0 || !c.Feats.Contains(feat) || !int.TryParse(t.Get(r, "Amount"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount) || amount == 0) continue;
            if (ItemName(w, t.Get(r, "Item")) is not { } item) continue;
            if (Types.FirstOrDefault(x => x.Equals(t.Get(r, "Type").Trim(), StringComparison.OrdinalIgnoreCase)) is not { } type) type = "untyped";
            string cond = t.Get(r, "Cond").Trim();
            all ??= own.ToList();
            amount *= Progression.ForkPickGroups.Times(c, feat);                            // request 699: picked again
            all.Add(new Bonus($"featgrant/{feat}/{r}", item, type, amount, Lasts.Keep, cond is "****" ? "" : cond));
        }
        return all ?? own;
    }

    // One bonus a line: source, item, type, value, "Rest" or nothing, and the conditions, separated by tabs.
    static IEnumerable<Bonus> Read(string? text, Lasts? lasts = null)
    {
        foreach (var line in (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = line.Split('\t');
            if (p.Length >= 4 && int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                yield return new(p[0], p[1], p[2], value, lasts ?? (p.Length > 4 && p[4] == "Rest" ? Lasts.Rest : Lasts.Session),
                    p.Length > 5 ? p[5] : "");
        }
    }

    static string Write(IEnumerable<Bonus> bonuses) => string.Join('\n', bonuses.Select(b =>
        string.Join('\t', b.Source, b.Item, b.Type, b.Value.ToString(CultureInfo.InvariantCulture), b.Lasts == Lasts.Rest ? "Rest" : "", b.While)));

    static void Store(World w, Creature c, List<Bonus> all)
    {
        c.SessionBonuses = Write(all.Where(b => b.Lasts != Lasts.Keep)) is { Length: > 0 } session ? session : null;
        if (Write(all.Where(b => b.Lasts == Lasts.Keep)) is { Length: > 0 } kept) c.Locals.Strings[KeptLocal] = kept;
        else c.Locals.Strings.Remove(KeptLocal);
        c.Locals.Touch(KeptLocal);
        CreatureRules.EnsureInit(w, c);
        CreatureRules.SyncHitPoints(w, c);
        w.MarkChanged(c);
    }

    /// <summary>The proper spelling of what a bonus is to, or null.</summary>
    static string? ItemName(World w, string item)
    {
        if (Abilities.Concat(Saves).Append(AllSkills).Concat(Checks).Append(AllChecks).Append(AbilityDamageItem).Concat(Resists)
            .FirstOrDefault(n => n.Equals(item, StringComparison.OrdinalIgnoreCase)) is { } name) return name;
        if (BlowItem(w, item) is { } blow) return blow;
        if (item.Split('|', 2) is [var head, var tail] && head.Trim().Equals(StrikeAsItem, StringComparison.OrdinalIgnoreCase))   // request 777
        {
            var p = tail.Split(',', StringSplitOptions.TrimEntries);
            bool melee = p.Length == 2 && p[1].Equals("Melee", StringComparison.OrdinalIgnoreCase);
            return (p.Length == 1 || melee) && StrikeAsNames.FirstOrDefault(n => n.Equals(p[0], StringComparison.OrdinalIgnoreCase)) is { } kind
                ? StrikeAsItem + "|" + kind + (melee ? ",Melee" : "") : null;
        }
        if (item.StartsWith(ImmunePrefix, StringComparison.OrdinalIgnoreCase)
            && ImmunityNames.FirstOrDefault(n => n.Name.Equals(item[ImmunePrefix.Length..].Trim(), StringComparison.OrdinalIgnoreCase)) is { Name: not null } imm) return ImmunePrefix + imm.Name;
        if (new[] { AcItem, InitiativeItem, SpeedItem, FallReduceItem, SwimSpeedItem, PowerPointAbilityItem, CritThreatItem, HardnessHalfItem, HardnessCutItem, HardnessIgnoreItem, HardnessIgnoreItem + "|Melee", WeaponShatterItem, "NoHigherGround", FatigueIgnoreItem, IgnoreIncorporealMissItem, CasterLevelTake10Item, HitPointsItem, SlipperyMindItem }.Concat(ManeuverItems).Concat(FeatHookItems).FirstOrDefault(n => n.Equals(item, StringComparison.OrdinalIgnoreCase)) is { } plain) return plain;
        if (item.StartsWith(TrainedPrefix, StringComparison.OrdinalIgnoreCase) && SkillRowOf(w, item[TrainedPrefix.Length..]) is >= 0 and var trained)
            return TrainedPrefix + trained.ToString(CultureInfo.InvariantCulture);
        return item.StartsWith(SkillPrefix, StringComparison.OrdinalIgnoreCase) && SkillRowOf(w, item[SkillPrefix.Length..]) is >= 0 and var skill
            ? SkillPrefix + skill.ToString(CultureInfo.InvariantCulture) : null;
    }

    /// <summary>
    /// The skills.2da row a skill item names (request 226, "Skill:Balance", "Trained:SenseMotive"): the row number, or the Label of a row, the way
    /// the engine finds the skills a module adds. -1 when there is no such row (a label the module's skills.2da doesn't have yet is
    /// <see cref="Result.NoSkill"/>, so the script can tell).
    /// </summary>
    public static int SkillRowOf(World w, string name)
    {
        name = name.Trim();
        var t = w.Resources.TwoDA("skills");
        if (name.Length > 0 && name.All(char.IsAsciiDigit)) return int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out int row) && row < t.RowCount ? row : -1;
        if (name.Length == 0 || Array.IndexOf(t.Columns, "Label") < 0) return -1;
        for (int r = 0; r < t.RowCount; r++)
            if (Skills.SkillSystem.SameLabel(t.Get(r, "Label"), name)) return r;
        return -1;
    }

    static bool NamesMissingSkill(World w, string item) =>
        (item.StartsWith(SkillPrefix, StringComparison.OrdinalIgnoreCase) || item.StartsWith(TrainedPrefix, StringComparison.OrdinalIgnoreCase))
        && item[(item.IndexOf(':') + 1)..].Trim() is { Length: > 0 } rest && char.IsAsciiLetter(rest[0]) && SkillRowOf(w, rest) < 0;

    const string NoDamageCondition = "NoDamage", DamageDescriptor = "Damage";

    /// <summary>The proper spelling of a SpellDC condition that needs the creature saving (request 777), or null.</summary>
    static string? TargetCondition(World w, string raw)
    {
        if (raw.Equals(NoDamageCondition, StringComparison.OrdinalIgnoreCase)) return NoDamageCondition;
        var p = raw.Split(':', 2);
        if (p.Length != 2 || p[1].Length == 0) return null;
        if (p[0].Equals("Type", StringComparison.OrdinalIgnoreCase) && p[1].All(char.IsAsciiLetter)) return $"Type:{p[1]}";
        if (p[0].Equals("Race", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out int race) && race < w.Resources.TwoDA("racialtypes").RowCount) return $"Race:{race}";
        if (p[0].Equals("Subtype", StringComparison.OrdinalIgnoreCase) && !p[1].Any(ch => ch is ',' or '|' or '\t' or '\n')) return $"Subtype:{p[1]}";
        if (p[0].Equals("Align", StringComparison.OrdinalIgnoreCase)
            && new[] { "Good", "Evil", "Lawful", "Chaotic" }.FirstOrDefault(n => n.Equals(p[1], StringComparison.OrdinalIgnoreCase)) is { } align) return $"Align:{align}";
        return null;
    }

    /// <summary>
    /// Request 777: the "SpellDC" items with a condition on the creature saving (Type, Race, Subtype, Align, NoDamage), added
    /// as it saves against the spell. NoDamage holds unless fork_spelldesc names the spell "Damage". Descriptor conditions of
    /// the same item must hold too; items without a target condition are <see cref="ToSpellDc"/>'s.
    /// </summary>
    public static int ToSpellDcAgainst(World w, Creature caster, Creature target, int spell) =>
        HasAny(w, caster) ? SumWhere(w, caster, i =>
        {
            if (!i.StartsWith(SpellDcItem + "|", StringComparison.Ordinal)) return false;
            var conditions = i[(SpellDcItem.Length + 1)..].Split(',');
            if (conditions.All(c => c.StartsWith(DescriptorPrefix, StringComparison.Ordinal))) return false;
            return conditions.All(c =>
                c == NoDamageCondition ? !ForkSpellDescriptors.Has(w, caster, spell, DamageDescriptor)
                : c.StartsWith(DescriptorPrefix, StringComparison.Ordinal) ? ForkSpellDescriptors.Has(w, caster, spell, c[DescriptorPrefix.Length..])
                : Fits(w, "|" + c, caster, target, null));
        }) : 0;

    /// <summary>The proper spelling of "Attack" or "Damage" with conditions on the blow, or null.</summary>
    static string? BlowItem(World w, string item)
    {
        var bar = item.Split('|', 2);
        string? head = new[] { AttackItem, DamageItem, PenetrationItem, SpellDcItem, CritConfirmItem, CritDamageItem, AcItem }.FirstOrDefault(n => n.Equals(bar[0].Trim(), StringComparison.OrdinalIgnoreCase));
        if (head == null) return null;
        if (head == SpellDcItem)
        {
            if (bar.Length == 1 || bar[1].Trim().Length == 0) return head;
            var named = new List<string>();
            foreach (var raw in bar[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                // request 777: conditions on the creature saving against it, and spells that deal no damage
                if (TargetCondition(w, raw) is { } on) { named.Add(on); continue; }
                if (!raw.StartsWith(DescriptorPrefix, StringComparison.OrdinalIgnoreCase)
                    || DescriptorBits.FirstOrDefault(d => d.Name.Equals(raw[DescriptorPrefix.Length..], StringComparison.OrdinalIgnoreCase)).Name is not { } nm) return null;
                named.Add(DescriptorPrefix + nm);
            }
            return named.Count is 0 or > MaxConditions ? null : head + "|" + string.Join(',', named);
        }
        bool targetOnly = head is PenetrationItem or AcItem;   // request 729: an "AC|…" item's conditions are on the attacker
        if (bar.Length == 1 || bar[1].Trim().Length == 0) return head;
        var all = new List<string>();
        foreach (var raw in bar[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = raw.Split(':', 2);
            if (p.Length == 1 && BlowConditions.FirstOrDefault(n => n.Equals(raw, StringComparison.OrdinalIgnoreCase)) is { } flag)
            {
                if (targetOnly && OnlyBlows.Contains(flag)) return null;
                all.Add(flag);
            }
            else if (head == PenetrationItem && p.Length == 2 && p[0].Equals("Element", StringComparison.OrdinalIgnoreCase)
                && Elements.FirstOrDefault(n => n.Equals(p[1], StringComparison.OrdinalIgnoreCase)) is { } element) all.Add($"Element:{element}");
            else if (head == DamageItem && p.Length == 2 && p[0].Equals("As", StringComparison.OrdinalIgnoreCase)
                && DamageTypes.FirstOrDefault(n => n.Name.Equals(p[1], StringComparison.OrdinalIgnoreCase)).Name is { } typed) all.Add(AsPrefix + typed);
            else if (head == DamageItem && p.Length == 2 && p[0].Equals("Dice", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out int faces) && Array.IndexOf(DiceFaces, faces) >= 0) all.Add(DicePrefix + faces);
            else if (p.Length == 2 && p[0].Equals("Type", StringComparison.OrdinalIgnoreCase) && p[1].Length > 0 && p[1].All(char.IsAsciiLetter)) all.Add($"Type:{p[1]}");
            else if (p.Length == 2 && p[0].Equals("Race", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out int race) && race < w.Resources.TwoDA("racialtypes").RowCount) all.Add($"Race:{race}");
            else if (p.Length == 2 && p[0].Equals("Org", StringComparison.OrdinalIgnoreCase) && p[1].Length > 0 && p[1].All(char.IsAsciiLetterOrDigit)) all.Add($"Org:{p[1]}");   // request 614
            else if (p.Length == 2 && p[0].Equals("Subtype", StringComparison.OrdinalIgnoreCase) && p[1].Length > 0 && !p[1].Any(ch => ch is ',' or '|' or '\t' or '\n')) all.Add($"Subtype:{p[1]}");
            else if (p.Length == 2 && p[0].Equals("Align", StringComparison.OrdinalIgnoreCase)
                && new[] { "Good", "Evil", "Lawful", "Chaotic" }.FirstOrDefault(n => n.Equals(p[1], StringComparison.OrdinalIgnoreCase)) is { } align) all.Add($"Align:{align}");
            else return null;
        }
        // Dice only makes sense for damage of a named type: the value is how many dice of that size.
        if (all.Any(c => c.StartsWith(DicePrefix, StringComparison.Ordinal)) && !all.Any(c => c.StartsWith(AsPrefix, StringComparison.Ordinal))) return null;
        return all.Count > MaxConditions ? null : head + "|" + string.Join(',', all);
    }

    /// <summary>Request 606: whether a blow meets a comma list of blow conditions ("Unarmed,Align:Evil", "VsAttacker"; the words of an "Attack|" item and "VsAttacker").</summary>
    public static bool BlowMeets(World w, string conditions, Combat.AttackContext a) => Fits(w, "x|" + conditions, a.Attacker, a.Target as Creature, a);

    /// <summary>Whether a blow meets the conditions of an "Attack|…" or "Damage|…" item.</summary>
    static bool BlowFits(World w, string item, Combat.AttackContext a) => Fits(w, item, a.Attacker, a.Target as Creature, a);

    /// <summary>Whether the conditions after the '|' of an item hold; <paramref name="a"/> is null for one that is not about a blow ("Penetration").</summary>
    static bool Fits(World w, string item, Creature attacker, Creature? t, Combat.AttackContext? a)
    {
        int bar = item.IndexOf('|');
        if (bar < 0) return true;
        foreach (var cond in item[(bar + 1)..].Split(','))
        {
            var p = cond.Split(':', 2);
            bool natural = a != null && (a.CreatureWeapon || Combat.NaturalWeapons.CountsAs(a.Weapon));
            bool met = p[0] switch
            {
                "As" => true,                                                  // the damage type is no condition, only how it is dealt
                "Dice" => true,                                                // nor is the die: the value counts dice of that many faces (request 626)
                "Melee" => a != null && !a.Ranged,
                "Ranged" => a != null && a.Ranged,
                "Natural" => natural,
                "Unarmed" => a != null && a.Unarmed,
                "Weapon" => a?.Weapon != null && !natural,
                "Incorporeal" => t != null && Combat.ForkIncorporeal.Is(w, t),
                "VsHurt" => t != null && t.CurrentHitPoints < t.MaxHitPoints,
                "VsAttackerOfAlly" => t != null && AttacksAllyOf(w, attacker, t),
                "VsAttacker" => t != null && AttackedMeRecently(w, attacker, t),   // 606: the foe struck at me within the last round (Riposte)
                "Type" => t != null && CreatureRules.CreatureType(w, t).Equals(p[1], StringComparison.OrdinalIgnoreCase),
                "Charge" => w.System<Combat.CombatSystem>().Charged(a.Attacker),   // request 416 (5): the attacker charged this round
                "Favored" => t != null && w.System<Combat.CombatSystem>().FavoredAgainst(attacker, t) > 0,   // request 630
                "Within30" => a != null && a.Distance <= 9.15f,
                "Higher" => a != null && Combat.ForkMountSystem.IsHigher(w, a),   // request 777 item 6
                "LowerHD" => t != null && ForkMonsterClass.HitDice(w, t) < ForkMonsterClass.HitDice(w, attacker),   // request 675
                "Race" => t != null && int.TryParse(p[1], out int race) && t.CountsAsRace(race),
                "Subtype" => t != null && ForkRaceGaps.HasSubtype(w, t, p[1]),
                "Org" => t != null && ForkOrganizations.Belongs(w, t, p[1]),   // request 614 (rival organisation)
                "Align" => t != null && Combat.CombatSystem.OfAlignment(t, p[1] switch
                {
                    "Good" => NwRules.AlignGood, "Evil" => NwRules.AlignEvil, "Lawful" => NwRules.AlignLawful, _ => NwRules.AlignChaotic,
                }),
                _ => false,
            };
            if (!met) return false;
        }
        return true;
    }

    /// <summary>A weapon in each hand, both light for the wielder (PHB p.113: smaller than the wielder), a double weapon not counting.</summary>
    static bool FightsWithTwoLight(World w, Creature c)
    {
        if (w.System<Combat.CombatSystem>().Rules is not Combat.CreatureCombatRules rules) return false;
        var (main, off, _) = rules.Weapons(c);
        return main != null && off != null && main != off && rules.Stats(main).Size < c.WieldSize && rules.Stats(off).Size < c.WieldSize;
    }

    static bool AttackedMeRecently(World w, Creature me, Creature foe)
    {
        var combat = w.System<Combat.CombatSystem>();
        return combat.SwingTargetOf(foe) == me.Id || (combat.TryState(foe)?.Target ?? GameObject.InvalidId) == me.Id || combat.AttackedRecently(foe).Contains(me.Id);
    }

    /// <summary>Request 396: the creature is attacking someone other than <paramref name="me"/> who is a friend of mine (its last swing or the order it has, or anyone it swung at within the last round).</summary>
    static bool AttacksAllyOf(World w, Creature me, Creature foe)
    {
        var combat = w.System<Combat.CombatSystem>();
        foreach (uint id in new[] { combat.SwingTargetOf(foe), combat.TryState(foe)?.Target ?? GameObject.InvalidId }.Concat(combat.AttackedRecently(foe)))
            if (id != GameObject.InvalidId && id != me.Id && w.Get(id) is Creature victim && !victim.IsDestroyed && w.Factions.IsFriendOf(me, victim)) return true;
        return false;
    }

    /// <summary>The proper spelling of conditions ("Feat:row", "Class:row" or "Class:row:levels"), or null when one is bad.</summary>
    static string? Conditions(World w, IEnumerable<string> parts)
    {
        var all = new List<string>();
        foreach (var part in parts)
        {
            if (part.Equals(FocusCondition, StringComparison.OrdinalIgnoreCase)) { if (all.Count >= MaxConditions) return null; all.Add(FocusCondition); continue; }
            if (part.Equals(TwoLightCondition, StringComparison.OrdinalIgnoreCase)) { if (all.Count >= MaxConditions) return null; all.Add(TwoLightCondition); continue; }
            if (part.Equals(RageCondition, StringComparison.OrdinalIgnoreCase) || part.Equals("Mounted", StringComparison.OrdinalIgnoreCase))
            {
                if (all.Count >= MaxConditions) return null;
                all.Add(part.Equals(RageCondition, StringComparison.OrdinalIgnoreCase) ? RageCondition : "Mounted");
                continue;
            }
            var p = part.Split(':');
            if (p.Length == 3 && p[0].Equals("Until", StringComparison.OrdinalIgnoreCase) && p[1].Equals("NextTurn", StringComparison.OrdinalIgnoreCase))
            {
                if (all.Count >= MaxConditions || !uint.TryParse(p[2], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint id)
                    || w.Get(id) is not Creature giver) return null;
                // turn-based: until its next turn begins; real time: its round is six seconds
                long ms = (long)(w.Time * 1000) + (w.System<Combat.ForkTurnBased>().InEncounter(giver) ? 3_600_000 : 6000);
                all.Add($"{TurnCondition}:{id}:{Round(giver)}:{ms}");
                continue;
            }
            if (p.Length == 3 && p[0].Equals(HpBelowCondition, StringComparison.OrdinalIgnoreCase))   // request 607
            {
                if (all.Count >= MaxConditions || !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out int row) || row >= w.Resources.TwoDA("classes").RowCount
                    || !int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out int each) || each <= 0) return null;
                all.Add($"{HpBelowCondition}:{row}:{each}");
                continue;
            }
            if (p.Length == 2 && p[0].Equals(TerrainCondition, StringComparison.OrdinalIgnoreCase))   // request 614
            {
                if (all.Count >= MaxConditions || !Enum.TryParse<Terrain>(p[1], ignoreCase: true, out var land) || !Enum.IsDefined(land) || int.TryParse(p[1], out _)) return null;
                all.Add($"{TerrainCondition}:{land}");
                continue;
            }
            var numbers = new int[p.Length];
            for (int i = 1; i < p.Length; i++)
                if (!int.TryParse(p[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i])) return null;
            bool feat = p[0].Equals("Feat", StringComparison.OrdinalIgnoreCase), cls = p[0].Equals("Class", StringComparison.OrdinalIgnoreCase);
            if (!(feat && p.Length == 2 || cls && p.Length is 2 or 3) || all.Count >= MaxConditions) return null;
            if (numbers[1] >= w.Resources.TwoDA(feat ? "feat" : "classes").RowCount) return null;
            all.Add(feat ? $"Feat:{numbers[1]}" : $"Class:{numbers[1]}:{(p.Length == 3 ? Math.Max(1, numbers[2]) : 1)}");
        }
        return string.Join(';', all);
    }

    /// <summary>Whether the creature meets a bonus's conditions now.</summary>
    static bool Counts(World w, Creature c, Bonus b)
    {
        if (b.While.Length == 0) return true;
        foreach (var condition in b.While.Split(';'))
        {
            var p = condition.Split(':');
            int Number(int i) => p.Length > i && int.TryParse(p[i], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : -1;
            bool met = p[0] switch
            {
                "Focus" => PsionicFocus.Has(c),
                "Rage" => ForkRage.Raging(c),
                TwoLightCondition => FightsWithTwoLight(w, c),   // request 606 (blade shield)
                // request 607 (berserker strength): below so many hit points for each level of that class
                HpBelowCondition => Number(1) >= 0 && Number(2) > 0 && CreatureRules.ClassLevel(c, Number(1)) is > 0 and var levels && c.CurrentHitPoints < Number(2) * levels,
                "Turn" => p.Length == 4 && uint.TryParse(p[1], out uint giverId) && int.TryParse(p[2], out int round) && long.TryParse(p[3], out long until)
                    && w.Time * 1000 < until && (w.Get(giverId) is not Creature giver || Round(giver) == round),
                "Mounted" => w.System<Combat.ForkMountSystem>().MountOf(c) is { } mount && mount != c,   // request 416 (5)
                "Feat" => Number(1) >= 0 && CreatureRules.OwnsFeat(w, c, Number(1)),   // no script events from here
                "Class" => Number(2) > 0 && CreatureRules.ClassLevel(c, Number(1)) >= Number(2),
                "Wield" => p.Length > 1 && c.Equipment.GetValueOrDefault(EquipSlot.RightHand) is { } held
                    && p[1].Split(',').Any(x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out int row) && row == held.BaseItem),
                // request 614 (favoured environment): standing on that kind of land (OW_TERRAIN / fork_terrain)
                TerrainCondition => p.Length == 2 && c.Area is { } area && ForkTerrain.Of(w, area, c.Position).ToString() == p[1],
                _ => false,                                       // one this engine doesn't know
            };
            if (!met) return false;
        }
        return true;
    }

    /// <summary>Whether a creature meets a fork_rage Trigger text (empty / "****" = always); the rage itself is not checked here.</summary>
    internal static bool MeetsTrigger(World w, Creature c, string trigger) =>
        trigger.Trim() is { Length: > 0 } t && t != "****" ? Counts(w, c, new Bonus("", "", "", 0, Lasts.Keep, t)) : true;

    /// <summary>
    /// Request 416 (5): whether the creature meets a condition written as fork_feat_grant's Cond is ("Feat:row;Class:row:levels;Focus;Rage;Mounted;Wield:row"),
    /// for other tables that want the same conditions (fork_feat_skill's Cond). "" and "****" always hold.
    /// </summary>
    public static bool Holds(World w, Creature c, string condition)
    {
        condition = condition.Trim();
        return condition is "" or "****" || Counts(w, c, new Bonus("", "", "", 0, Lasts.Keep, condition));
    }

    /// <summary>Gives a bonus (or penalty), replacing what the source gave to the same item; 0 takes it back.</summary>
    public static Result Grant(World w, Creature c, string source, string item, string type, int value, string lasts)
    {
        if (source.Length is 0 or > MaxSourceLength || source.EndsWith('/') || source.Any(char.IsControl)) return Result.BadSource;
        if (ItemName(w, item) is not { } name) return NamesMissingSkill(w, item) ? Result.NoSkill : Result.BadItem;
        if (Types.FirstOrDefault(t => t.Equals(type, StringComparison.OrdinalIgnoreCase)) is not { } kind) return Result.BadType;
        var parts = lasts.Split(';');
        if (!Enum.GetNames<Lasts>().Contains(parts[0], StringComparer.OrdinalIgnoreCase)) return Result.BadDuration;
        if (Conditions(w, parts.Skip(1)) is not { } conditions) return Result.BadDuration;
        // A script that is told no uses its old way: what it gave before mustn't come back with the rules.
        bool on = Tabletop(w);
        var all = Own(c);
        var old = all.FirstOrDefault(b => b.Source == source && b.Item == name);
        var now = on && value != 0 ? new Bonus(source, name, kind, value, Enum.Parse<Lasts>(parts[0], ignoreCase: true), conditions) : null;
        if (!Equals(old, now))
        {
            var next = all.Where(b => b != old).ToList();
            if (now != null) next.Add(now);
            Store(w, c, next);
        }
        return on ? Result.Done : Result.NotApplicable;
    }

    /// <summary>Makes the sources that begin with <paramref name="prefix"/> give exactly these (a source gives one item).</summary>
    internal static void Replace(World w, Creature c, string prefix, List<(string Source, string Item, string Type, int Value)> want)
    {
        foreach (var gone in Own(c).Select(b => b.Source).Where(s => s.StartsWith(prefix, StringComparison.Ordinal) && !want.Any(x => x.Source == s && x.Value != 0)).Distinct().ToList())
            Revoke(w, c, gone);
        foreach (var (source, item, type, value) in want)
            if (value != 0) Grant(w, c, source, item, type, value, nameof(Lasts.Keep));
    }

    /// <summary>Takes back all a source gave; "name/" stands for every source that begins so. False when there was nothing.</summary>
    public static bool Revoke(World w, Creature c, string source)
    {
        var left = Own(c).Where(b => !(source.EndsWith('/') ? b.Source.StartsWith(source, StringComparison.Ordinal) : b.Source == source)).ToList();
        if (left.Count == Own(c).Count) return false;
        Store(w, c, left);
        return true;
    }

    /// <summary>The creature rested.</summary>
    public static void Rested(World w, Creature c)
    {
        if (Own(c) is { Count: > 0 } all && all.Any(b => b.Lasts == Lasts.Rest)) Store(w, c, all.Where(b => b.Lasts != Lasts.Rest).ToList());
    }

    /// <summary>What the bonuses to one thing come to (an item name, or null for one that isn't known).</summary>
    public static int? Total(World w, Creature c, string item)
    {
        if (ItemName(w, item) is not { } name) return null;
        return Sum(w, c, name,
            name.StartsWith(SkillPrefix, StringComparison.Ordinal) ? AllSkills : Array.IndexOf(Saves, name) > 0 ? Saves[0]
            : Array.IndexOf(Checks, name) >= 0 ? AllChecks : null);
    }

    public static int ToSave(World w, Creature c, int save, Func<string, int>? have = null) => HasAny(w, c) && save is >= 1 and <= 3 ? Sum(w, c, Saves[save], Saves[0], have: have) : 0;

    public static int ToSkill(World w, Creature c, int skill, Func<string, int>? have = null) =>
        HasAny(w, c) ? Sum(w, c, SkillPrefix + skill.ToString(CultureInfo.InvariantCulture), AllSkills, have: have) : 0;

    /// <summary>What is granted to a check of one ability (0 Strength … 5 Charisma), "Check:All" included.</summary>
    public static int ToCheck(World w, Creature c, int ability) =>
        HasAny(w, c) && ability is >= 0 and <= 5 ? Sum(w, c, Checks[ability], AllChecks) : 0;

    public static int ToAbility(World w, Creature c, int ability, Func<string, int>? have = null)
    {
        if (!HasAny(w, c)) return 0;
        int worn = 0;
        if (Of(w, c).Any(b => b.Item == Abilities[ability] && b.Type == Enhancement && b.Value > 0))
            foreach (var (_, slot, p) in CreatureRules.EquippedProperties(c))
                if (slot != EquipSlot.CreatureArmour && p.Type == NwRules.IpAbilityBonus && p.SubType == ability) worn += CreatureRules.PropertyValue(w, p);
        return Sum(w, c, Abilities[ability], null, worn, have);
    }

    /// <summary>
    /// The "AC" items' total (request 345), which armour class adds as a deflection bonus. An "AC|Subtype:Cold,Align:Evil" item counts
    /// only against an attacker (<paramref name="versus"/>) that meets its conditions (request 729).
    /// </summary>
    public static int ToArmorClass(World w, Creature c, Func<string, int>? have = null, GameObject? versus = null) => HasAny(w, c)
        ? SumWhere(w, c, i => i == AcItem || versus is Creature foe && i.StartsWith(AcItem + "|", StringComparison.Ordinal) && Fits(w, i, c, foe, null), have: have) : 0;

    public static int ToInitiative(World w, Creature c) => HasAny(w, c) ? Sum(w, c, InitiativeItem, null) : 0;

    /// <summary>The "Speed" items' total in feet; movement counts it as that part of a 30-foot move more.</summary>
    public static int ToSpeed(World w, Creature c, Func<string, int>? have = null) => HasAny(w, c) ? Sum(w, c, SpeedItem, null, have: have) : 0;

    /// <summary>Some item grants use of the skill as if trained (request 345).</summary>
    public static bool Trained(World w, Creature c, int skill) =>
        HasAny(w, c) && SumWhere(w, c, i => i == TrainedPrefix + skill.ToString(CultureInfo.InvariantCulture)) > 0;

    /// <summary>What is granted to this attack's roll (request 335): the "Attack" items whose conditions the blow meets.</summary>
    public static int ToAttack(World w, Creature c, Combat.AttackContext a, Func<string, int>? have = null) =>
        HasAny(w, c) ? SumWhere(w, c, i => (i == AttackItem || i.StartsWith(AttackItem + "|", StringComparison.Ordinal)) && BlowFits(w, i, a), have: have) : 0;

    /// <summary>Request 630: what is granted to one of the plain items of <see cref="FeatHookItems"/>.</summary>
    public static int Extra(World w, Creature c, string item) => HasAny(w, c) ? Sum(w, c, item, null) : 0;

    /// <summary>Request 630: what is granted to a "CritConfirm" or "CritDamage" item whose conditions the blow meets.</summary>
    public static int ToBlow(World w, string head, Combat.AttackContext a) =>
        HasAny(w, a.Attacker) ? SumWhere(w, a.Attacker, i => (i == head || i.StartsWith(head + "|", StringComparison.Ordinal)) && BlowFits(w, i, a)) : 0;

    /// <summary>What is granted to this attack's damage (request 335), once for each damage roll.</summary>
    public static int ToDamage(World w, Creature c, Combat.AttackContext a) =>
        HasAny(w, c) ? SumWhere(w, c, i => (i == DamageItem || i.StartsWith(DamageItem + "|", StringComparison.Ordinal)) && !i.Contains(AsPrefix) && BlowFits(w, i, a)) : 0;

    /// <summary>Request 451: the "Damage|…,As:Type" items the blow meets, by damage type (NWN's DAMAGE_TYPE_* bit), each as the best of its kind does.</summary>
    public static IEnumerable<(int Type, int Amount)> TypedDamage(World w, Creature c, Combat.AttackContext a, Combat.IDice? dice = null)
    {
        if (!HasAny(w, c)) yield break;
        foreach (var (name, type) in DamageTypes)
        {
            string tag = AsPrefix + name;
            int amount = SumWhere(w, c, i => i.StartsWith(DamageItem + "|", StringComparison.Ordinal) && i.Split('|')[1].Split(',') is var conds && conds.Contains(tag)
                && !conds.Any(x => x.StartsWith(DicePrefix, StringComparison.Ordinal)) && BlowFits(w, i, a));
            // Request 626: "Damage|Natural,As:Fire,Dice:4" with the value 2 is 2d4 fire on each blow that meets the conditions (rolled when the blow lands).
            if (dice != null)
                foreach (int faces in DiceFaces)
                {
                    string diceTag = DicePrefix + faces;
                    int count = SumWhere(w, c, i => i.StartsWith(DamageItem + "|", StringComparison.Ordinal) && i.Split('|')[1].Split(',') is var conds && conds.Contains(tag)
                        && conds.Contains(diceTag) && BlowFits(w, i, a));
                    if (count > 0) amount += Combat.DiceExtensions.Roll(dice, Math.Min(count, MaxDice), faces);
                }
            if (amount != 0) yield return (type, amount);
        }
    }

    /// <summary>The dice a "Dice:N" condition may name, and the most dice one grant gives (request 626).</summary>
    static readonly int[] DiceFaces = { 2, 3, 4, 6, 8, 10, 12, 20, 100 };
    const string DicePrefix = "Dice:";
    const int MaxDice = 50;

    /// <summary>Request 451: feet a fall counts shorter (at most 0 or more).</summary>
    public static int FallReduce(World w, Creature c) => HasAny(w, c) ? Math.Max(0, Sum(w, c, FallReduceItem, null)) : 0;

    /// <summary>Request 451: a swim speed in feet the creature was granted (0 none).</summary>
    public static int SwimSpeed(World w, Creature c) => HasAny(w, c) ? Math.Max(0, Sum(w, c, SwimSpeedItem, null)) : 0;

    /// <summary>Request 451: points added to the manifesting ability for the extra power points (0 none).</summary>
    public static int PowerPointAbility(World w, Creature c) => HasAny(w, c) ? Math.Max(0, Sum(w, c, PowerPointAbilityItem, null)) : 0;

    /// <summary>What is granted to this maneuver's checks ('g' grapple, 't' trip, 'b' bull rush, 'd' disarm; request 396), making it or resisting it.</summary>
    public static int ToManeuver(World w, Creature c, char move) =>
        !HasAny(w, c) ? 0 : move switch
        {
            Combat.ForkBodyMods.Grapple => Sum(w, c, ManeuverItems[0], null),
            Combat.ForkBodyMods.Trip => Sum(w, c, ManeuverItems[1], null),
            Combat.ForkBodyMods.BullRush => Sum(w, c, ManeuverItems[2], null),
            Combat.ForkBodyMods.Disarm => Sum(w, c, ManeuverItems[3], null),
            _ => 0,
        };

    /// <summary>How many more numbers the creature's weapons threaten on (request 396), never below 0.</summary>
    public static int ToCritThreat(World w, Creature c) => HasAny(w, c) ? Math.Max(0, Sum(w, c, CritThreatItem, null)) : 0;

    /// <summary>What the creature strikes counts half its hardness (request 396).</summary>
    /// <summary>Request 628 (Arcane Mastery, CAr): the caster level checks (against spell resistance, to dispel) may be taken as 10: a "CasterLevelTake10" grant, tabletop rules only.</summary>
    public static bool CasterLevelTake10(World w, GameObject? c) => c is Creature cr && ForkRaceGaps.Tabletop(w) && HasAny(w, cr) && Sum(w, cr, CasterLevelTake10Item, null) > 0;

    public static bool HalvesHardness(World w, Creature c) => HasAny(w, c) && Sum(w, c, HardnessHalfItem, null) > 0;

    /// <summary>The hardness a blow of <paramref name="striker"/> meets: halved ("HardnessHalf"), then less its "HardnessCut" points (request 774 item 3); never below 0.</summary>
    public static int CutHardness(World w, Creature? striker, int hardness)
    {
        if (striker == null || hardness <= 0 || !HasAny(w, striker)) return hardness;
        if (Sum(w, striker, HardnessHalfItem, null) > 0) hardness /= 2;
        return Math.Max(0, hardness - Math.Max(0, Sum(w, striker, HardnessCutItem, null)));
    }

    /// <summary>
    /// Request 777 (tabletop rules): what the creature's weapon blows count as against damage reduction ("StrikeAs|Good",
    /// "StrikeAs|Adamantine", each also with ",Melee"), and <see cref="BlowTraits.IgnoresHardness"/> from "HardnessIgnore".
    /// </summary>
    public static BlowTraits StruckAs(World w, Creature c, bool ranged)
    {
        var traits = BlowTraits.None;
        if (!HasAny(w, c) || !ForkRaceGaps.Tabletop(w)) return traits;
        foreach (var name in StrikeAsNames)
            if (SumWhere(w, c, i => i == StrikeAsItem + "|" + name || !ranged && i == StrikeAsItem + "|" + name + ",Melee") > 0) traits |= Enum.Parse<BlowTraits>(name);
        if (IgnoresHardness(w, c, ranged)) traits |= BlowTraits.IgnoresHardness;
        return traits;
    }

    /// <summary>Request 777: the creature's blows meet no hardness ("HardnessIgnore", or "HardnessIgnore|Melee" for melee blows only).</summary>
    public static bool IgnoresHardness(World w, Creature? c, bool ranged) =>
        c != null && HasAny(w, c) && ForkRaceGaps.Tabletop(w) && SumWhere(w, c, i => i == HardnessIgnoreItem || !ranged && i == HardnessIgnoreItem + "|Melee") > 0;

    /// <summary>Request 777 item 8 (Vow of Peace): the Fortitude DC a manufactured weapon that strikes the creature saves against ("WeaponShatter"); 0 none.</summary>
    public static int WeaponShatterDc(World w, Creature c) => HasAny(w, c) && ForkRaceGaps.Tabletop(w) ? Math.Max(0, Sum(w, c, WeaponShatterItem, null)) : 0;

    /// <summary>On the caster level check to beat this target's spell or power resistance (request 396): the "Penetration" items whose conditions it meets.</summary>
    public static int ToPenetration(World w, Creature c, GameObject? target) =>
        HasAny(w, c) ? SumWhere(w, c, i => (i == PenetrationItem || i.StartsWith(PenetrationItem + "|", StringComparison.Ordinal)) && !i.Contains("Element:", StringComparison.Ordinal) && Fits(w, i, c, target as Creature, null)) : 0;

    /// <summary>Request 423 (elements aura): the elements the creature's blows count as having against damage reduction, from "Penetration|Element:X" items (value above 0).</summary>
    public static BlowTraits GrantedElements(World w, Creature c)
    {
        var traits = BlowTraits.None;
        if (!HasAny(w, c)) return traits;
        foreach (var element in Elements)
            if (SumWhere(w, c, i => i == PenetrationItem + "|Element:" + element) > 0) traits |= Enum.Parse<BlowTraits>(element);
        return traits;
    }

    /// <summary>Request 421: the "SpellDC" items that count for a spell with these descriptor bits (an item naming descriptors needs all of them).</summary>
    public static int ToSpellDc(World w, Creature c, int descriptors) =>
        HasAny(w, c) ? SumWhere(w, c, i =>
        {
            if (i == SpellDcItem) return true;
            if (!i.StartsWith(SpellDcItem + "|", StringComparison.Ordinal)) return false;
            foreach (var cond in i[(SpellDcItem.Length + 1)..].Split(','))
                if (DescriptorBits.FirstOrDefault(d => (DescriptorPrefix + d.Name) == cond) is not { Bit: > 0 } d || (descriptors & d.Bit) == 0) return false;
            return true;
        }) : 0;

    /// <summary>Request 455 (1): a granted "Immune:..." makes the creature immune to that kind (IMMUNITY_TYPE_*) while it counts.</summary>
    public static bool Immune(World w, Creature c, int immunity)
    {
        if (!HasOwn(c) || !Tabletop(w)) return false;
        foreach (var (name, type) in ImmunityNames)
            if (type == immunity) return SumWhere(w, c, i => i == ImmunePrefix + name) > 0;
        return false;
    }

    /// <summary>Request 421: the creature suffers none of the harm of fatigue and exhaustion (Serenity aura).</summary>
    public static bool IgnoresFatigue(World w, Creature c) => HasAny(w, c) && Sum(w, c, FatigueIgnoreItem, null) > 0;

    /// <summary>Request 421 (force aura): the creature's weapon blows ignore the 50% miss chance of incorporeal targets (value above 0; the nonmagical-weapon immunity stays).</summary>
    public static bool IgnoresIncorporealMiss(World w, Creature c) => HasAny(w, c) && Sum(w, c, IgnoreIncorporealMissItem, null) > 0;

    /// <summary>How much less of each ability damage the creature takes (request 335), never below 0.</summary>
    public static int AbilityDamageReduction(World w, Creature c) => HasAny(w, c) ? Math.Max(0, Sum(w, c, AbilityDamageItem, null)) : 0;

    /// <summary>On a check against being tripped, bull rushed or overrun (ForkBodyMods: 't', 'b', 'o'; request 335).</summary>
    public static int ToResist(World w, Creature c, char move) =>
        !HasAny(w, c) ? 0 : move switch
        {
            Combat.ForkBodyMods.Trip => Sum(w, c, Resists[0], null),
            Combat.ForkBodyMods.BullRush => Sum(w, c, Resists[1], null),
            Combat.ForkBodyMods.Overrun => Sum(w, c, Resists[2], null),
            Combat.ForkBodyMods.Grapple => Sum(w, c, Resists[3], null),   // request 740-5
            Combat.ForkBodyMods.Disarm => Sum(w, c, Resists[4], null),
            SunderMove => Sum(w, c, Resists[5], null),
            _ => 0,
        };

    /// <param name="also">A second item that counts to the same thing (all saves, all skills).</param>
    /// <param name="worn">An enhancement bonus the creature already has from items.</param>
    static int Sum(World w, Creature c, string item, string? also, int worn = 0, Func<string, int>? have = null) => SumWhere(w, c, i => i == item || i == also, worn, have);

    static int SumWhere(World w, Creature c, Func<string, bool> item, int worn = 0, Func<string, int>? have = null)
    {
        if (!HasAny(w, c) || !Tabletop(w)) return 0;
        int total = 0;
        var now = Of(w, c).Where(b => item(b.Item) && Counts(w, c, b)).ToList();
        foreach (var type in now.GroupBy(b => b.Type))
        {
            bool adds = type.Key is "dodge" or "circumstance" or "untyped";
            // one source: its best bonus and its worst penalty
            var bonuses = type.Where(b => b.Value > 0).GroupBy(b => b.Source).Select(s => s.Max(b => b.Value)).ToList();
            if (bonuses.Count > 0) total += adds ? bonuses.Sum() : type.Key == Enhancement ? Math.Max(0, bonuses.Max() - Math.Max(worn, have?.Invoke(type.Key) ?? 0)) : Math.Max(0, bonuses.Max() - (have?.Invoke(type.Key) ?? 0));
        }
        foreach (var source in now.Where(b => b.Value < 0).GroupBy(b => b.Source))
            total += source.Min(b => b.Value);
        return total;
    }
}
