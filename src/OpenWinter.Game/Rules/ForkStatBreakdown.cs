using System.Text.Json.Serialization;
using OpenWinter.Game.Capabilities;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>One line of a breakdown: an English key, the 3.5 bonus type ("" where there is none), what it says and what it adds here.</summary>
public sealed record StatPart([property: JsonPropertyName("source")] string Source, [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("value")] int Value, [property: JsonPropertyName("counted")] int Counted, [property: JsonPropertyName("overridden")] bool Overridden = false,
    [property: JsonPropertyName("seconds")] double Seconds = -1, [property: JsonPropertyName("item")] uint Item = GameObject.InvalidId, [property: JsonPropertyName("spell")] int Spell = -1);

public sealed record StatTotal(string Stat, int Total, IReadOnlyList<StatPart> Parts, bool Pnp);

/// <summary>The d20 a check needs (2–20 on the die; 21 for only a natural 20 that does not succeed) and the chance of success, 0–1.</summary>
public sealed record CheckOdds([property: JsonPropertyName("action")] string Action, [property: JsonPropertyName("bonus")] int Bonus,
    [property: JsonPropertyName("against")] int Against, [property: JsonPropertyName("need")] int Need, [property: JsonPropertyName("chance")] double Chance,
    [property: JsonPropertyName("concealment")] int Concealment = 0, [property: JsonPropertyName("pnp")] bool Pnp = false);

/// <summary>
/// Request 744 (the interface): what a total is made of, the odds of a check, and what is left of a turn. Every number comes from the
/// function the rules themselves resolve with: effects and item properties are taken away, the function is asked again, and they are
/// put back one at a time, so what each adds (and which are beaten by a better one of their type) is whatever the rules say.
/// </summary>
public static class ForkStatBreakdown
{
    static CreatureCombatRules? Fight(World w) => w.System<CombatSystem>().Rules as CreatureCombatRules;

    static Item? Hand(Creature c, int slot) => c.Equipment.GetValueOrDefault(slot);

    static AttackContext? Context(World w, Creature attacker, GameObject target, bool offHand)
    {
        if (Fight(w) is not { } rules) return null;
        var planned = rules.PlanRound(attacker).FirstOrDefault(p => p.OffHand == offHand);
        if (planned == null && offHand) return null;
        var a = rules.Context(attacker, target, planned?.Weapon ?? Hand(attacker, EquipSlot.RightHand), offHand, new FixedDice(false));
        a.Penalty = planned?.Penalty ?? 0;
        a.Secondary = planned?.Secondary ?? false;
        return a;
    }

    /// <summary>
    /// The total of one statistic, by the resolving function: "ac", "touch", "flatfooted", "attack", "attack-off", "fort", "reflex",
    /// "will", "skill:N", "sr", "initiative", "grapple", "ability:N" (0 Str to 5 Cha), "spelldc:N" (the spell's row). Null for a name that is not one of these.
    /// </summary>
    public static int? Total(World w, Creature c, string stat, GameObject? versus = null)
    {
        switch (stat)
        {
            case "ac" when versus == null: return CreatureRules.ArmorClass(w, c).Total;
            case "ac" or "touch" or "flatfooted":
            {
                if (Fight(w) is not { } rules) return null;
                var foe = versus as Creature ?? c;
                var a = rules.Context(foe, c, Hand(foe, EquipSlot.RightHand), false, new FixedDice(false));
                if (stat == "touch") a.Touch = true;
                if (stat == "flatfooted") a.TargetDeniedDex = true;
                return rules.ArmorClass(a);
            }
            case "attack" or "attack-off": return Context(w, c, versus ?? c, stat == "attack-off") is { } x ? Fight(w)!.AttackBonus(x) : null;
            case "fort": return CreatureRules.SavingThrow(w, c, NwRules.SaveFort, NwRules.SaveTypeAll, versus);
            case "reflex": return CreatureRules.SavingThrow(w, c, NwRules.SaveReflex, NwRules.SaveTypeAll, versus);
            case "will": return CreatureRules.SavingThrow(w, c, NwRules.SaveWill, NwRules.SaveTypeAll, versus);
            case "sr": return CreatureRules.SpellResistance(w, c);
            case "initiative": return w.System<CombatSystem>().Initiative(c);
            case "grapple": return w.System<CombatSystem>().GrappleBonus(c);   // request 772
        }
        if (Number(stat, "ability:") is { } ability) return ability <= 5 ? CreatureRules.AbilityScore(w, c, ability) : null;
        if (Number(stat, "skill:") is { } skill) return CreatureRules.SkillRank(w, c, skill);
        if (Number(stat, "spelldc:") is { } spell) return SpellDc(w, c, spell);
        return null;
    }

    static int? Number(string stat, string prefix) =>
        stat.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(stat.AsSpan(prefix.Length), out int n) && n >= 0 ? n : null;

    /// <summary>The save DC the creature's own casting of the spell would have: GetSpellSaveDC for its best class with the spell.</summary>
    public static int SpellDc(World w, Creature c, int spell)
    {
        var before = c.LastSpell;
        int best = 0;
        try
        {
            foreach (int cls in c.Classes.Select(k => k.Class).DefaultIfEmpty(NwRules.ClassInvalid))
            {
                if (cls != NwRules.ClassInvalid && CreatureRules.SpellLevelFor(w, c, cls, spell) < 0) continue;
                c.LastSpell = new SpellCastInfo { SpellId = spell, ClassType = cls };
                best = Math.Max(best, CreatureRules.SpellSaveDC(w, c));
            }
            if (best == 0)
            {
                c.LastSpell = new SpellCastInfo { SpellId = spell, ClassType = NwRules.ClassInvalid };
                best = CreatureRules.SpellSaveDC(w, c);
            }
        }
        finally { c.LastSpell = before; }
        return best;
    }

    /// <summary>The total and its lines; they add up to the total.</summary>
    public static StatTotal? Breakdown(World w, Creature c, string stat, GameObject? versus = null)
    {
        CreatureRules.EnsureInit(w, c);
        if (Total(w, c, stat, versus) is not { } total) return null;
        var effects = c.Effects.ToList();
        var items = c.Equipment.Values.Distinct().Select(i => (Item: i, Properties: i.Properties.ToList())).Where(i => i.Properties.Count > 0).ToList();

        // One source: the effects of one link (a spell's), or one item's properties.
        var groups = effects.GroupBy(e => e.LinkId.Length > 0 ? "l" + e.LinkId : "e" + e.UniqueId)
            .Select(g => new Source(g.ToList(), null, [], g.Select(e => Nominal(w, e, stat)).FirstOrDefault(n => n.Value != 0)))
            .Concat(items.Select(i => new Source([], i.Item, i.Properties, ItemNominal(w, i.Item, i.Properties, stat))))
            .OrderByDescending(s => s.Said.Value).ToList();

        var parts = new List<StatPart>();
        try
        {
            c.Effects.Clear();
            foreach (var (item, _) in items) item.Properties.Clear();
            int running = Total(w, c, stat, versus) ?? 0;
            Innate(w, c, stat, versus, running, parts);
            foreach (var s in groups)
            {
                c.Effects.AddRange(s.Effects);
                if (s.Item != null) s.Item.Properties.AddRange(s.Properties);
                int now = Total(w, c, stat, versus) ?? 0, delta = now - running;
                running = now;
                if (delta == 0 && s.Said.Value == 0) continue;
                var first = s.Effects.FirstOrDefault(e => Nominal(w, e, stat).Value != 0) ?? s.Effects.FirstOrDefault();
                double left = first == null || first.DurationType == EffectConstants.Of(w).Permanent || first.ExpiresAt <= 0 ? -1 : Math.Max(0, first.ExpiresAt - w.GameTime);
                // An ability's lines are sorted by what they are (request 772); the spell or item is in the other fields.
                string named = Number(stat, "ability:") is { } score ? AbilitySource(w, s.Effects, s.Item, score) : s.Item != null ? "item" : SourceName(w, first!);
                parts.Add(new StatPart(named, s.Said.Type, s.Said.Value != 0 ? s.Said.Value : delta, delta,
                    delta == 0 && s.Said.Value > 0, left, s.Item?.Id ?? GameObject.InvalidId, first?.SpellId ?? -1));
            }
        }
        finally
        {
            c.Effects.Clear();
            c.Effects.AddRange(effects);
            foreach (var (item, properties) in items) { item.Properties.Clear(); item.Properties.AddRange(properties); }
        }
        // What the lines don't account for is shown rather than hidden.
        int rest = total - parts.Sum(p => p.Counted);
        if (rest != 0) parts.Add(new StatPart("Other", "", rest, rest));
        return new StatTotal(stat, total, parts, ForkClassRules.Pnp(w));
    }

    sealed record Source(List<Effect> Effects, Item? Item, List<ItemProperty> Properties, (int Value, string Type) Said);

    static string SourceName(World w, Effect e)
    {
        if (e.SpellId >= 0 && w.Resources.TwoDA("spells").Get(e.SpellId, "Label") is { Length: > 0 } label) return label;
        return e.Tag.Length > 0 ? e.Tag : "Effect";
    }

    static string AbilitySource(World w, List<Effect> effects, Item? item, int ability)
    {
        if (item != null) return "Enhancement";
        var mine = effects.FirstOrDefault(e => e.Type is NwRules.EffectAbilityIncrease or NwRules.EffectAbilityDecrease && e.Ints[0] == ability);
        if (mine == null) return "Other";
        if (mine.Type == NwRules.EffectAbilityIncrease) return "Enhancement";
        if (mine.Tag == ForkAbilityRecovery.DrainTag) return "Drain";
        return mine.DurationType == EffectConstants.Of(w).Permanent ? "Damage" : "Other";
    }

    static string AcType(int type) => type switch
    {
        NwRules.AcDodge => "dodge", NwRules.AcNatural => "natural", NwRules.AcArmour => "armor", NwRules.AcShield => "shield", _ => "deflection",
    };

    static (int Value, string Type) Nominal(World w, Effect e, string stat)
    {
        string Typed(string kind) => ForkBonusTypes.OfEffect(w, e, kind) ?? "";
        if (Number(stat, "ability:") is { } score && e.Type is NwRules.EffectAbilityIncrease or NwRules.EffectAbilityDecrease && e.Ints[0] == score)
            return e.Type == NwRules.EffectAbilityIncrease ? (e.Ints[1], Typed(ForkBonusTypes.Ability)) : (-e.Ints[1], "penalty");
        switch (stat)
        {
            case "ac" or "touch" or "flatfooted":
                if (e.Type == NwRules.EffectAcIncrease) return (e.Ints[0], ForkBonusTypes.OfEffect(w, e, ForkBonusTypes.ArmorClass) ?? AcType(e.Ints[1]));
                if (e.Type == NwRules.EffectAcDecrease) return (-e.Ints[0], "penalty");
                break;
            case "attack" or "attack-off":
                if (e.Type == NwRules.EffectAttackIncrease) return (e.Ints[0], Typed(ForkBonusTypes.Attack));
                if (e.Type == NwRules.EffectAttackDecrease) return (-e.Ints[0], "penalty");
                break;
            case "fort" or "reflex" or "will":
            {
                int save = stat == "fort" ? NwRules.SaveFort : stat == "reflex" ? NwRules.SaveReflex : NwRules.SaveWill;
                if (e.Type is NwRules.EffectSavingThrowIncrease or NwRules.EffectSavingThrowDecrease && (e.Ints[0] == save || e.Ints[0] == NwRules.SaveAll) && e.Ints[2] == NwRules.SaveTypeAll)
                    return e.Type == NwRules.EffectSavingThrowIncrease ? (e.Ints[1], Typed(ForkBonusTypes.Save)) : (-e.Ints[1], "penalty");
                break;
            }
            case "sr":
                if (e.Type == NwRules.EffectSpellResistanceIncrease) return (e.Ints[0], "");
                if (e.Type == NwRules.EffectSpellResistanceDecrease) return (-e.Ints[0], "penalty");
                break;
        }
        if (Number(stat, "skill:") is { } skill && e.Type is NwRules.EffectSkillIncrease or NwRules.EffectSkillDecrease && (e.Ints[0] == skill || e.Ints[0] == NwRules.SkillAll))
            return e.Type == NwRules.EffectSkillIncrease ? (e.Ints[1], Typed(ForkBonusTypes.Skill)) : (-e.Ints[1], "penalty");
        return (0, "");
    }

    static (int Value, string Type) ItemNominal(World w, Item item, List<ItemProperty> properties, string stat)
    {
        int wanted = stat is "ac" or "touch" or "flatfooted" ? NwRules.IpAcBonus : stat == "sr" ? NwRules.IpSpellResistance
            : Number(stat, "skill:") != null ? NwRules.IpSkillBonus : Number(stat, "ability:") != null ? NwRules.IpAbilityBonus : -1;
        int value = 0;
        string type = "";
        foreach (var p in properties)
        {
            bool mine = p.Type == wanted && (wanted != NwRules.IpSkillBonus || p.SubType == Number(stat, "skill:")) && (wanted != NwRules.IpAbilityBonus || p.SubType == Number(stat, "ability:"))
                || stat.StartsWith("attack", StringComparison.Ordinal) && p.Type is CombatK.IpEnhancement or CombatK.IpAttackBonus
                || stat is "fort" or "reflex" or "will" && p.Type is NwRules.IpSaveBonus or NwRules.IpSaveBonusSpecific;
            if (!mine) continue;
            value = Math.Max(value, CreatureRules.PropertyValue(w, p));
            type = ForkBonusTypes.OfProperty(w, p, false) ?? (p.Type == CombatK.IpEnhancement ? "enhancement" : "");
        }
        return (value, type);
    }

    /// <summary>The lines that are the creature's own, from the same functions; <paramref name="total"/> is what is left with no effects and no item properties.</summary>
    static void Innate(World w, Creature c, string stat, GameObject? versus, int total, List<StatPart> parts)
    {
        int listed = 0;
        void Add(string source, string type, int value)
        {
            if (value == 0) return;
            listed += value;
            parts.Add(new StatPart(source, type, value, value));
        }
        switch (stat)
        {
            case "ac" or "touch" or "flatfooted":
            {
                var p = CreatureRules.ArmorClass(w, c, versus);
                bool touch = stat == "touch", flat = stat == "flatfooted";
                Add("Base", "", 10);
                if (!touch) { Add("Armor", "armor", p.Armour); Add("Shield", "shield", p.Shield); }
                Add("Dexterity", "dex", touch ? Math.Min(0, p.Dex) : flat ? Math.Min(0, p.Dex) : p.Dex);
                Add("Size", "size", p.Size);
                if (!touch) Add("Natural armor", "natural", p.Natural);
                Add("Deflection", "deflection", p.Deflection);
                if (!touch && !flat) Add("Dodge", "dodge", p.Dodge);
                break;
            }
            case "attack" or "attack-off":
                if (Context(w, c, versus ?? c, stat == "attack-off") is { } a) foreach (var line in AttackLines(w, a)) Add(line.Source, line.Type, line.Value);
                break;
            case "fort" or "reflex" or "will":
            {
                int save = stat == "fort" ? NwRules.SaveFort : stat == "reflex" ? NwRules.SaveReflex : NwRules.SaveWill;
                Add("Base save", "", CreatureRules.BaseSave(w, c, save));
                int ability = save == NwRules.SaveFort ? NwRules.AbilityCon : save == NwRules.SaveReflex ? NwRules.AbilityDex : NwRules.AbilityWis;
                if (ForkTemplates.SaveAbilityOf(w, c, save) is >= 0 and var instead) ability = instead;
                Add("Ability modifier", "ability", CreatureRules.AbilityModifier(w, c, ability));
                break;
            }
            case "initiative":
                Add("Dexterity", "dex", CreatureRules.AbilityModifier(w, c, NwRules.AbilityDex));
                break;
            case "grapple":
                Add("Base attack", "", CreatureRules.BaseAttackBonus(w, c));
                Add("Strength", "ability", CreatureRules.AbilityModifier(w, c, NwRules.AbilityStr));
                Add("Size", "size", Math.Clamp(4 * (c.Size - 3), -16, 16));
                break;
        }
        if (Number(stat, "ability:") is { } score and <= 5)
        {
            int raised = c.Template.GetList("LvlStatList").Count(e => e.Has("LvlStatAbility") && e.GetInt("LvlStatAbility") == score);
            Add("Base", "", c.Abilities[score] - raised);
            Add("Level", "", raised);
            Add("Race", "racial", Progression.ProgressionRules.RacialAdjustment(w, c.Race, score) + ForkRaceOverlay.Adjustment(w, c, score));
            Add("Template", "", ForkTemplates.AbilityBonus(w, c, score));
            Add("Size", "size", ForkTemplates.SizeAbility(c, score));
        }
        if (Number(stat, "skill:") is { } skill)
        {
            int ranks = CreatureRules.SkillRankBase(c, skill);
            Add("Ranks", "", ranks);
            int ability = NwRules.AbilityFromLabel(w.Resources.TwoDA("skills").Get(skill, "KeyAbility"));
            if (ability >= 0) Add("Ability modifier", "ability", CreatureRules.AbilityModifier(w, c, ability));
        }
        if (total != listed) parts.Add(new StatPart("Other (feats, class and race)", "", total - listed, total - listed));
    }

    /// <summary>An attack bonus line by line, from the functions the attack is resolved with.</summary>
    public static IReadOnlyList<StatPart> AttackLines(World w, AttackContext a)
    {
        if (Fight(w) is not { } rules) return [];
        var lines = new List<StatPart>();
        var s = rules.Stats(a.Weapon);
        void Add(string source, string type, int value) { if (value != 0) lines.Add(new StatPart(source, type, value, value)); }
        Add("Base attack", "", CreatureRules.BaseAttackBonus(w, a.Attacker));
        Add("Ability modifier", "ability", rules.AbilityAttackModifier(a, s));
        if (!a.Touch)
        {
            Add("Size", "size", rules.SizeAttackModifier(a.Attacker.Size));
            Add("Weapon", "enhancement", rules.WeaponAttackBonus(a));
            Add("Feats", "", rules.FeatAttackBonus(a, s));
            Add("Combat mode", "", rules.ModeAttackModifier(a, s));
            Add("Two-weapon fighting", "penalty", rules.TwoWeaponModifier(a));
            Add("Special attack", "", rules.SpecialAttackModifier(a));
        }
        Add("Effects", "", rules.EffectAttackModifier(a));
        if (!a.Touch) Add("Situation", "", rules.SituationAttackModifier(a));
        Add("Iterative attack", "penalty", -a.Penalty);
        int rest = rules.AttackBonus(a) - lines.Sum(l => l.Counted);
        Add("Other", "", rest);
        return lines;
    }

    // ------------------------------------------------------------------ odds

    /// <summary>The die needed and the chance of d20 + bonus reaching <paramref name="against"/>; natural 1 and 20 decide for attacks and saves.</summary>
    public static CheckOdds Odds(string action, int bonus, int against, bool natural, int concealment = 0, bool pnp = false)
    {
        int need = against - bonus;
        int wins = 0;
        for (int d = 1; d <= 20; d++)
            if (natural && d == 20 || !(natural && d == 1) && d >= need) wins++;
        need = natural ? Math.Clamp(need, 2, 20) : Math.Clamp(need, 1, 21);
        return new CheckOdds(action, bonus, against, need, wins / 20.0 * (100 - concealment) / 100, concealment, pnp);
    }

    /// <summary>One attack of the attacker on the target, with the AC and the miss chance it would meet.</summary>
    public static CheckOdds? AttackOdds(World w, Creature attacker, GameObject target, bool offHand = false, bool touch = false)
    {
        if (Fight(w) is not { } rules || Context(w, attacker, target, offHand) is not { } a) return null;
        a.Touch = touch;
        if (attacker.Area != null && attacker.Area == target.Area) a.Distance = System.Numerics.Vector3.Distance(attacker.Position, target.Position);
        return Odds("attack", rules.AttackBonus(a), rules.ArmorClass(a), natural: true, rules.Concealment(a), ForkClassRules.Pnp(w));
    }

    /// <summary>The target saving against a DC: the chance is the target's chance to make the save.</summary>
    public static CheckOdds SaveOdds(World w, GameObject target, int save, int dc, GameObject? versus = null) =>
        Odds("save", CreatureRules.SavingThrow(w, target, save, NwRules.SaveTypeAll, versus), dc, natural: true, pnp: ForkClassRules.Pnp(w));

    /// <summary>An opposed check; ties go to the higher modifier, and equal modifiers roll again (PHB p.64).</summary>
    public static CheckOdds OpposedOdds(int bonus, int theirs)
    {
        int wins = 0, losses = 0;
        for (int mine = 1; mine <= 20; mine++)
            for (int other = 1; other <= 20; other++)
            {
                int diff = mine + bonus - other - theirs;
                if (diff > 0 || diff == 0 && bonus > theirs) wins++;
                else if (diff < 0 || diff == 0 && bonus < theirs) losses++;
            }
        return new CheckOdds("opposed", bonus, theirs, 0, wins / (double)(wins + losses));
    }

    // ------------------------------------------------------------------ load and actions

    static readonly int[] HeavyByStrength = { 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 115, 130, 150, 175, 200, 230, 260, 300, 350, 400, 460, 520, 600, 700, 800, 920, 1040, 1200, 1400 };

    /// <summary>The 3.5 carrying capacity in pounds (PHB table 9-1): the most of a light, a medium and a heavy load, by Strength and size.</summary>
    public static (int Light, int Medium, int Heavy) Loads(int strength, int size)
    {
        if (strength <= 0) return (0, 0, 0);
        int times = 1;
        while (strength > 29) { strength -= 10; times *= 4; }
        // The thirds are the table row's, then times and size, as the book's multipliers go (Str 30: 532, 1064, 1,600).
        double scale = size switch { 1 => 0.5, 2 => 0.75, 4 => 2, 5 => 4, _ => 1 };
        int most = HeavyByStrength[strength];
        int Of(int load) => (int)(load * times * scale);
        return (Of(most / 3), Of(most * 2 / 3), Of(most));
    }

    public static object LoadAndActions(World w, Creature c)
    {
        var (light, medium, heavy) = Loads(CreatureRules.AbilityScore(w, c, NwRules.AbilityStr), c.Size);
        var combat = w.System<CombatSystem>();
        int max = combat.MaxAttacksOfOpportunity(c);
        return new
        {
            creature = c.Id,
            carried = CreatureRules.CarriedWeight(w, c),     // tenths of a pound
            light = light * 10, medium = medium * 10, heavy = heavy * 10,
            standard = !TurnEconomy.Used(c, TurnEconomy.Standard),
            move = !TurnEconomy.Used(c, TurnEconomy.Move),
            swift = !TurnEconomy.Used(c, TurnEconomy.Swift),
            aoo = Math.Max(0, max - combat.AttacksOfOpportunityMade(c)),
            aooMax = max,
            pnp = ForkClassRules.Pnp(w),
        };
    }
}

/// <summary>Request 744, the AI dungeon master's card (design 493 §14): reading what a creature's numbers are made of and the odds of an attack.</summary>
public sealed class ForkStatBreakdownCard : IAiDmCapability
{
    public string Name => "combat_numbers";
    public string Summary => "Look up what a creature's AC, attack, save, skill or spell resistance is made of, and the odds of an attack. Reads only.";
    public IReadOnlyList<Type> Covers => [typeof(ForkStatBreakdown)];

    public string Guide =>
        "stat_breakdown takes: ac, touch, flatfooted, attack, attack-off, fort, reflex, will, sr, initiative, grapple, ability:<0-5>, skill:<name or row> or spelldc:<row>. " +
        "A skill is named by its skills.2da label (Spot, MoveSilently) or row; a spell DC by the spells.2da row. " +
        "Each line is source, bonus type and what it adds here. \"beaten\" means a better bonus of the same type is already counted, so this one adds nothing. " +
        "The heading says which rules decided the numbers: tabletop (PnP) or classic.";

    const string Wanted = "unknown statistic; use ac, touch, flatfooted, attack, attack-off, fort, reflex, will, skill:<name or row>, sr, initiative, grapple, ability:<0-5> or spelldc:<row>";

    /// <summary>"skill:Spot" as "skill:17": a skill may be named by its label.</summary>
    static string Named(World w, string stat)
    {
        if (!stat.StartsWith("skill:", StringComparison.OrdinalIgnoreCase) || int.TryParse(stat.AsSpan(6), out _)) return stat;
        var t = w.Resources.TwoDA("skills");
        string wanted = stat[6..].Replace(" ", "").Replace("_", "");
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Label").Replace(" ", "").Replace("_", "").Equals(wanted, StringComparison.OrdinalIgnoreCase)) return "skill:" + i;
        return stat;
    }

    public IReadOnlyList<AiDmToolSpec> Tools =>
    [
        new("stat_breakdown", 1, "The total of one statistic of a creature and where each point comes from.",
            [new("who", AiDmType.ObjectId, "The creature."), new("stat", AiDmType.String, "ac, touch, flatfooted, attack, attack-off, fort, reflex, will, skill:<row>, sr, initiative, grapple, ability:<0-5> or spelldc:<row>.")],
            (c, a) => a.Creature("who") is not { } who ? "no such creature" : ForkStatBreakdown.Total(c.World, who, Named(c.World, a.Str("stat"))) != null ? null : Wanted,
            (c, a) =>
            {
                var b = ForkStatBreakdown.Breakdown(c.World, a.Creature("who")!, Named(c.World, a.Str("stat")))!;
                return AiDmDone.Ok($"{b.Stat} {b.Total} ({(b.Pnp ? "tabletop rules" : "classic rules")}): "
                    + string.Join(", ", b.Parts.Select(p => $"{p.Source}{(p.Type.Length > 0 ? " " + p.Type : "")} {p.Counted:+0;-0;0}{(p.Overridden ? " (beaten)" : "")}")));
            }),
        new("attack_odds", 1, "The die one creature needs to hit another and the chance, miss chance included.",
            [new("attacker", AiDmType.ObjectId, "Who attacks."), new("target", AiDmType.ObjectId, "Who is attacked.")],
            (c, a) => a.Creature("attacker") != null && a.Object("target") != null ? null : "No such creature.",
            (c, a) => ForkStatBreakdown.AttackOdds(c.World, a.Creature("attacker")!, a.Object("target")!) is { } o
                ? AiDmDone.Ok($"{o.Bonus:+0;-0;0} against AC {o.Against}: needs {o.Need}, {o.Chance:P0} ({(o.Pnp ? "tabletop rules" : "classic rules")})") : AiDmDone.Refuse("No attack rules.")),
    ];
}
