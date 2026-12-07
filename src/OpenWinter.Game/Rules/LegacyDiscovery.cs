using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Unearthing one's own legacy item (自制传古物品; Weapons of Legacy ch.4): the maker picks one of her items, a table of personal costs
/// (fork_legacy_cost.2da, tables 4-1 to 4-10, with the three rituals' prices) and her abilities from lists A to I (fork_legacy_ability.2da).
/// A character has eighteen slots at most: levels 5–10 (least), 11–16 (lesser), 17–20 (greater). In its own tier a list A/D/G ability takes
/// one slot, B/E/H two, C/F/I three (the ability comes at the last of them); an ability of a lower tier takes one. Here the plan is only
/// checked and priced: the rituals can't be completed until the engine applies the abilities and the costs (interfaces 694 and 697).
/// </summary>
public static class LegacyDiscovery
{
    public const string AbilityTable = "fork_legacy_ability", CostTable = "fork_legacy_cost";
    public const int FirstLevel = 5, LastLevel = 20;

    /// <summary>False until the engine can apply legacy abilities and personal costs.</summary>
    public static readonly bool EngineReady = false;

    public sealed record Ability(int Row, string Label, string Name, char List, string Kind, string Param, int CasterLevel, string Text, bool Known);
    public sealed record CostLevel(int Level, int Attack, int Save, int OneSave, int Skill, int CasterLevel, int ManifesterLevel, int HitPoints, int SkillPoints, int PowerPoints, int SpellSlot);
    public sealed record Table(string Code, string Name, int Least, int Lesser, int Greater, List<CostLevel> Levels);

    /// <summary>A pick put on its slot: the level it comes at, 0 when it doesn't fit.</summary>
    public sealed record Placed(char List, int Level, string Problem);

    public sealed record Plan(List<(Ability Ability, int Level)> Picks, int Least, int Lesser, int Greater, List<string> Problems);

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
                    t.GetInt(r, "CL", 0), Cell(t, r, "Desc"), kind != "SPELL" || labels.Contains(Plain(param))));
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

    /// <summary>Her own items that could become a legacy item: any that isn't locked by work in hand.</summary>
    public static List<Item> Candidates(World w, Creature maker) =>
        w.Inventory.AllItems(maker).Where(i => !i.IsDestroyed && !ForkItemLock.Locked(i)).ToList();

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

    public static Plan Evaluate(World w, Creature maker, uint itemId, string tableCode, IReadOnlyList<int> rows)
    {
        var why = new List<string>();
        void Say(string m) { if (!why.Contains(m)) why.Add(m); }
        var item = w.Get<Item>(itemId);
        if (item == null || w.Inventory.Owner(item) != maker) { item = null; Say("Choose the item to become your legacy."); }
        var table = Tables(w).FirstOrDefault(x => x.Code == tableCode);
        if (table == null) Say("Choose a table of personal costs.");
        if (LegacyWeapons.Owned(w, maker) != 0) Say("You already have a legacy item.");
        var all = Abilities(w).ToDictionary(a => a.Row);
        var chosen = rows.Where(all.ContainsKey).Select(r => all[r]).ToList();
        var placed = Place(chosen.Select(a => a.List));
        var picks = new List<(Ability, int)>();
        var taken = new HashSet<string>();
        var kind = item == null ? (ItemPricing.ItemKind?)null : ItemPricing.KindOf(w, item.BaseItem);
        for (int i = 0; i < chosen.Count; i++)
        {
            var a = chosen[i];
            picks.Add((a, placed[i].Level));
            if (placed[i].Problem.Length > 0) Say(placed[i].Problem);
            if (!a.Known) Say("Something it needs isn't in the game yet.");
            if (kind is { } k && Unsuited(a, k) is { Length: > 0 } bad) Say(bad);
            if (a.Kind != "PROP" && !taken.Add(a.Label)) Say("That ability can only be chosen once.");
        }
        if (chosen.Count == 0) Say("Choose the legacy abilities.");
        int top = picks.Count == 0 ? 0 : picks.Max(p => p.Item2 == 0 ? 0 : Tier(p.Item2));
        int least = table?.Least ?? 0, lesser = top >= 2 ? table?.Lesser ?? 0 : 0, greater = top >= 3 ? table?.Greater ?? 0 : 0;
        if (table != null && maker.Gold < least) Say($"You need {least} gold.");
        if (!EngineReady) Say("The game can't apply a legacy's abilities and costs yet, so the ritual can't be done.");
        return new Plan(picks, least, lesser, greater, why);
    }
}
