using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Unearthing one's own legacy item (自制传古物品; Weapons of Legacy ch.4): the maker picks one of her items, a table of personal costs
/// (fork_legacy_cost.2da, tables 4-1 to 4-10, with the three rituals' prices) and her abilities from lists A to I (fork_legacy_ability.2da).
/// A character has eighteen slots at most: levels 5–10 (least), 11–16 (lesser), 17–20 (greater). In its own tier a list A/D/G ability takes
/// one slot, B/E/H two, C/F/I three (the ability comes at the last of them); an ability of a lower tier takes one. Abilities are added
/// at the least ritual and whenever the maker likes after it, never changed. A destroyed legacy leaves remains that can be reforged; the engine applies the abilities (<see cref="LegacyAbilities"/>) and the costs (<see cref="ForkLegacyCost"/>).
/// </summary>
public static class LegacyDiscovery
{
    public const string AbilityTable = "fork_legacy_ability", CostTable = "fork_legacy_cost";
    public const int FirstLevel = 5, LastLevel = 20;

    /// <summary>Giving a legacy up: 24 hours of ritual and this much gold (ch.1). The rituals' prices don't come back.</summary>
    public const int AbandonGold = 1000, AbandonHours = 24;

    public sealed record Ability(int Row, string Label, string Name, char List, string Kind, string Param, int CasterLevel, string Text, bool Known);
    public sealed record CostLevel(int Level, int Attack, int Save, int OneSave, int Skill, int CasterLevel, int ManifesterLevel, int HitPoints, int SkillPoints, int PowerPoints, int SpellSlot);
    public sealed record Table(string Code, string Name, int Least, int Lesser, int Greater, List<CostLevel> Levels);

    /// <summary>A pick put on its slot: the level it comes at, 0 when it doesn't fit.</summary>
    public sealed record Placed(char List, int Level, string Problem);

    public sealed record Plan(List<(Ability Ability, int Level)> Picks, int Least, int Lesser, int Greater, List<string> Problems, List<string> Notes,
        List<(int Value, string Spec)> Values);

    /// <summary>A special ability an enhancement slot may give instead of the bonus: its property and how much of a bonus it is worth.</summary>
    public sealed record Special(string Spec, int Plus);

    /// <summary>The property of a slot that gives a special ability instead of an enhancement (item local string + slot number).</summary>
    public const string SpecialLocal = "OW_LEG_X";

    /// <summary>The engine puts those properties on (request 760).</summary>
    public static readonly bool SpecialsApplied = true;

    /// <summary>The abilities that ask which one: the kinds of choice and, for the fixed ones, their names (skills come from skills.2da).</summary>
    public static readonly string[] AbilityNames = ["力量", "敏捷", "体质", "智力", "感知", "魅力"];
    public static readonly string[] EnergyNames = ["强酸", "寒冷", "电击", "火焰", "音波"];
    public static readonly string[] SpeedNames = ["陆地", "游泳", "飞行", "攀爬"];

    /// <summary>The kind of choice an ability asks for, or empty.</summary>
    public static string ChoiceKind(Ability a) => a.Param is "ability" or "skill" or "energy_resist" or "speed" ? a.Param : "";

    /// <summary>
    /// How much the effective bonus of a weapon (or armour or shield) rises by taking this list's enhancement ability when it stands at
    /// <paramref name="current"/> (ch.4, the tables under "装甲强化" and "武器强化"; never past +10).
    /// </summary>
    public static int EnhancementGain(char list, bool armour, int current)
    {
        int gain = (list, armour) switch
        {
            ('A', true) => current < 2 ? 1 : 0,
            ('A', false) => current < 1 ? 1 : 0,
            ('B', true) => current < 3 ? 1 : 0,
            ('B', false) => current < 2 ? 1 : 0,
            ('D', false) => current < 3 ? 1 : 0,
            ('C', true) => current <= 2 ? 2 : current <= 5 ? 1 : 0,
            ('E', true) => current <= 2 ? 3 : current <= 4 ? 2 : current <= 9 ? 1 : 0,
            ('E', false) => current <= 1 ? 2 : current <= 4 ? 1 : 0,
            ('F', true) => current <= 1 ? 4 : current <= 3 ? 3 : current <= 6 ? 2 : current <= 9 ? 1 : 0,
            ('F', false) => current <= 3 ? 2 : current <= 6 ? 1 : 0,
            ('G', true) => current <= 2 ? 5 : current == 3 ? 4 : current <= 5 ? 3 : 2,
            ('G', false) => current <= 2 ? 3 : current <= 5 ? 2 : current <= 9 ? 1 : 0,
            ('H', true) => current <= 4 ? 5 : 4,
            ('H', false) => current <= 1 ? 5 : current == 2 ? 4 : current <= 5 ? 3 : current <= 8 ? 2 : 1,
            ('I', false) => current <= 1 ? 6 : current <= 3 ? 5 : current <= 5 ? 4 : current <= 7 ? 3 : current == 8 ? 2 : 1,
            _ => 0,
        };
        return Math.Clamp(gain, 0, Math.Max(0, 10 - current));
    }

    public static int Tier(char list) => (list - 'A') / 3 + 1;
    public static int Tier(int level) => level <= 10 ? 1 : level <= 16 ? 2 : 3;
    static int TierStart(int tier) => tier == 1 ? FirstLevel : tier == 2 ? 11 : 17;
    static int TierEnd(int tier) => tier == 1 ? 10 : tier == 2 ? 16 : LastLevel;

    /// <summary>Puts the picks on the slots in the order chosen; a list above the next slot's tier waits for its own tier.</summary>
    public static List<Placed> Place(IEnumerable<char> lists)
    {
        var result = new List<Placed>();
        int next = FirstLevel;
        foreach (char list in lists)
        {
            if (list is < 'A' or > 'I') { result.Add(new Placed(list, 0, "There is no such legacy ability.")); continue; }
            int tier = Tier(list);
            int start = Math.Max(next, TierStart(tier));
            if (start > LastLevel) { result.Add(new Placed(list, 0, "No legacy ability slot is left for it.")); continue; }
            int here = Tier(start);
            int size = tier == here ? (list - 'A') % 3 + 1 : 1;
            int level = start + size - 1;
            if (level > TierEnd(here)) { result.Add(new Placed(list, 0, "Too few slots are left in that tier for it.")); continue; }
            result.Add(new Placed(list, level, ""));
            next = level + 1;
        }
        return result;
    }

    static string Cell(TwoDA t, int row, string column) => Array.IndexOf(t.Columns, column) >= 0 && t.Get(row, column) is { } s && s != "****" ? s.Trim() : "";

    static string Plain(string label) => new(label.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>
    /// Whether something carries the ability out. A SCRIPT row only fires <see cref="LegacyAbilities.Event"/>, which nothing answers yet,
    /// except the codes the engine does itself (<see cref="LegacyAbilities.Handles"/>): the rest stay listed and can't be chosen.
    /// </summary>
    public static bool Works(string kind, string param) => kind != "SCRIPT" || param == "speed" || LegacyAbilities.Handles(param);

    public static List<Ability> Abilities(World w)
    {
        var list = new List<Ability>();
        try
        {
            var t = w.Resources.TwoDA(AbilityTable);
            var spells = w.Resources.TwoDA("spells");
            var labels = Enumerable.Range(0, spells.RowCount).Select(r => Plain(spells.Get(r, "Label") ?? "")).ToHashSet();
            for (int r = 0; r < t.RowCount; r++)
            {
                string label = Cell(t, r, "Label"), letter = Cell(t, r, "List"), kind = Cell(t, r, "Kind");
                if (label.Length == 0 || letter.Length != 1) continue;
                string param = Cell(t, r, "Param1");
                list.Add(new Ability(r, label, Cell(t, r, "Name") is { Length: > 0 } n ? n : label, char.ToUpperInvariant(letter[0]), kind, param,
                    t.GetInt(r, "CL", 0), Cell(t, r, "Desc"), kind == "SPELL" ? labels.Contains(Plain(param)) : Works(kind, param)));
            }
        }
        catch (Exception) { list.Clear(); }
        return list;
    }

    public static List<Table> Tables(World w)
    {
        var list = new List<Table>();
        try
        {
            var t = w.Resources.TwoDA(CostTable);
            for (int r = 0; r < t.RowCount; r++)
            {
                string code = Cell(t, r, "Table");
                if (code.Length == 0) continue;
                var table = list.FirstOrDefault(x => x.Code == code);
                if (table == null) list.Add(table = new Table(code, Cell(t, r, "Name"), t.GetInt(r, "Least", 0), t.GetInt(r, "Lesser", 0), t.GetInt(r, "Greater", 0), []));
                int N(string column) => t.GetInt(r, column, 0);
                table.Levels.Add(new CostLevel(N("Level"), N("Attack"), N("Save"), N("OneSave"), N("Skill"), N("CasterLevel"), N("ManifesterLevel"), N("HitPoints"), N("SkillPoints"), N("PowerPoints"), N("SpellSlot")));
            }
        }
        catch (Exception) { list.Clear(); }
        return list;
    }

    /// <summary>A table with a single-save column asks which save it lowers.</summary>
    public static bool NeedsSave(Table t) => t.Levels.Any(l => l.OneSave > 0);

    /// <summary>One legacy item at most, PRC8's own or one unearthed.</summary>
    public static bool Has(World w, Creature c) => ForkLegacyCost.Has(c) || LegacyWeapons.Owned(w, c) != 0;

    /// <summary>Her own wearable items that could become a legacy item.</summary>
    public static List<Item> Candidates(World w, Creature maker) =>
        w.Inventory.AllItems(maker).Where(i => !i.IsDestroyed && !ForkItemLock.Locked(i) && Unfit(w, i).Length == 0).ToList();

    static string Unfit(World w, Item item)
    {
        if (IsRemains(item)) return "Those are the remains of a legacy item.";
        if (ItemEnchanting.KindOf(w, item) == null) return "That item can't become a legacy item.";
        if (item.Locals.Strings.GetValueOrDefault(RelicMaking.RelicLocal) is { Length: > 0 }) return "That item can't become a legacy item.";
        return LegacyAbilities.Slots(w, item).Count > 0 ? "That item is a legacy item already." : "";
    }

    /// <summary>Why this ability can't go on that kind of item, or empty.</summary>
    static string Unsuited(Ability a, ItemPricing.ItemKind kind)
    {
        bool defence = kind is ItemPricing.ItemKind.Armor or ItemPricing.ItemKind.Shield;
        return a.Param switch
        {
            "enh_weapon" when kind != ItemPricing.ItemKind.Weapon => "Only a weapon can take that ability.",
            "enh_armor" or "save_mind" when !defence => "Only armour or a shield can take that ability.",
            "deflect" when defence => "Armour and shields can't take that ability.",
            _ => "",
        };
    }

    /// <summary>The special abilities an enhancement slot may give on this item, by the bonus they are worth (+1 to +5).</summary>
    public static List<Special> Specials(World w, Item item)
    {
        var list = new List<Special>();
        var kind = ItemPricing.KindOf(w, item.BaseItem);
        if (kind is not (ItemPricing.ItemKind.Weapon or ItemPricing.ItemKind.Armor or ItemPricing.ItemKind.Shield)) return list;
        var have = Own(item);
        var before = ItemPricing.Price(w, item.BaseItem, have);
        foreach (var c in Inventory.ItemProperties.Choices(w, item.BaseItem, item))
        {
            if (c.Type == EnhancementType(kind) || (long)c.SubTypes.Length * c.CostValues.Length > 300) continue;
            foreach (int sub in c.SubTypes)
                foreach (int value in c.CostValues)
                {
                    string spec = $"{c.Type},{sub},{c.CostTable},{value},{c.ParamTable},{(c.ParamValues.Length > 0 ? c.ParamValues[0] : -1)}";
                    if (ItemEnchanting.Parse(spec) is not { } property) continue;
                    var after = ItemPricing.Price(w, item.BaseItem, have.Append(property));
                    int plus = after.Plus - before.Plus;
                    if (plus is >= 1 and <= 5 && after.Unpriced.Count == before.Unpriced.Count) list.Add(new Special(spec, plus));
                }
        }
        return list;
    }

    /// <summary>The item's own properties, without those its legacy put on it.</summary>
    static List<ItemProperty> Own(Item item) => item.Properties.Where(p => p.Valid && p.Tag != LegacyAbilities.PropertyTag).ToList();

    static int EnhancementType(ItemPricing.ItemKind kind) => kind == ItemPricing.ItemKind.Weapon ? 6 : 1;   // itempropdef: Enhancement Bonus, AC Bonus

    static int Worth(World w, Item item, string spec)
    {
        if (ItemEnchanting.Parse(spec) is not { } property) return 0;
        var own = Own(item);
        return Math.Max(0, ItemPricing.Price(w, item.BaseItem, own.Append(property)).Plus - ItemPricing.Price(w, item.BaseItem, own).Plus);
    }

    /// <summary>
    /// The plan for an item: a new legacy, or (when it is the maker's unearthed one already) more abilities for it. A choice of -1 on an
    /// enhancement ability takes the bonus; otherwise it is an index into <see cref="Specials"/>.
    /// </summary>
    public static Plan Evaluate(World w, Creature maker, uint itemId, string tableCode, IReadOnlyList<(int Row, int Choice)> wanted, int oneSave = 0)
    {
        var why = new List<string>();
        void Say(string m) { if (!why.Contains(m)) why.Add(m); }
        var item = w.Get<Item>(itemId);
        if (item == null || w.Inventory.Owner(item) != maker) { item = null; Say("Choose the item to become your legacy."); }
        bool adding = item != null && item == ItemOf(w, maker);
        if (adding) tableCode = maker.Locals.Strings.GetValueOrDefault(ForkLegacyCost.TableLocal, "");
        var table = Tables(w).FirstOrDefault(x => x.Code == tableCode);
        if (table == null) Say("Choose a table of personal costs.");
        if (!adding)
        {
            if (table != null && NeedsSave(table) && oneSave is < 1 or > 3) Say("Choose the saving throw the cost falls on.");
            if (Has(w, maker)) Say("You already have a legacy item.");
            else if (LegacyAbilities.ItemOf(w, maker) != null) Say("You are carrying another legacy item.");
            if (item != null && Unfit(w, item) is { Length: > 0 } unfit) Say(unfit);
        }
        if (item != null && ForkItemLock.Locked(item)) Say("That item is already being worked on.");

        var all = Abilities(w).ToDictionary(a => a.Row);
        var asked = wanted.Where(x => all.ContainsKey(x.Row)).ToList();
        var chosen = asked.Select(x => all[x.Row]).ToList();
        var have = adding ? LegacyAbilities.Slots(w, item!).Where(s => all.ContainsKey(s.Row)).ToList() : [];
        var placed = Place(have.Select(s => all[s.Row].List).Concat(chosen.Select(a => a.List))).Skip(have.Count).ToList();
        var taken = new HashSet<string>();
        var kind = item == null ? (ItemPricing.ItemKind?)null : ItemPricing.KindOf(w, item.BaseItem);

        // the item's enhancement bonus, and its effective bonus with the special abilities
        int enhancement = 0, effective = 0;
        if (item != null)
        {
            var own = Own(item);
            effective = ItemPricing.Price(w, item.BaseItem, own).Plus;
            enhancement = own.Where(p => p.Type == EnhancementType(kind!.Value)).Select(p => p.CostTableValue).DefaultIfEmpty(0).Max();
        }
        foreach (var slot in have)
        {
            var a = all[slot.Row];
            int stored = item!.Locals.Ints.GetValueOrDefault(LegacyAbilities.ChoiceLocal + slot.Index, -1);
            if (ChoiceKind(a).Length > 0) taken.Add($"{a.Label}:{stored}");
            else if (a.Param is "enh_weapon" or "enh_armor")
            {
                if (item.Locals.Strings.GetValueOrDefault(SpecialLocal + slot.Index) is { Length: > 0 } spec) effective += Worth(w, item, spec);
                else if (stored > enhancement) { effective += stored - enhancement; enhancement = stored; }
            }
            else if (a.Kind != "PROP") taken.Add(a.Label);
        }

        var picks = new List<(Ability, int)>();
        var notes = new List<string>();
        var values = new List<(int, string)>();
        var specials = item != null && asked.Any(x => x.Choice >= 0 && all[x.Row].Param is "enh_weapon" or "enh_armor") ? Specials(w, item) : [];
        for (int i = 0; i < chosen.Count; i++)
        {
            var a = chosen[i];
            picks.Add((a, placed[i].Level));
            if (placed[i].Problem.Length > 0) Say(placed[i].Problem);
            if (!a.Known) Say("Something it needs isn't in the game yet.");
            if (kind is { } k && Unsuited(a, k) is { Length: > 0 } bad) Say(bad);
            string note = "", written = "";
            int value = -1;
            if (ChoiceKind(a).Length > 0)
            {
                value = asked[i].Choice;
                if (value < 0) Say("Say which one each ability with a choice is for.");
                else if (!taken.Add($"{a.Label}:{value}")) Say("Choose a different one each time you take that ability.");
            }
            else if (a.Param is "enh_weapon" or "enh_armor")
            {
                int gain = EnhancementGain(a.List, a.Param == "enh_armor", effective);
                if (item == null) { }
                else if (gain == 0) Say("That enhancement can't raise the item any further.");
                else if (asked[i].Choice < 0)
                {
                    if (enhancement + gain > 5) Say("That would pass +5: choose a special ability instead.");
                    int was = effective;
                    enhancement = Math.Min(5, enhancement + gain);
                    effective += gain;
                    value = enhancement;
                    note = $"+{was} → +{effective}";
                }
                else if (asked[i].Choice >= specials.Count || specials[asked[i].Choice].Plus > gain) Say("That special ability is more than this slot gives.");
                else
                {
                    var special = specials[asked[i].Choice];
                    if (!SpecialsApplied) Say("The game can't give a special ability this way yet.");
                    note = $"+{effective} → +{effective += special.Plus}";
                    value = enhancement;   // the engine reads the enhancement bonus the item has after this slot
                    written = special.Spec;
                }
            }
            else if (a.Kind != "PROP" && !taken.Add(a.Label)) Say("That ability can only be chosen once.");
            notes.Add(note);
            values.Add((value, written));
        }
        if (chosen.Count == 0) Say("Choose the legacy abilities.");
        var levels = have.Select(s => s.Level).Concat(picks.Select(p => p.Item2)).Where(l => l > 0).ToList();
        int top = levels.Count == 0 ? 0 : levels.Max(l => Tier(l));
        int least = adding ? 0 : table?.Least ?? 0, lesser = top >= 2 ? table?.Lesser ?? 0 : 0, greater = top >= 3 ? table?.Greater ?? 0 : 0;
        if (table != null && maker.Gold < least) Say($"You need {least} gold.");
        return new Plan(picks, least, lesser, greater, why, notes, values);
    }

    // ------------------------------------------------------------------ the rituals

    /// <summary>
    /// The least ritual: pays for it, writes the plan on the item and takes on the table's costs. For one's unearthed item it only adds
    /// the new abilities. "" or why not.
    /// </summary>
    public static string Perform(World w, Creature c, uint itemId, string tableCode, IReadOnlyList<(int Row, int Choice)> wanted, int oneSave)
    {
        var plan = Evaluate(w, c, itemId, tableCode, wanted, oneSave);
        if (plan.Problems.Count > 0) return plan.Problems[0];
        var item = w.Get<Item>(itemId)!;
        bool adding = item == ItemOf(w, c);
        int start = adding ? LegacyAbilities.Slots(w, item).Count : 0;
        if (!adding)
        {
            DropRituals(c);                                  // a destroyed legacy may have left them behind
            if (ForkLegacyCost.Begin(w, c, item, tableCode, oneSave) is { Length: > 0 } refused) return refused;
            if (plan.Least > 0) w.Inventory.ChangeGold(c, -plan.Least);
        }
        for (int i = 0; i < plan.Picks.Count; i++)
        {
            var (ability, level) = plan.Picks[i];
            var (value, spec) = plan.Values[i];
            int n = start + i + 1;
            Write(item, LegacyAbilities.AbilityLocal + n, ability.Row);
            Write(item, LegacyAbilities.LevelLocal + n, level);
            if (value >= 0) Write(item, LegacyAbilities.ChoiceLocal + n, value);
            if (spec.Length > 0) Write(item, SpecialLocal + n, spec);
        }
        Write(item, LegacyAbilities.CountLocal, start + plan.Picks.Count);
        if (!adding)
        {
            KeepRemains(item);
            c.Feats.Add(LegacyWeapons.FeatLeast);
        }
        w.MarkChanged(c);
        LegacyAbilities.Apply(w, c);
        return "";
    }

    // ------------------------------------------------------------------ destroyed and reforged (ch.1)

    /// <summary>On the remains: the highest ritual its owner had done, the plan's length, the table, the owner and the save of the cost.</summary>
    public const string BrokenLocal = "OW_LEG_BROKEN", BrokenCount = "OW_LEG_BROKEN_N", BrokenTable = "OW_LEG_BROKEN_TABLE",
        BrokenOwner = "OW_LEG_BROKEN_OWNER", BrokenSave = "OW_LEG_BROKEN_SAVE", RemainsFlag = "OW_LEG_REMAINS";

    public static bool IsRemains(Item item) => item.Locals.Ints.GetValueOrDefault(BrokenLocal) > 0;

    /// <summary>A legacy item leaves something behind when destroyed.</summary>
    static void KeepRemains(Item item)
    {
        if (item.Locals.Ints.GetValueOrDefault(Combat.ForkSunder.KeepRemainsLocal) != 0) return;
        Write(item, Combat.ForkSunder.KeepRemainsLocal, 1);
        Write(item, RemainsFlag, 1);
    }

    /// <summary>
    /// An unearthed legacy item is destroyed and its remains stay: the owner loses the connection as by giving it up (costs back,
    /// rituals' prices not), and the plan is kept on the remains for a reforging. Called as the item breaks.
    /// </summary>
    public static void Broken(World w, Item item)
    {
        var persistence = w.System<Persistence.PersistenceSystem>();
        if (item.Locals.Strings.GetValueOrDefault(ForkLegacyCost.OwnerLocal) is not { Length: > 0 } owner) return;
        if (persistence.ByUuid(owner) is not Creature c || ItemOf(w, c) != item) return;
        bool Done(int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);
        int tier = Done(LegacyWeapons.FeatGreater) ? 3 : Done(LegacyWeapons.FeatLesser) ? 2 : 1;
        string table = c.Locals.Strings.GetValueOrDefault(ForkLegacyCost.TableLocal, "");
        int save = c.Locals.Ints.GetValueOrDefault(ForkLegacyCost.WhichSave);
        var slots = LegacyAbilities.Slots(w, item);
        var ints = new List<(string Name, int Value)>();
        var strings = new List<(string Name, string Value)> { (BrokenTable, table), (BrokenOwner, owner) };
        foreach (var (n, _, _) in slots)
        {
            foreach (var name in new[] { LegacyAbilities.AbilityLocal + n, LegacyAbilities.LevelLocal + n, LegacyAbilities.ChoiceLocal + n })
                if (item.Locals.Ints.TryGetValue(name, out int v)) ints.Add((name, v));
            if (item.Locals.Strings.GetValueOrDefault(SpecialLocal + n) is { Length: > 0 } spec) strings.Add((SpecialLocal + n, spec));
        }
        Strip(w, c, item);
        ForkLegacyCost.Abandon(w, c);
        DropRituals(c);
        foreach (var (name, v) in ints) Write(item, name, v);
        foreach (var (name, v) in strings) Write(item, name, v);
        Write(item, BrokenLocal, tier);
        Write(item, BrokenCount, slots.Count);
        Write(item, BrokenSave, save);
        LegacyAbilities.Apply(w, c);
        w.Output?.SendMessage(c, "Your legacy item is destroyed. Its remains can be repaired and reforged.");
        w.MarkChanged(c);
    }

    /// <summary>The ritual that binds remains again: the owner redoes the highest one done; anyone else only the least.</summary>
    public static LegacyWeapons.Ritual? Reforging(World w, Creature c, Item item)
    {
        if (!IsRemains(item)) return null;
        var table = Tables(w).FirstOrDefault(x => x.Code == item.Locals.Strings.GetValueOrDefault(BrokenTable, ""));
        if (table == null) return null;
        int tier = FormerOwner(w, c, item) ? item.Locals.Ints.GetValueOrDefault(BrokenLocal) : 1;
        int cost = tier == 1 ? table.Least : tier == 2 ? table.Lesser : table.Greater;
        var why = new List<string>();
        if (Has(w, c)) why.Add("You already have a legacy item.");
        else if (LegacyAbilities.ItemOf(w, c) != null) why.Add("You are carrying another legacy item.");
        if (w.Inventory.Owner(item) != c) why.Add("You need your legacy item with you.");
        if (Known(w, c, item) < 2) why.Add("Study the remains first.");
        if (Combat.ForkSunder.Ruined(item)) why.Add("Repair the remains first.");
        if (c.Gold < cost) why.Add($"You need {cost} gold.");
        return new LegacyWeapons.Ritual(tier, cost, why);
    }

    // ---- knowing the remains (Weapons of Legacy ch.1): the former owner does; anyone else needs a Knowledge (history) or
    // bardic knowledge check to learn what they are, and a second one to learn the least ritual.

    /// <summary>The book takes the DC from each item's own history, which one's own legacy has none of; a module may set it on the item.</summary>
    public const int ResearchDC = 20;
    public const string ResearchDcLocal = "OW_LEG_DC";
    /// <summary>Remains int + character uuid: 1 knows what they are, 2 knows the least ritual too.</summary>
    public const string KnownLocal = "OW_LEG_KNOWN_";
    /// <summary>Remains int + character uuid: the bonus a check failed with; it is tried again only with a higher one.</summary>
    public const string StudiedLocal = "OW_LEG_STUDIED_";
    const int BardicKnowledge = 197;

    public static int Known(World w, Creature c, Item item) =>
        FormerOwner(w, c, item) ? 2 : item.Locals.Ints.GetValueOrDefault(KnownLocal + w.System<Persistence.PersistenceSystem>().GetUuid(c));

    /// <summary>The skill the character studies with and its bonus; null with neither the knowledge nor bardic knowledge.</summary>
    static (int Skill, int Bonus)? Research(World w, Creature c)
    {
        var skills = w.System<Skills.SkillSystem>();
        int history = w.Resources.TwoDA("skills").Find("Label", "KnowHistory");
        var ways = new List<int>();
        if (history >= 0 && skills.CanUse(c, history)) ways.Add(history);
        if (history < 0 || CreatureRules.HasFeat(w, c, BardicKnowledge, ignoreUses: true)) ways.Add(Skills.SkillIds.Lore);
        return ways.Count == 0 ? null : ways.Select(s => (s, skills.Bonus(c, s))).MaxBy(x => x.Item2);
    }

    /// <summary>Why the character can't study these remains now; empty when a check may be made.</summary>
    public static List<string> StudyProblems(World w, Creature c, Item item)
    {
        var why = new List<string>();
        if (w.Inventory.Owner(item) != c) why.Add("You need your legacy item with you.");
        if (c.InCombat || c.IsDead) why.Add("You can't do that now.");
        if (Research(w, c) is not { } way) why.Add("You need ranks in Knowledge (history), or bardic knowledge.");
        else if (item.Locals.Ints.TryGetValue(StudiedLocal + w.System<Persistence.PersistenceSystem>().GetUuid(c), out int was) && way.Bonus <= was)
            why.Add("You can study these again once your knowledge has grown.");
        return why;
    }

    /// <summary>Studies remains: what they are first, then their least ritual. "" once the checks are made, or why none could be.</summary>
    public static string Study(World w, Creature c, Item item)
    {
        if (!IsRemains(item)) return "Those aren't the remains of a legacy item.";
        int known = Known(w, c, item);
        if (known >= 2) return "You already know these remains and their ritual.";
        if (StudyProblems(w, c, item) is [var first, ..]) return first;
        var way = Research(w, c)!.Value;
        string uuid = w.System<Persistence.PersistenceSystem>().GetUuid(c);
        int dc = item.Locals.Ints.GetValueOrDefault(ResearchDcLocal, ResearchDC);
        while (known < 2)
        {
            if (!w.System<Skills.SkillSystem>().Check(c, way.Skill, dc).Success) break;
            known++;
        }
        if (known > 0) Write(item, KnownLocal + uuid, known);
        if (known < 2) Write(item, StudiedLocal + uuid, way.Bonus);
        w.Output?.SendMessage(c, known >= 2 ? "You learn what these remains are, and their least ritual."
            : known == 1 ? "You learn what these remains are, but not yet their ritual." : "The remains tell you nothing yet.");
        w.MarkChanged(c);
        return "";
    }

    public static bool FormerOwner(World w, Creature c, Item item) =>
        item.Locals.Strings.GetValueOrDefault(BrokenOwner, "") == w.System<Persistence.PersistenceSystem>().GetUuid(c);

    /// <summary>Reforges repaired remains. <paramref name="oneSave"/> only matters to a new owner with a single-save table. "" or why not.</summary>
    public static string Reforge(World w, Creature c, Item item, int oneSave)
    {
        if (Reforging(w, c, item) is not { } ritual) return "Those aren't the remains of a legacy item.";
        if (ritual.Problems.Count > 0) return ritual.Problems[0];
        string table = item.Locals.Strings[BrokenTable];
        if (FormerOwner(w, c, item)) oneSave = item.Locals.Ints.GetValueOrDefault(BrokenSave);
        DropRituals(c);
        if (ForkLegacyCost.Begin(w, c, item, table, oneSave) is { Length: > 0 } refused) return refused;
        if (ritual.Cost > 0) w.Inventory.ChangeGold(c, -ritual.Cost);
        Write(item, LegacyAbilities.CountLocal, item.Locals.Ints.GetValueOrDefault(BrokenCount));
        foreach (var name in new[] { BrokenLocal, BrokenCount, BrokenSave }) { item.Locals.Ints.Remove(name); item.Locals.Touch(name); }
        foreach (var name in new[] { BrokenTable, BrokenOwner }) { item.Locals.Strings.Remove(name); item.Locals.Touch(name); }
        KeepRemains(item);
        for (int tier = 1; tier <= ritual.Tier; tier++) c.Feats.Add(LegacyWeapons.FeatLeast + tier - 1);
        w.MarkChanged(c);
        LegacyAbilities.Apply(w, c);
        return "";
    }

    /// <summary>
    /// Ends remains for good: the item's least ritual is performed and paid in full, as for a reforging, and the remains are
    /// destroyed past recovery. They need no repair and no bond forms. Null when the item is not remains.
    /// </summary>
    public static LegacyWeapons.Ritual? Destroying(World w, Creature c, Item item)
    {
        if (!IsRemains(item)) return null;
        var table = Tables(w).FirstOrDefault(x => x.Code == item.Locals.Strings.GetValueOrDefault(BrokenTable, ""));
        if (table == null) return null;
        var why = new List<string>();
        if (c.InCombat || c.IsDead) why.Add("You can't do that now.");
        if (w.Inventory.Owner(item) != c) why.Add("You need your legacy item with you.");
        if (Known(w, c, item) < 2) why.Add("Study the remains first.");
        if (c.Gold < table.Least) why.Add($"You need {table.Least} gold.");
        return new LegacyWeapons.Ritual(1, table.Least, why);
    }

    /// <summary>Performs <see cref="Destroying"/>. "" or why not.</summary>
    public static string DestroyRemains(World w, Creature c, Item item)
    {
        if (Destroying(w, c, item) is not { } ritual) return "Those aren't the remains of a legacy item.";
        if (ritual.Problems.Count > 0) return ritual.Problems[0];
        if (ritual.Cost > 0) w.Inventory.ChangeGold(c, -ritual.Cost);
        w.Inventory.DestroyItem(item);
        w.Output?.SendMessage(c, "The remains are destroyed for good.");
        w.MarkChanged(c);
        return "";
    }

    static void Write(Item item, string name, string value)
    {
        item.Locals.Strings[name] = value;
        item.Locals.Touch(name);
    }

    static void Write(Item item, string name, int value)
    {
        item.Locals.Ints[name] = value;
        item.Locals.Touch(name);
    }

    static void DropRituals(Creature c) => c.Feats.RemoveAll(f => f is >= LegacyWeapons.FeatLeast and <= LegacyWeapons.FeatGreater);

    /// <summary>The unearthed legacy item of the character, wherever it is; null when there is none.</summary>
    public static Item? ItemOf(World w, Creature c) =>
        ForkLegacyCost.Has(c) ? w.System<Persistence.PersistenceSystem>().ByUuid(c.Locals.Strings.GetValueOrDefault(ForkLegacyCost.ItemLocal, "")) as Item : null;

    /// <summary>The next ritual of an unearthed item: only up to the highest tier it has abilities in.</summary>
    public static LegacyWeapons.Ritual? Next(World w, Creature c)
    {
        if (ItemOf(w, c) is not { } item) return null;
        var table = Tables(w).FirstOrDefault(x => x.Code == c.Locals.Strings.GetValueOrDefault(ForkLegacyCost.TableLocal, ""));
        if (table == null) return null;
        bool Done(int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);
        int tier = Done(LegacyWeapons.FeatGreater) ? 4 : Done(LegacyWeapons.FeatLesser) ? 3 : Done(LegacyWeapons.FeatLeast) ? 2 : 1;
        if (tier > LegacyAbilities.Slots(w, item).Select(s => Tier(s.Level)).DefaultIfEmpty(0).Max()) return null;
        int cost = tier == 1 ? table.Least : tier == 2 ? table.Lesser : table.Greater;
        if (tier == 2 && Done(LegacyAbilities.FeatFreeLesser) || tier == 3 && Done(LegacyAbilities.FeatFreeGreater)) cost = 0;
        var why = new List<string>();
        if (w.Inventory.Owner(item) != c) why.Add("You need your legacy item with you.");
        if (c.Gold < cost) why.Add($"You need {cost} gold.");
        return new LegacyWeapons.Ritual(tier, cost, why);
    }

    /// <summary>The lesser or greater ritual of an unearthed item. "" or why not.</summary>
    public static string PerformNext(World w, Creature c)
    {
        if (Next(w, c) is not { } next) return "Every ritual of this weapon is done.";
        if (next.Problems.Count > 0) return next.Problems[0];
        if (next.Cost > 0) w.Inventory.ChangeGold(c, -next.Cost);
        c.Feats.Add(LegacyWeapons.FeatLeast + next.Tier - 1);
        w.MarkChanged(c);
        LegacyAbilities.Apply(w, c);
        return "";
    }

    /// <summary>Gives up an unearthed legacy: the abilities end, every personal cost comes back, the item is ordinary again. "" or why not.</summary>
    public static string Abandon(World w, Creature c)
    {
        if (!ForkLegacyCost.Has(c)) return "You have no such legacy to give up.";
        if (c.InCombat || c.IsDead) return "You can't do that now.";
        if (c.Gold < AbandonGold) return $"You need {AbandonGold} gold.";
        var item = ItemOf(w, c);
        w.Inventory.ChangeGold(c, -AbandonGold);
        if (item != null) Strip(w, c, item);
        ForkLegacyCost.Abandon(w, c);
        DropRituals(c);
        LegacyAbilities.Apply(w, c);                     // with no legacy item left, takes off what it hung on the character
        double seconds = AbandonHours * (double)w.Clock.HourMs / 1000.0;
        w.SkipTime(seconds);
        w.Clock.Advance(seconds);
        w.MarkChanged(c);
        return "";
    }

    static void Strip(World w, Creature c, Item item)
    {
        var effects = w.System<EffectSystem>();
        var lasting = LegacyAbilities.Slots(w, item).Select(s => LegacyAbilities.Read(w, s.Row))
            .Where(a => a is { Kind: "SPELL", PerDay: -1 }).Select(a => LegacyAbilities.SpellOf(w, a!.Param1)).Where(s => s >= 0).ToHashSet();
        foreach (var e in c.Effects.Where(x => x.Creator == c.Id && lasting.Contains(x.SpellId)).ToList()) effects.RemoveOnly(c, e);
        foreach (var p in item.Properties.Where(p => p.Tag == LegacyAbilities.PropertyTag).ToList()) effects.RemoveItemProperty(item, p);
        if (item.Locals.Ints.GetValueOrDefault(RemainsFlag) != 0) { item.Locals.Ints.Remove(Combat.ForkSunder.KeepRemainsLocal); item.Locals.Touch(Combat.ForkSunder.KeepRemainsLocal); }
        // what its abilities brought into the world goes with them
        if (LegacyAbilities.IsMounted(item)) ForkOwnedMounts.Dismiss(w, c, item.Locals.Ints[LegacyAbilities.MountedLocal]);
        foreach (var companion in w.AllObjects.OfType<Creature>().Where(x => x.Master == c.Id && !x.IsDestroyed && x.Locals.Ints.GetValueOrDefault(LegacyAbilities.CompanionLocal) > 0).ToList())
            w.Destroy(companion);
        bool mind = LegacyAbilities.Slots(w, item).Any(s => LegacyAbilities.Read(w, s.Row) is { Kind: "SCRIPT", Param1: "sentient" });
        string[] minds =
        [
            LegacyAbilities.ItemIntLocal, LegacyAbilities.ItemWisLocal, LegacyAbilities.ItemChaLocal, LegacyAbilities.ItemLawLocal, LegacyAbilities.ItemGoodLocal,
            LegacyAbilities.ItemEgoLocal, LegacyAbilities.ItemMasterLocal, LegacyAbilities.ItemTriedLocal, LegacyAbilities.ItemWarnedLocal,
        ];
        bool Ours(string name) => name.StartsWith("OW_LEG_", StringComparison.Ordinal) || mind && minds.Contains(name);
        foreach (var name in item.Locals.Ints.Keys.Where(Ours).ToList()) { item.Locals.Ints.Remove(name); item.Locals.Touch(name); }
        foreach (var name in item.Locals.Floats.Keys.Where(Ours).ToList()) { item.Locals.Floats.Remove(name); item.Locals.Touch(name); }
        foreach (var name in item.Locals.Strings.Keys.Where(Ours).ToList()) { item.Locals.Strings.Remove(name); item.Locals.Touch(name); }
    }
}
