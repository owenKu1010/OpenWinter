using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Unearthing one's own legacy item (自制传古物品; Weapons of Legacy ch.4): the maker picks one of her items, a table of personal costs
/// (fork_legacy_cost.2da, tables 4-1 to 4-10, with the three rituals' prices) and her abilities from lists A to I (fork_legacy_ability.2da).
/// A character has eighteen slots at most: levels 5–10 (least), 11–16 (lesser), 17–20 (greater). In its own tier a list A/D/G ability takes
/// one slot, B/E/H two, C/F/I three (the ability comes at the last of them); an ability of a lower tier takes one. The plan is fixed at
/// the least ritual; the engine applies the abilities (<see cref="LegacyAbilities"/>) and the costs (<see cref="ForkLegacyCost"/>).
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

    public sealed record Plan(List<(Ability Ability, int Level)> Picks, int Least, int Lesser, int Greater, List<string> Problems, List<string> Notes);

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

    public static Plan Evaluate(World w, Creature maker, uint itemId, string tableCode, IReadOnlyList<(int Row, int Choice)> wanted, int oneSave = 0)
    {
        var why = new List<string>();
        void Say(string m) { if (!why.Contains(m)) why.Add(m); }
        var item = w.Get<Item>(itemId);
        if (item == null || w.Inventory.Owner(item) != maker) { item = null; Say("Choose the item to become your legacy."); }
        var table = Tables(w).FirstOrDefault(x => x.Code == tableCode);
        if (table == null) Say("Choose a table of personal costs.");
        if (table != null && NeedsSave(table) && oneSave is < 1 or > 3) Say("Choose the saving throw the cost falls on.");
        if (Has(w, maker)) Say("You already have a legacy item.");
        else if (LegacyAbilities.ItemOf(w, maker) != null) Say("You are carrying another legacy item.");
        if (item != null && ForkItemLock.Locked(item)) Say("That item is already being worked on.");
        else if (item != null && Unfit(w, item) is { Length: > 0 } unfit) Say(unfit);
        var all = Abilities(w).ToDictionary(a => a.Row);
        var asked = wanted.Where(x => all.ContainsKey(x.Row)).ToList();
        var chosen = asked.Select(x => all[x.Row]).ToList();
        var placed = Place(chosen.Select(a => a.List));
        var picks = new List<(Ability, int)>();
        var taken = new HashSet<string>();
        var kind = item == null ? (ItemPricing.ItemKind?)null : ItemPricing.KindOf(w, item.BaseItem);
        var notes = new List<string>();
        int bonus = item == null ? 0 : ItemPricing.Price(w, item.BaseItem, item.Properties.Where(p => p.Valid)).Plus;
        for (int i = 0; i < chosen.Count; i++)
        {
            var a = chosen[i];
            picks.Add((a, placed[i].Level));
            if (placed[i].Problem.Length > 0) Say(placed[i].Problem);
            if (!a.Known) Say("Something it needs isn't in the game yet.");
            if (kind is { } k && Unsuited(a, k) is { Length: > 0 } bad) Say(bad);
            string note = "";
            if (ChoiceKind(a).Length > 0)
            {
                if (asked[i].Choice < 0) Say("Say which one each ability with a choice is for.");
                else if (!taken.Add($"{a.Label}:{asked[i].Choice}")) Say("Choose a different one each time you take that ability.");
            }
            else if (a.Param is "enh_weapon" or "enh_armor")
            {
                int gain = EnhancementGain(a.List, a.Param == "enh_armor", bonus);
                if (item != null && gain == 0) Say("That enhancement can't raise the item any further.");
                else if (item != null) note = $"+{bonus} → +{bonus += gain}";
            }
            else if (a.Kind != "PROP" && !taken.Add(a.Label)) Say("That ability can only be chosen once.");
            notes.Add(note);
        }
        if (chosen.Count == 0) Say("Choose the legacy abilities.");
        int top = picks.Count == 0 ? 0 : picks.Max(p => p.Item2 == 0 ? 0 : Tier(p.Item2));
        int least = table?.Least ?? 0, lesser = top >= 2 ? table?.Lesser ?? 0 : 0, greater = top >= 3 ? table?.Greater ?? 0 : 0;
        if (table != null && maker.Gold < least) Say($"You need {least} gold.");
        return new Plan(picks, least, lesser, greater, why, notes);
    }

    // ------------------------------------------------------------------ the rituals

    /// <summary>The least ritual: pays for it, writes the plan on the item and takes on the table's costs. "" or why not.</summary>
    public static string Perform(World w, Creature c, uint itemId, string tableCode, IReadOnlyList<(int Row, int Choice)> wanted, int oneSave)
    {
        var plan = Evaluate(w, c, itemId, tableCode, wanted, oneSave);
        if (plan.Problems.Count > 0) return plan.Problems[0];
        var item = w.Get<Item>(itemId)!;
        DropRituals(c);                                  // a destroyed legacy may have left them behind
        if (ForkLegacyCost.Begin(w, c, item, tableCode, oneSave) is { Length: > 0 } refused) return refused;
        if (plan.Least > 0) w.Inventory.ChangeGold(c, -plan.Least);
        var rows = wanted.Where(x => Abilities(w).Any(a => a.Row == x.Row)).ToList();
        int bonus = ItemPricing.Price(w, item.BaseItem, item.Properties.Where(p => p.Valid)).Plus;
        for (int i = 0; i < plan.Picks.Count; i++)
        {
            var (ability, level) = plan.Picks[i];
            int choice = ChoiceKind(ability).Length > 0 ? rows[i].Choice : -1;
            // an enhancement pick keeps the bonus it brings the item to (a weapon or armour enhancement stops at +5)
            if (ability.Param is "enh_weapon" or "enh_armor")
                choice = Math.Min(5, bonus += EnhancementGain(ability.List, ability.Param == "enh_armor", bonus));
            Write(item, LegacyAbilities.AbilityLocal + (i + 1), ability.Row);
            Write(item, LegacyAbilities.LevelLocal + (i + 1), level);
            if (choice >= 0) Write(item, LegacyAbilities.ChoiceLocal + (i + 1), choice);
        }
        Write(item, LegacyAbilities.CountLocal, plan.Picks.Count);
        c.Feats.Add(LegacyWeapons.FeatLeast);
        w.MarkChanged(c);
        LegacyAbilities.Apply(w, c);
        return "";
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
