using System.Globalization;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Enchanting an item you have: Craft Magic Arms and Armor (weapons, armor, shields), Forge Ring (rings) and Craft Wondrous
/// Item (the other worn items) give a finished item more abilities (DMG 3.5 pp.282-288). The market price of what is added
/// comes from <see cref="ItemPricing"/> (request 132); the maker pays <see cref="ItemCrafting.Cost"/> of it. A weapon, armor
/// or shield has to be masterwork first: one that isn't gets the masterwork quality as part of the work and the maker pays
/// its price besides (weapon 300 gp, armor and shield 150 gp; no XP, no time). While the work takes days the item is locked
/// (<see cref="ForkItemLock"/>, request 360). See 設計-W005-打造.md.
/// </summary>
public static class ItemEnchanting
{
    public const int MasterworkWeaponGold = 300, MasterworkArmorGold = 150, QualityProperty = 86;

    /// <summary>The feat kind an item is enchanted under, or null when it can't be enchanted (stacks, ammunition, tools, containers…).</summary>
    public static CraftKind? KindOf(World w, Item item)
    {
        if (item.StackSize > 1 || item.IsPlot()) return null;
        var kind = ItemPricing.KindOf(w, item.BaseItem);
        if (kind == ItemPricing.ItemKind.Ammo) return null;
        if (kind != ItemPricing.ItemKind.Other) return CraftKind.ArmsArmor;
        int slots = w.Inventory.Rules.EquipableSlots(item.BaseItem);
        if ((slots & (EquipSlot.LeftRing | EquipSlot.RightRing)) != 0) return CraftKind.Ring;
        const int worn = EquipSlot.Head | EquipSlot.Boots | EquipSlot.Arms | EquipSlot.Cloak | EquipSlot.Neck | EquipSlot.Belt;
        return (slots & worn) != 0 ? CraftKind.Wondrous : null;
    }

    static bool IsPlot(this Item item) => item.Plot;

    /// <summary>Whether this maker has any enchanting feat (or the rules don't ask for one): the radial offers Enchant.</summary>
    public static bool CanTry(World w, Creature maker) =>
        !ItemCrafting.Current(w).NeedFeat || new[] { CraftKind.ArmsArmor, CraftKind.Ring, CraftKind.Wondrous }.Any(k => HasMakingFeat(w, maker, k));

    /// <summary>The psionic feats of the Expanded Psionics Handbook that stand in for a magic one: Craft Psionic Arms and Armor, Craft Universal Item (灵物).</summary>
    public const string PsionicArmsFeat = "ZH_CraftPsionicArms", UniversalItemFeat = "ZH_CraftUniversalItem";

    static string? PsionicLabel(CraftKind kind) => kind switch { CraftKind.ArmsArmor => PsionicArmsFeat, CraftKind.Wondrous => UniversalItemFeat, _ => null };

    static bool HasPsionicFeat(World w, Creature maker, CraftKind kind) =>
        PsionicLabel(kind) is { } label && w.Resources.TwoDA("feat").Find("LABEL", label) is >= 0 and var row && CreatureRules.HasFeat(w, maker, row);

    public static bool HasMakingFeat(World w, Creature maker, CraftKind kind) =>
        CreatureRules.HasFeat(w, maker, ItemCrafting.FeatOf(kind)) || HasPsionicFeat(w, maker, kind) || ForkCraftToken.Near(w, maker);

    /// <summary>The best manifester level, 0 without psionic classes.</summary>
    public static int MakerManifesterLevel(World w, Creature maker) =>
        ForkPsionics.On(w) ? ForkPsionics.ClassesOf(w, maker).Select(c => ForkPsionics.ManifesterLevel(w, maker, c)).DefaultIfEmpty(0).Max() : 0;

    public static bool NeedsMasterwork(World w, Item item) =>
        KindOf(w, item) == CraftKind.ArmsArmor && !Combat.OccultSlayerRules.IsMasterwork(w, item);

    public static int MasterworkGold(World w, Item item) =>
        ItemPricing.KindOf(w, item.BaseItem) == ItemPricing.ItemKind.Weapon ? MasterworkWeaponGold : MasterworkArmorGold;

    /// <summary>The iprp_qualcost row of "masterwork", or -1.</summary>
    public static int MasterworkRow(World w)
    {
        var t = w.Resources.TwoDA("iprp_qualcost");
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Label") is { Length: > 0 } l && l.Contains("masterwork", StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    // ------------------------------------------------------------------ properties as text

    /// <summary>"type,sub,cost,costValue,param,paramValue" for a property.</summary>
    public static string Wire(ItemProperty p) => string.Join(',', new[] { p.Type, p.SubType, p.CostTable, p.CostTableValue, p.Param1, p.Param1Value }
        .Select(i => i.ToString(CultureInfo.InvariantCulture)));

    public static ItemProperty? Parse(string text, int casterLevel = 0)
    {
        var f = text.Split(',');
        if (f.Length < 6 || !f.All(x => int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))) return null;
        int[] v = f.Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        return new ItemProperty
        {
            Type = v[0], SubType = v[1], CostTable = v[2], CostTableValue = v[3], Param1 = v[4], Param1Value = v[5],
            DurationType = ItemRules.DurationPermanent, OnItem = true, CasterLevel = casterLevel,
        };
    }

    // ------------------------------------------------------------------ the plan

    /// <summary>What it would cost and what stands in the way. <see cref="Missing"/>: prerequisite spell groups (any one of each) the maker can't supply on day one.</summary>
    public sealed record Plan(CraftKind? Kind, decimal Market, int MasterworkGold, ItemCrafting.Quote Quote, int Plus, int CasterLevel,
        List<int[]> Spells, List<int[]> Missing, List<string> Problems);

    public static int MakerCasterLevel(World w, Creature maker)
    {
        int cl = 0;
        foreach (var c in maker.Classes)
            if (CreatureRules.IsSpellCaster(w, c.Class)) cl = Math.Max(cl, CreatureRules.CasterLevel(w, maker, c.Class));
        return cl;
    }

    public static Plan Evaluate(World w, Creature maker, Item item, IReadOnlyList<ItemProperty> added)
    {
        var s = ItemCrafting.Current(w);
        var why = new List<string>();
        var none = new List<int[]>();
        if (KindOf(w, item) is not { } kind) { why.Add("This item can't be enchanted."); return new Plan(null, 0, 0, default, 0, 0, none, none, why); }
        if (w.Inventory.Owner(item) != maker) why.Add("The item has to be yours.");
        if (ForkItemLock.Locked(item)) why.Add("That item is already being worked on.");
        if (item.Locals.Strings.GetValueOrDefault(RelicMaking.RelicLocal) is { Length: > 0 }) why.Add("A relic can't be improved for now.");
        if (item.Locals.Ints.GetValueOrDefault(LegacyAbilities.CountLocal) > 0) why.Add("A legacy item can't be enchanted.");
        if (LegacyDiscovery.IsRemains(item)) why.Add("Those are the remains of a legacy item.");
        if (item.Locals.Ints.GetValueOrDefault(Combat.ForkSunder.RuinedLocal) != 0) why.Add("A ruined item can't be enchanted.");
        if (added.Count == 0) { why.Add("Choose at least one ability to add."); return new Plan(kind, 0, 0, default, 0, 0, none, none, why); }

        var now = item.Properties.Where(p => p.Valid).ToList();
        var before = ItemPricing.Price(w, item.BaseItem, now);
        var after = ItemPricing.Price(w, item.BaseItem, now.Concat(added));
        decimal market = Math.Max(0, after.Gold - before.Gold);
        int mw = NeedsMasterwork(w, item) ? MasterworkGold(w, item) : 0;
        var q = ItemCrafting.Cost(market, s);
        q = ItemCrafting.ForMaker(w, maker, q with { Gold = q.Gold + mw });
        // Request 690: a wish takes experience only, twice the work's and 5,000 more, and no time.
        int wish = ForkWishEnchant.Level(maker);
        if (wish > 0) q = q with { Gold = 0, Days = 0, Xp = q.Xp * 2 + ForkWishEnchant.Base(maker) };
        if (after.NeedsEnhancement && !before.NeedsEnhancement) why.Add("These abilities need an enhancement bonus on the item first.");
        if (after.OverLimit && !before.OverLimit) why.Add("The abilities add up to more than +10.");
        if (after.Unpriced.Count > before.Unpriced.Count) why.Add("Some of these abilities have no price in the book and can't be made.");

        int makerCl = MakerCasterLevel(w, maker);
        // a psionic crafter's manifester level counts as caster level for what her psionic feat makes (XPH: psionics and magic are transparent)
        if (HasPsionicFeat(w, maker, kind)) makerCl = Math.Max(makerCl, MakerManifesterLevel(w, maker));
        int needCl = Math.Max(ItemCrafting.FeatCasterLevel(kind), after.CasterLevel);
        if (wish == 0 && s.NeedFeat && !HasMakingFeat(w, maker, kind)) why.Add("You don't have the feat to make this.");
        if (wish == 0 && s.NeedCasterLevel && makerCl < needCl) why.Add($"This needs caster level {needCl}.");
        if (maker.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && maker.Experience - q.Xp < ItemCrafting.XpFloor(w, maker)) why.Add($"You would lose a level; making it takes {q.Xp} XP.");

        if (wish > 0) return new Plan(kind, market, mw, q, after.Plus, after.CasterLevel, none, none, why);
        // prerequisite spells: those the new abilities add (not what the item already needed); each day one of each group
        var jobs = w.System<ItemCreationJobs>();
        var have = before.Spells.Select(g => string.Join(',', g.OrderBy(x => x))).ToHashSet();
        var spells = after.Spells.Where(g => !have.Contains(string.Join(',', g.OrderBy(x => x)))).Select(g => g.ToArray()).ToList();
        var missing = spells.Where(g => !g.Any(sp => jobs.CanCast(maker, sp))).ToList();
        if (missing.Count > 0) why.Add("A spell the new abilities need isn't at hand.");
        return new Plan(kind, market, mw, q, after.Plus, after.CasterLevel, spells, missing, why);
    }

    // ------------------------------------------------------------------ the work

    /// <summary>Starts the work if nothing stands in the way; tells the maker either way. True when it began (or finished at once).</summary>
    public static bool Begin(World w, Creature maker, Item item, IReadOnlyList<ItemProperty> added)
    {
        var plan = Evaluate(w, maker, item, added);
        if (plan.Problems.Count > 0 || plan.Kind == null) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        var jobs = w.System<ItemCreationJobs>();
        var groups = string.Join(';', plan.Spells.Select(g => string.Join(',', g)));
        // the first day's casts (the work wants its spells once even when it takes no time)
        int wish = ForkWishEnchant.Level(maker), level = wish > 0 ? wish : MakerCasterLevel(w, maker);
        if (wish == 0 && !jobs.CastDay(maker, groups)) { w.Output?.SendMessage(maker, "A spell the new abilities need isn't at hand."); return false; }
        var props = string.Join(';', added.Select(Wire));
        int mwRow = plan.MasterworkGold > 0 ? MasterworkRow(w) : -1;
        if (plan.Quote.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Quote.Gold);
        if (plan.Quote.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Quote.Xp);
        if (plan.Quote.Days > 0)
        {
            ForkItemLock.Set(w, item, true);
            jobs.Add(new ItemCreationJobs.Job
            {
                Maker = maker.Id, Kind = (int)plan.Kind, CasterLevel = MakerCasterLevel(w, maker), Days = plan.Quote.Days, Done = 1,
                StartMs = w.Clock.TotalMs, Item = item.Id, Props = props, Groups = groups, MasterworkRow = mwRow,
            });
            w.Output?.SendMessage(maker, $"Item work begun: {plan.Quote.Gold} gold, {plan.Quote.Xp} experience; it takes {plan.Quote.Days} days.");
        }
        else
        {
            Apply(w, item, added, mwRow, level);
            if (wish > 0) ForkWishEnchant.End(w, maker, item);
            w.Output?.SendMessage(maker, $"Item created: {plan.Quote.Gold} gold, {plan.Quote.Xp} experience.");
            w.Output?.Notify("craft-done", maker, new { spell = -1, kind = (int)plan.Kind }, maker);
        }
        return true;
    }

    /// <summary>Puts the abilities (and the masterwork quality when it was lacking) on the item.</summary>
    public static void Apply(World w, Item item, IEnumerable<ItemProperty> added, int masterworkRow, int casterLevel)
    {
        if (masterworkRow >= 0 && item.Properties.All(p => p.Type != QualityProperty))
            item.Properties.Add(new ItemProperty
            {
                Type = QualityProperty, SubType = 0, CostTable = w.Resources.TwoDA("itempropdef").GetInt(QualityProperty, "CostTableResRef", 0),
                CostTableValue = masterworkRow, Param1 = ItemPropertyRules.NoParam, DurationType = ItemRules.DurationPermanent, OnItem = true,
            });
        foreach (var p in added)
        {
            p.CasterLevel = casterLevel;
            item.Properties.Add(p);
        }
    }

    /// <summary>A work's end: the abilities go on, the item is unlocked.</summary>
    public static void Finish(World w, Creature maker, ItemCreationJobs.Job j)
    {
        if (w.Get<Item>(j.Item) is not { } item) { w.Output?.SendMessage(maker, "The item being enchanted is gone."); return; }
        var added = j.Props.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(t => Parse(t)).Where(p => p != null).Select(p => p!).ToList();
        Apply(w, item, added, j.MasterworkRow, j.CasterLevel);
        ForkItemLock.Set(w, item, false);
        w.Output?.SendMessage(maker, "The item is finished.");
        w.Output?.Notify("craft-done", maker, new { spell = -1, kind = j.Kind }, maker);
    }
}
