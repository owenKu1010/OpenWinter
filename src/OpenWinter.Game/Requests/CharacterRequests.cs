using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>The character sheet: everything the client shows about the player's own creature.</summary>
public static class CharacterRequests
{
    static readonly string[] AbilityNames = ["STR", "DEX", "CON", "INT", "WIS", "CHA"];

    [ClientRequest("character")]
    static void Character(Request r)
    {
        // Old clients and explicit opens omit the token and always receive a sheet.
        // Polls carrying the current token never build the expensive payload.
        string version = CharacterSheetVersion.Read(r.World, r.Player);
        if (r.Str("version") == version) return;
        // An explicit open (no token): NWNX_ON_CHARACTER_SHEET_PERMITTED (a skip's result "0" refuses), then
        // NWNX_ON_CHARACTER_SHEET_OPEN.
        if (r.Element("version") == null)
        {
            var permitted = Nwnx.NwnxEvent.Begin(r.World, "NWNX_ON_CHARACTER_SHEET_PERMITTED", r.Player)?.Add("TARGET", r.Player);
            bool allowed = permitted?.Before() != true || permitted.Result != "0";
            permitted?.After();
            if (!allowed) return;
            var open = Nwnx.NwnxEvent.Begin(r.World, "NWNX_ON_CHARACTER_SHEET_OPEN", r.Player)?.Add("TARGET", r.Player);
            open?.Before();
            r.World.Output?.Notify("character-sheet", r.Player, Sheet(r.World, r.Player), r.Player);
            open?.After();
            return;
        }
        r.World.Output?.Notify("character-sheet", r.Player, Sheet(r.World, r.Player), r.Player);
    }

    [ClientRequest("journal")]
    static void Journal(Request r)
    {
        var ev = Nwnx.NwnxEvent.Begin(r.World, "NWNX_ON_JOURNAL_OPEN", r.Player);
        ev?.Before();
        r.World.System<Players.JournalService>().SendAll(r.Player);
        ev?.After();
    }

    /// <summary>Builds the "character-sheet" payload from the creature rules.</summary>
    public static object Sheet(World w, Creature c)
    {
        var res = w.Resources;
        string Tlk(string table, int row, string column) =>
            res.TwoDA(table).GetInt(row, column, -1) is var strref and >= 0 ? res.TlkString(unchecked((uint)strref)) : "";
        var ac = CreatureRules.ArmorClass(w, c);
        int level = c.TotalLevel;
        var skillTable = res.TwoDA("skills");
        var featTable = res.TwoDA("feat");
        var metaFeats = FeatKinds.MetaFeats(w);
        var featClass = FeatKinds.ClassOf(w);
        var enc = res.TwoDA("encumbrance");
        int str = Math.Clamp(CreatureRules.AbilityScore(w, c, NwRules.AbilityStr), 0, Math.Max(0, enc.RowCount - 1));
        // 本轮每一击的命中加值：主手一条链、副手一条链（顺序与真正出招一致）
        var (attackSeq, attackSeqOff) = w.System<Combat.CombatSystem>().Rules is CreatureCombatRules combatRules
            ? AttackSequence(w, c, combatRules)
            : (Array.Empty<int>(), Array.Empty<int>());
        return new
        {
            creature = c.Id,
            version = CharacterSheetVersion.Read(w, c),
            name = c.Name.Resolve(res.Talk),
            portrait = Portraits.Display(w, c),
            race = c.Subrace.Length > 0 ? c.Subrace : Tlk("racialtypes", c.Race, "Name"),
            baseRace = Tlk("racialtypes", c.Race, "Name"),
            subrace = c.Subrace,
            gender = c.Gender == 1 ? "Female" : "Male",
            deity = c.Deity,
            age = c.Age,
            ageStage = Rules.ForkAging.Applies(w, c) ? Rules.ForkAging.Stage(w, c) : -1,   // 0 adult, 1 middle age, 2 old, 3 venerable; -1 where age counts for nothing
            description = c.Description,
            alignment = Alignment(c),
            lawChaos = c.LawfulChaotic,
            goodEvil = c.GoodEvil,
            level,
            xp = c.Experience,
            // XP the current level started at, so the bar can show progress through this level.
            xpLevel = CreatureRules.XPForLevel(w, level),
            xpNext = level < CreatureRules.MaxLevel ? CreatureRules.XPForLevel(w, level + 1) : -1,   // -1: the highest level
            classes = c.Classes.Select(cl => new { id = cl.Class, name = Tlk("classes", cl.Class, "Name"), level = cl.Level, icon = res.TwoDA("classes").Get(cl.Class, "Icon").ToLowerInvariant() }).ToArray(),
            abilities = Enumerable.Range(0, 6).Select(i => new
            {
                name = AbilityNames[i],
                @base = CreatureRules.AbilityScore(w, c, i, baseOnly: true),
                plain = CreatureRules.AbilityScore(w, c, i, baseOnly: true) + CreatureRules.SkinAbility(w, c, i) + Rules.ForkTemplates.AbilityBonus(w, c, i),   // what shows white (the skin, and the templates)
                score = CreatureRules.AbilityScore(w, c, i),
                mod = CreatureRules.AbilityModifier(w, c, i),
                damage = Rules.ForkAbilityRecovery.Points(c, i, drain: false),   // request 772
                drain = Rules.ForkAbilityRecovery.Points(c, i, drain: true),
            }).ToArray(),
            grapple = w.System<Combat.CombatSystem>().GrappleBonus(c),
            // request 772 (3, 6, 7): languages (null under classic rules), the level history, what has a number of uses a day
            languages = CharacterSheetMore.Languages(w, c),
            languagePicks = CharacterSheetMore.LanguagePicks(w, c),
            levels = CharacterSheetMore.Levels(w, c),
            favoredClass = CharacterSheetMore.FavoredClass(w, c),
            xpPenalty = (int)Math.Round((1m - CreatureRules.MulticlassXPFactor(w, c)) * 100),
            levelAdjustment = Rules.ForkTemplates.TotalLA(w, c),
            ecl = level + Rules.ForkTemplates.TotalLA(w, c),
            resources = CharacterSheetMore.Resources(w, c),
            conditions = Rules.ForkConditionList.Of(w, c).Select(x => new { key = x.Key, name = x.Name, value = x.Value, seconds = x.Seconds, source = x.Source, spell = x.Spell }).ToArray(),
            hp = c.CurrentHitPoints,
            maxHp = CreatureRules.MaxHitPoints(w, c),
            tempHp = CreatureRules.TemporaryHitPoints(c),
            ac = ac.Total,
            acParts = new
            {
                armour = ac.Armour + ac.ArmourEnchant, shield = ac.Shield + ac.ShieldEnchant, dex = ac.Dex, size = ac.Size,
                natural = ac.Natural, deflection = ac.Deflection, dodge = ac.Dodge, penalty = ac.Penalty,
            },
            bab = CreatureRules.BaseAttackBonus(w, c),
            // 每轮实际挥击次数：BAB 迭代 + 急速/额外攻击 + 副手（和一轮真正打出去的次数一致）
            attacks = w.System<Combat.CombatSystem>().Rules.PlanRound(c).Count,
            // 每一击的实际命中加值（主手，顺序与出招一致；面板直接显示这个，别再自己按 -5 推算）
            attackSequence = attackSeq,
            // 副手那条链（没有副手时为空）
            attackSequenceOff = attackSeqOff,
            saves = new
            {
                fortitude = CreatureRules.SavingThrow(w, c, 1),
                reflex = CreatureRules.SavingThrow(w, c, 2),
                will = CreatureRules.SavingThrow(w, c, 3),
            },
            // Class base saves, for the breakdown (total = base + ability + everything else).
            baseSaves = new
            {
                fortitude = CreatureRules.BaseSave(w, c, 1),
                reflex = CreatureRules.BaseSave(w, c, 2),
                will = CreatureRules.BaseSave(w, c, 3),
            },
            spellResistance = CreatureRules.SpellResistance(w, c),
            powerResistance = Rules.ForkPowerResistance.Value(w, c),
            protections = ForkSheetProtections.Of(w, c),
            casting = ForkSheetCasting.Of(w, c),   // 772 (5)
            arcaneFailure = CreatureRules.ArcaneSpellFailure(w, c),
            armourCheckPenalty = CreatureRules.ArmourCheckPenalty(w, c),
            weight = CreatureRules.CarriedWeight(w, c),
            // Carrying capacity in tenths of a pound (encumbrance.2da by Strength).
            carryNormal = enc.GetInt(str, "Normal", 0) + ForkPartyCarry.Extra(w, c).Normal,
            carryHeavy = enc.GetInt(str, "Heavy", 0) + ForkPartyCarry.Extra(w, c).Heavy,
            // The weapons' attack bonus, damage range and critical (the classic character record's combat summary).
            weapons = Weapons(w, c),
            walkSpeed = c.WalkRate,
            runSpeed = c.RunRate,
            skills = Enumerable.Range(0, skillTable.RowCount)
                .Where(s => skillTable.Get(s, "Label").Length > 0 && !skillTable.Get(s, "Name").StartsWith("****") && CreatureRules.HasSkill(w, c, s))
                .Select(s => new
                {
                    id = s,
                    name = Tlk("skills", s, "Name"),
                    ranks = c.Skills.Length > s ? c.Skills[s] : 0,
                    total = CreatureRules.SkillRank(w, c, s),
                    icon = skillTable.Get(s, "Icon").ToLowerInvariant(),
                    ability = skillTable.Get(s, "KeyAbility").ToUpperInvariant(),
                    armourCheck = skillTable.GetInt(s, "ArmorCheckPenalty") != 0,
                    untrained = skillTable.GetInt(s, "Untrained", 1) != 0,
                    description = Tlk("skills", s, "Description"),
                })
                // Placeholder rows ("{Not Used}") are hidden, as the original sheet does.
                .Where(s => s.name.Length > 0 && !s.name.StartsWith('{')).OrderBy(s => s.name).ToArray(),
            feats = CreatureRules.AllFeats(w, c).Distinct()
                .Select(f => new
                {
                    id = f,
                    name = Tlk("feat", f, "FEAT"),
                    icon = featTable.Get(f, "ICON").ToLowerInvariant(),
                    // feat.2da TOOLSCATEGORIES: 1 combat, 2 active combat, 3 defensive, 4 magical, 5 class/racial, 6 other.
                    category = featTable.GetInt(f, "TOOLSCATEGORIES", 6),
                    description = Tlk("feat", f, "DESCRIPTION"),
                    // Feats of one kind (Weapon Focus, Improved Critical...) fold into one entry; weapon ones by the weapon's
                    // proficiency (Simple, Martial, Exotic).
                    master = featTable.GetInt(f, "MASTERFEAT", -1),
                    masterName = FeatFamilies.MasterName(w, featTable.GetInt(f, "MASTERFEAT", -1)),
                    tier = FeatFamilies.Tier(w, f),
                    // The finer kind the level-up list folds by (metamagic, divine, "class:N"...), and the class's name for "class:N".
                    kind = FeatKinds.Of(w, f, Tlk("feat", f, "FEAT"), metaFeats, featClass),
                })
                .Select(f => new
                {
                    f.id, f.name, f.icon, f.category, f.description, f.master, f.masterName, f.tier, f.kind,
                    kindName = f.kind.StartsWith("class:", StringComparison.Ordinal) && int.TryParse(f.kind[6..], out int cls) ? Tlk("classes", cls, "Name") : "",
                })
                .Where(f => f.name.Length > 0).OrderBy(f => f.name).ToArray(),
        };
    }

    /// <summary>Main and off-hand weapon summaries (name, attack bonus, damage range, critical); null where there is none.</summary>
    /// <summary>
    /// 本轮主手与副手的命中加值序列（顺序与出招一致）。
    /// 额外攻击（急速 / EffectModifyAttacks / 寿之门徒）落在最高 BAB，
    /// 疾风连击这类「全程 -2」由 <see cref="CreatureCombatRules.AttackBonus"/> 自己带进来。
    /// </summary>
    static (int[] Main, int[] Off) AttackSequence(World w, Creature c, CreatureCombatRules rules)
    {
        try
        {
            var main = new List<int>();
            var off = new List<int>();
            foreach (var planned in rules.PlanRound(c))
            {
                var st = rules.Stats(planned.Weapon);
                var a = new AttackContext
                {
                    World = w, Attacker = c, Target = c, Dice = new FixedDice(false),
                    Weapon = planned.Weapon, Ranged = st.Ranged, Thrown = st.Thrown, CreatureWeapon = st.Creature,
                    Penalty = planned.Penalty, OffHand = planned.OffHand,
                };
                (planned.OffHand ? off : main).Add(rules.AttackBonus(a));
            }
            return (main.ToArray(), off.ToArray());
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return (Array.Empty<int>(), Array.Empty<int>());
        }
    }

    static object Weapons(World w, Creature c)
    {
        try
        {
            if (w.System<CombatSystem>().Rules is not CreatureCombatRules rules) return new { };
            var (_, off, _) = rules.Weapons(c);
            var main = NaturalWeapons.Single(w, rules, c);
            object Summary(Item? weapon, bool offHand, int penalty = 0, bool secondary = false)
            {
                // A context against nobody in particular (no situation: flanking, unseen ...), as the sheet shows it.
                var s = ForkWeaponEnds.Of(w, rules.Stats(weapon), c.WieldSize, offHand);
                AttackContext Context(bool highRolls) => new()
                {
                    World = w, Attacker = c, Target = c, Dice = new FixedDice(highRolls), Weapon = weapon, OffHand = offHand,
                    Ranged = s.Ranged, Thrown = s.Thrown, CreatureWeapon = s.Creature, Penalty = penalty, Secondary = secondary,
                };
                var low = Context(false);
                var high = Context(true);
                var (threat, mult) = rules.Critical(low);
                // The original's sheet (visual scene rulesfollowpc): "Damage: 1-6 + 3 (Critical: 20 / x2)" - the weapon's
                // dice, then what is added to them (Strength and the like) - and a line for each damage property of the
                // weapon, "+1d10 Fire Damage", "+5 Bludgeoning Damage", in its damage type's colour.
                var roll = rules.Damage(low, false);
                int baseType = rules.PhysicalType(low, s);
                var source = rules.DamageSource(low);
                int diceLow = rules.WeaponDice(low, s), diceHigh = rules.WeaponDice(high, s);
                var (diceCount, diceFaces) = rules.WeaponDiceOf(low, s);
                // The enhancement bonus has a line of its own in the weapon's damage type ("+5 Bludgeoning Damage" for
                // the Rakshasa's +5 staff), and the Strength part reads as the plain modifier ("+ 3" at Strength 17,
                // also on that two-handed staff).
                int enhancement = s.Ranged && !s.Thrown ? 0 : Math.Max(0, rules.Enhancement(low));
                int strength = rules.StrengthDamage(low, s), strMod = CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr);
                int flat = roll.ByType.GetValueOrDefault(baseType) - rules.ItemDamageBonuses(source, low, baseType).GetValueOrDefault(baseType)
                    - diceLow - enhancement - (strength > strMod && strMod > 0 ? strength - strMod : 0);
                // A hit deals at least 1, which hides a Strength penalty in the low roll: the original reads "1-3 - 4" for
                // the bat familiar's Strength 3 (level-up's familiar step). Take it from the high roll, or
                // from Strength when that is held at 1 too.
                if (roll.Total <= 1 && strength < 0)
                {
                    var hi = rules.Damage(high, false);
                    flat = hi.Total > 1
                        ? hi.ByType.GetValueOrDefault(baseType) - rules.ItemDamageBonuses(source, high, baseType).GetValueOrDefault(baseType) - diceHigh - enhancement
                        : Math.Min(flat, strength);
                }
                return new
                {
                    name = weapon?.Name.Resolve(w.Resources.Talk) ?? "",
                    attack = rules.AttackBonus(low),
                    min = roll.Total,
                    max = rules.Damage(high, false).Total,
                    diceMin = diceLow,
                    diceMax = diceHigh,
                    flat,
                    dice = diceCount > 0 && diceFaces > 0 ? $"{diceCount}d{diceFaces}" : "",   // request 749
                    parts = DamageParts(w, rules, c, s, low, high, source, baseType),
                    bonuses = DamageProperties(w, source, enhancement, baseType).Concat(ConditionalDamage(w, c, source, baseType)).ToArray(),
                    threat,
                    mult,
                    primary = penalty == 0,
                    conditional = ConditionalParts(w, rules, c, low),
                };
            }
            // Request 749: each natural weapon of the round on its own, with its own penalty and Strength.
            var naturals = rules.PlanRound(c).Where(p => p.Weapon != null && (rules.Stats(p.Weapon).Creature || NaturalWeapons.CountsAs(p.Weapon)))
                .GroupBy(p => p.Weapon).Select(g => Summary(g.Key, false, g.First().Penalty, g.First().Secondary)).ToArray();
            return new { main = Summary(main, false), off = off != null ? Summary(off, true) : null, naturals };
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return new { };
        }
    }

    /// <summary>A weapon's damage bonus properties as the sheet lists them: amount ("1d10", "5"), type name and colour.</summary>
    static object[] DamageProperties(World w, Item? item, int enhancement, int baseType)
    {
        var costs = w.Resources.TwoDA("iprp_damagecost");
        var types = w.Resources.TwoDA("damagetypes");
        var groups = w.Resources.TwoDA("damagetypegroups");
        var list = new List<object>();
        var lines = new List<(string Amount, int Bits)>();
        if (item != null)
            foreach (var p in item.Properties)
                if (p.Type == CombatK.IpDamageBonus) lines.Add((costs.Get(p.CostTableValue, "Label"), ItemPropertyRules.DamageTypeBits(p.SubType)));
        if (enhancement > 0) lines.Add((enhancement.ToString(), baseType));
        foreach (var (amount, bits) in lines)
        {
            if (bits == 0) continue;
            // damagetypes.2da rows follow the DAMAGE_TYPE_* bits; CharsheetStrref is "Fire Damage" and so on.
            int row = bits == 7 ? 12 : System.Numerics.BitOperations.Log2((uint)bits);
            int strref = types.GetInt(row, "CharsheetStrref", -1);
            string name = strref >= 0 ? w.Resources.TlkString(unchecked((uint)strref)) : "";
            if (name.Length == 0) name = types.Get(row, "Label");
            int group = types.GetInt(row, "DamageTypeGroup", -1);
            string color = group < 0 ? "" : $"{groups.GetInt(group, "ColorR", 255):x2}{groups.GetInt(group, "ColorG", 255):x2}{groups.GetInt(group, "ColorB", 255):x2}";
            bool enhancing = enhancement > 0 && list.Count == lines.Count(l => l.Bits != 0) - 1;
            list.Add(new { amount, type = name, color, source = enhancing ? "enhancement" : "item", name = item?.Name.Resolve(w.Resources.Talk) ?? "" });
        }
        return list.ToArray();
    }

    /// <summary>A number, or the dice that go from <paramref name="least"/> to <paramref name="most"/> ("2d6"), else the range.</summary>
    static object Range(int least, int most) => least == most ? least : least > 0 && most % least == 0 ? $"{least}d{most / least}" : $"{least}-{most}";

    /// <summary>Request 749: damage a hit adds only when something holds, each with its condition; not in flat, min or max.</summary>
    static object[] ConditionalParts(World w, CreatureCombatRules rules, Creature c, AttackContext low)
    {
        var list = new List<object>();
        void Add(string source, string name, object amount, string condition) => list.Add(new { source, name, amount, condition });
        // A blow on one denied Dexterity: the precision dice the attacker would have.
        var caught = new AttackContext
        {
            World = w, Attacker = c, Target = c, Dice = low.Dice, Weapon = low.Weapon, OffHand = low.OffHand,
            Ranged = low.Ranged, Thrown = low.Thrown, CreatureWeapon = low.CreatureWeapon, TargetDeniedDex = true,
        };
        const string Denied = "目标失去敏捷加值或被夹击";
        if (rules.SneakSituation(caught, out int sneak, out int death))
        {
            sneak = ForkSneak.Dice(w, c, sneak, c, low.Ranged);
            if (sneak > 0) Add("precision", "偷袭", $"{sneak}d6", Denied);
            if (death > 0) Add("precision", "致命攻击", $"{death}d6", Denied);
        }
        foreach (var (count, faces, _) in ForkPrecision.Dice(w, rules, caught)) Add("precision", "精准伤害", $"{count}d{faces}", Denied);
        foreach (var (feat, name, against) in new[] { (NwRules.FeatSmiteEvil, "破邪斩", "对邪恶目标使用时"), (NwRules.FeatSmiteGood, "破善斩", "对善良目标使用时") })
            if (CreatureRules.HasFeat(w, c, feat, ignoreUses: true))
            {
                caught.SpecialFeat = feat;
                if (rules.SmiteAmount(caught) is > 0 and var smite) Add("class", name, smite, against);
            }
        return list.ToArray();
    }

    /// <summary>
    /// Request 749: everything added to the weapon's own dice in its physical damage, one line a source, from the functions the
    /// blow is rolled with; the lines add up to what a hit adds. amount is a number, or a dice string for rolled effects.
    /// The item's own damage properties are not here (they are in "bonuses").
    /// </summary>
    static object[] DamageParts(World w, CreatureCombatRules rules, Creature c, WeaponStats s, AttackContext low, AttackContext high, Item? source, int baseType)
    {
        int Added(AttackContext a) => rules.Damage(a, false).ByType.GetValueOrDefault(baseType)
            - rules.ItemDamageBonuses(source, a, baseType).GetValueOrDefault(baseType) - rules.WeaponDice(a, s);
        var parts = new List<object>();
        int listedLow = 0, listedHigh = 0;
        void Add(string kind, string name, int amount)
        {
            if (amount == 0) return;
            listedLow += amount;
            listedHigh += amount;
            parts.Add(new { source = kind, name, amount = (object)amount, type = baseType });
        }
        Add("strength", "力量", rules.StrengthDamage(low, s));
        if (!(s.Ranged && !s.Thrown)) Add("enhancement", source?.Name.Resolve(w.Resources.Talk) is { Length: > 0 } item ? item : "增强", Math.Max(0, rules.Enhancement(low)));
        Add("feat", "武器专精", rules.SpecializationDamage(c, s));
        Add("feat", rules.PowerAttackPenalty(low) > 0 ? "猛力攻击" : "战斗模式", rules.ModeDamage(low));
        Add("class", "宿敌", rules.FavoredEnemyDamage(low));

        // Each damage effect by what the blow loses without it.
        var effects = c.Effects.ToList();
        var damaging = effects.Where(e => e.Type is CombatK.EffectDamageIncrease or CombatK.EffectDamageDecrease).ToList();
        if (damaging.Count > 0)
            try
            {
                c.Effects.RemoveAll(damaging.Contains);
                int runLow = Added(low), runHigh = Added(high);
                foreach (var e in damaging)
                {
                    c.Effects.Add(e);
                    int nowLow = Added(low), nowHigh = Added(high), dLow = nowLow - runLow, dHigh = nowHigh - runHigh;
                    (runLow, runHigh) = (nowLow, nowHigh);
                    if (dLow == 0 && dHigh == 0) continue;
                    listedLow += dLow;
                    listedHigh += dHigh;
                    object amount = Range(dLow, dHigh);
                    int strref = e.SpellId >= 0 ? w.Resources.TwoDA("spells").GetInt(e.SpellId, "Name", -1) : -1;
                    string name = strref >= 0 ? w.Resources.TlkString(unchecked((uint)strref)) : "";
                    parts.Add(new { source = "effect", name = name.Length > 0 ? name : "效果", amount, type = baseType });
                }
            }
            finally
            {
                c.Effects.Clear();
                c.Effects.AddRange(effects);
            }
        int rest = Added(low) - listedLow;
        if (rest != 0) parts.Add(new { source = "other", name = "其他", amount = (object)rest, type = baseType });
        // What a blow carries of other damage types, beyond the item's own properties (effects, stances, a natural weapon's energy).
        var atLow = rules.Damage(low, false).ByType;
        var atHigh = rules.Damage(high, false).ByType;
        var ownLow = rules.ItemDamageBonuses(source, low, baseType);
        var ownHigh = rules.ItemDamageBonuses(source, high, baseType);
        foreach (var type in atHigh.Keys.Where(t => t != baseType).Order())
        {
            int least = atLow.GetValueOrDefault(type) - ownLow.GetValueOrDefault(type), most = atHigh[type] - ownHigh.GetValueOrDefault(type);
            if (most <= 0) continue;
            parts.Add(new { source = "other", name = "额外伤害", amount = Range(least, most), type });
        }
        return parts.ToArray();
    }

    /// <summary>
    /// What the weapon and its wielder add that the sheet's "nobody in particular" roll leaves out: damage properties against
    /// an alignment or race (Holy, Unholy ...), and damage from effects (a stance, a smite, a weapon spell) that is of
    /// another damage type or only against some targets. Each line says what it is against ("vs": Evil, Undead ...).
    /// </summary>
    static object[] ConditionalDamage(World w, Creature c, Item? weapon, int baseType)
    {
        var costs = w.Resources.TwoDA("iprp_damagecost");
        var types = w.Resources.TwoDA("damagetypes");
        var groups = w.Resources.TwoDA("damagetypegroups");
        var list = new List<object>();
        (string Name, string Color) Type(int bits)
        {
            if (bits == 0) return ("", "");
            int row = bits == 7 ? 12 : System.Numerics.BitOperations.Log2((uint)bits);
            int strref = types.GetInt(row, "CharsheetStrref", -1);
            string name = strref >= 0 ? w.Resources.TlkString(unchecked((uint)strref)) : "";
            if (name.Length == 0) name = types.Get(row, "Label");
            int group = types.GetInt(row, "DamageTypeGroup", -1);
            return (name, group < 0 ? "" : $"{groups.GetInt(group, "ColorR", 255):x2}{groups.GetInt(group, "ColorG", 255):x2}{groups.GetInt(group, "ColorB", 255):x2}");
        }
        string RaceName(int race) => w.Resources.TlkString(unchecked((uint)w.Resources.TwoDA("racialtypes").GetInt(race, "Name", -1)));
        string[] alignGroups = ["", "Neutral", "Lawful", "Chaotic", "Good", "Evil"];
        string[] alignments = ["Lawful Good", "Lawful Neutral", "Lawful Evil", "Neutral Good", "True Neutral", "Neutral Evil", "Chaotic Good", "Chaotic Neutral", "Chaotic Evil"];
        if (weapon != null)
            foreach (var p in weapon.Properties)
            {
                string vs = p.Type switch
                {
                    CombatK.IpDamageVsAlignGroup => p.SubType is > 0 and < 6 ? alignGroups[p.SubType] : "",
                    CombatK.IpDamageVsRace => RaceName(p.SubType),
                    CombatK.IpDamageVsAlign => p.SubType is >= 0 and < 9 ? alignments[p.SubType] : "",
                    _ => null!,
                };
                if (vs == null) continue;
                var (name, color) = Type(ItemPropertyRules.DamageTypeBits(p.Param1Value));
                if (name.Length > 0) list.Add(new { amount = costs.Get(p.CostTableValue, "Label"), type = name, color, vs, source = "item", name = weapon.Name.Resolve(w.Resources.Talk) });
            }
        foreach (var e in c.Effects)
        {
            if (e.Type != CombatK.EffectDamageIncrease) continue;
            bool restricted = e.VersusRace >= 0 || e.VersusLawChaos != 0 || e.VersusGoodEvil != 0 || e.VersusCreature != GameObject.InvalidId;
            int type = e.Ints[1];
            bool physical = type == CombatK.DamageBaseWeapon || type == 0 || (type & CombatK.PhysicalDamage) != 0;
            if (physical && !restricted) continue;             // already in the sheet's flat part
            var (name, color) = Type(physical ? baseType : type);
            if (name.Length == 0) continue;
            string vs = e.VersusRace >= 0 ? RaceName(e.VersusRace)
                : e.VersusGoodEvil == 2 ? "Good" : e.VersusGoodEvil == 3 ? "Evil" : e.VersusLawChaos == 2 ? "Lawful" : e.VersusLawChaos == 3 ? "Chaotic"
                : restricted ? "Some targets" : "";
            int strref = e.SpellId >= 0 ? w.Resources.TwoDA("spells").GetInt(e.SpellId, "Name", -1) : -1;
            list.Add(new { amount = costs.Get(e.Ints[0], "Label"), type = name, color, vs, source = "effect", name = strref >= 0 ? w.Resources.TlkString(unchecked((uint)strref)) : "" });
        }
        return list.ToArray();
    }

    static string Alignment(Creature c)
    {
        string lc = c.LawfulChaotic >= 70 ? "Lawful" : c.LawfulChaotic <= 30 ? "Chaotic" : "Neutral";
        string ge = c.GoodEvil >= 70 ? "Good" : c.GoodEvil <= 30 ? "Evil" : "Neutral";
        return lc == "Neutral" && ge == "Neutral" ? "True Neutral" : $"{lc} {ge}";
    }
}
