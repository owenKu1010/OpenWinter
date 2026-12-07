using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Bind Elemental (束缚元素; Eberron Campaign Setting p.265, ch.10 "武器属性" and "盔甲属性"): the maker binds an elemental into one of her own weapons or armours
/// with a Khyber dragonshard, and the item gets the property of that elemental (the interface 582, ForkElemBound, reads it from the item's OW_ELEMBOUND;
/// fork_elembound.2da, whose K2 columns here are Bonus, for a weapon, and Gold, for armour). A weapon's price is that of a bonus of the stated size
/// (2,000 gp × bonus squared) on a masterwork weapon; an armour's price is the sum the book states. The maker pays half in gold, 1/25 in XP, a day for
/// each 1,000 gp. Wants the feat Bind Elemental, the caster level of the property (9 or 11), and the spell Lesser Planar Binding for a weapon or Planar
/// Binding for armour. Not done: the vehicles, the Charisma contest with the elemental (the spell stands in for it), the properties the engine can't give
/// yet (they have no row until it can).
/// </summary>
public static class ElementBindMaking
{
    public const string FeatLabel = "ZH_BindElemental";
    public const int WeaponBonusGold = 2000;

    public sealed record Property(string Label, string Name, bool Armor, int Price, int CasterLevel);

    public sealed record Plan(decimal Market, int MasterworkGold, int Gold, int Xp, int Days, int CasterLevel, List<int[]> Groups, List<int[]> Missing, List<string> Problems);

    public static List<Property> Properties(World w)
    {
        var list = new List<Property>();
        try
        {
            var t = w.Resources.TwoDA(ForkElemBound.Table);
            for (int r = 0; r < t.RowCount; r++)
            {
                if (t.Get(r, "Label") is not { Length: > 0 } label) continue;
                bool armor = t.Get(r, "Kind").Trim().Equals("armor", StringComparison.OrdinalIgnoreCase);
                int price = armor ? t.GetInt(r, "Gold", 0) : t.GetInt(r, "Bonus", 0) is > 0 and var b ? b * b * WeaponBonusGold : 0;
                if (price <= 0) continue;
                list.Add(new Property(label, t.Get(r, "Name") is { Length: > 0 } n && n != "****" ? n : label, armor, price, t.GetInt(r, "CL", armor ? 11 : 9)));
            }
        }
        catch (Exception) { list.Clear(); }
        return list;
    }

    /// <summary>Her own weapons and armours the maker could bind into: not bound already, not locked.</summary>
    public static List<Item> Candidates(World w, Creature maker) =>
        w.Inventory.AllItems(maker).Where(i => !i.IsDestroyed && !ForkItemLock.Locked(i) && i.Locals.Strings.GetValueOrDefault(ForkElemBound.Local, "").Length == 0
            && ItemPricing.KindOf(w, i.BaseItem) is ItemPricing.ItemKind.Weapon or ItemPricing.ItemKind.Armor).ToList();

    static bool HasFeat(World w, Creature maker)
    {
        int row = w.Resources.TwoDA("feat").Find("LABEL", FeatLabel);
        return row >= 0 && CreatureRules.HasFeat(w, maker, row);
    }

    static int SpellRowOf(World w, string label) => w.Resources.TwoDA("spells").Find("Label", label);

    public static Plan Evaluate(World w, Creature maker, uint itemId, string label)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (w.Get<Item>(itemId) is not { } item || w.Inventory.Owner(item) != maker) { why.Add("The item has to be yours."); return new Plan(0, 0, 0, 0, 0, 0, none, none, why); }
        if (Properties(w).FirstOrDefault(p => p.Label == label) is not { } prop) { why.Add("Choose the elemental to bind."); return new Plan(0, 0, 0, 0, 0, 0, none, none, why); }
        if (Candidates(w, maker).All(i => i != item)) why.Add("That item can't have an elemental bound into it.");
        var kind = ItemPricing.KindOf(w, item.BaseItem);
        if (prop.Armor != (kind == ItemPricing.ItemKind.Armor)) why.Add("That elemental can't be bound into this kind of item.");
        int mw = ItemEnchanting.NeedsMasterwork(w, item) ? ItemEnchanting.MasterworkGold(w, item) : 0;
        var q = ItemCrafting.Cost(prop.Price, s);
        q = ItemCrafting.ForMaker(w, maker, q with { Gold = q.Gold + mw });
        int cl = ItemEnchanting.MakerCasterLevel(w, maker);
        if (s.NeedFeat && !HasFeat(w, maker)) why.Add("You don't have the feat to make this.");
        if (s.NeedCasterLevel && cl < Math.Max(9, prop.CasterLevel)) why.Add($"This needs caster level {Math.Max(9, prop.CasterLevel)}.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        var groups = new List<int[]>();
        if (SpellRowOf(w, prop.Armor ? "Planar_Binding" : "Lesser_Planar_Binding") is >= 0 and var sp) groups.Add([sp]);
        var missing = groups.Where(g => !w.System<ItemCreationJobs>().CanCast(maker, g[0])).ToList();
        if (missing.Count > 0) why.Add("A spell it needs isn't at hand.");
        return new Plan(prop.Price, mw, q.Gold, q.Xp, q.Days, prop.CasterLevel, groups, missing, why);
    }

    public static bool Begin(World w, Creature maker, uint itemId, string label)
    {
        var plan = Evaluate(w, maker, itemId, label);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var item = w.Get<Item>(itemId)!;
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Groups.Select(g => string.Join(',', g)));
        if (plan.Groups.Count > 0 && !jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell it needs isn't at hand."); return false; }
        if (plan.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Gold);
        if (plan.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Xp);
        var job = new ItemCreationJobs.Job
        {
            Maker = maker.Id, Kind = (int)CraftKind.ElementBind, CasterLevel = Math.Max(plan.CasterLevel, ItemEnchanting.MakerCasterLevel(w, maker)), Days = plan.Days, Done = 1,
            StartMs = w.Clock.TotalMs, Item = item.Id, Props = label, Groups = groups, MasterworkRow = plan.MasterworkGold > 0 ? ItemEnchanting.MasterworkRow(w) : -1,
        };
        if (plan.Days > 0)
        {
            ForkItemLock.Set(w, item, true);
            jobs.Add(job);
            w.Output?.SendMessage(maker, $"Item work begun: {plan.Gold} gold, {plan.Xp} experience; it takes {plan.Days} days.");
        }
        else
        {
            Finish(w, maker, job);
            w.Output?.SendMessage(maker, $"Item created: {plan.Gold} gold, {plan.Xp} experience.");
        }
        return true;
    }

    /// <summary>The elemental is bound (the interface's check does it) and the weapon made masterwork when it wasn't.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        if (w.Get<Item>(j.Item) is not { } item) { w.Output?.SendMessage(maker, "The item being enchanted is gone."); return; }
        ForkItemLock.Set(w, item, false);
        if (ForkElemBound.Bind(w, item, j.Props, j.CasterLevel) != ForkElemBound.Bound) { w.Output?.SendMessage(maker, "The item could not be finished."); return; }
        ItemEnchanting.Apply(w, item, [], j.MasterworkRow, j.CasterLevel);
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
