using System.Globalization;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Making an ordinary (non-magic) weapon, armor or shield with the Craft skill (U line; replaces PRC8's prc_craft "normal" items).
/// Rules: PHB 3.5 "Craft" (skill description) as collected in 專案資料/k2_audit/製作規則-原書條文.md R79-R84, special materials R85-R108.
/// <list type="bullet">
/// <item>Price in silver (1 gp = 10 sp). The raw materials cost a third of the price (paid when the work begins).</item>
/// <item>Once a week a Craft check; if it meets the DC the progress adds (check result x DC) silver; done when it reaches the price.
/// Missing the DC by 1-4 makes no progress; by 5 or more it also ruins half the raw materials (paid again).</item>
/// <item>The maker may raise the DC by 10 to finish sooner (the multiplier grows with the DC).</item>
/// <item>A masterwork weapon or armor is a second component of 300 gp (weapon) or 150 gp (armor or shield), DC 20, worked after the item.
/// Mithral and adamantine count as masterwork (R87, R106): no second component.</item>
/// <item>Special materials add the book's surcharge (<see cref="ItemMaterials"/>), tabletop rules only; the surcharge is part of the price.</item>
/// <item>When the rules don't take time (the Item-time option off, the classic rules) the work is one check at the DC, as PRC8 did:
/// on success the item is made; on a miss by 5 or more half the raw materials are lost.</item>
/// </list>
/// </summary>
public static class MundaneCraft
{
    public const int SkillArmor = ForkSunder.CraftArmor, SkillWeapon = ForkSunder.CraftWeapon;
    public const int MasterworkDc = 20, HurryDc = 10, MasterworkWeaponGp = 300, MasterworkArmorGp = 150;

    public enum Part { Weapon, Armor, Shield, Alchemical }

    /// <summary>An item the maker may start: its base item, price (gold, plain), skill and DC.</summary>
    public sealed record Option(int BaseItem, string Name, Part Part, int Price, int Skill, int Dc, string Resref = "")
    {
        /// <summary>What a request names this by: "item:&lt;base item&gt;" or "alch:&lt;resref&gt;".</summary>
        public string Key => Part == Part.Alchemical ? "alch:" + Resref : "item:" + BaseItem;
    }

    public const int SkillAlchemy = 64;

    /// <summary>PHB 3.5 p.128 and the Craft table p.70: alchemical items you can make (price in gold, Craft (alchemy) DC). Holy water and everburning torches can't be made. Items the module doesn't have are not offered.</summary>
    public static readonly (string Name, string Resref, int Price, int Dc)[] Alchemical =
    [
        ("Acid (flask)", "x1_wmgrenade001", 10, 15), ("Alchemist's fire (flask)", "x1_wmgrenade002", 20, 20),
        ("Tanglefoot bag", "x1_wmgrenade006", 50, 25), ("Thunderstone", "x1_wmgrenade007", 30, 25), ("Antitoxin (vial)", "prc_it_antitox", 50, 25),
    ];

    /// <summary>The alchemical items this module has, with the maker's skill (-1 when skills.2da has no Craft (alchemy) row).</summary>
    public static IEnumerable<Option> AlchemicalOptions(World w)
    {
        int skill = w.Resources.TwoDA("skills").RowCount > SkillAlchemy ? SkillAlchemy : -1;
        foreach (var a in Alchemical)
            if (w.Resources.Contains(a.Resref, ResType.Uti)) yield return new Option(-1, a.Name, Part.Alchemical, a.Price, skill, a.Dc, a.Resref);
    }

    public static Option? Find(World w, string key)
    {
        if (key.StartsWith("alch:")) return AlchemicalOptions(w).FirstOrDefault(o => o.Key == key);
        if (key.StartsWith("item:") && int.TryParse(key[5..], out int baseItem) && ItemMaterials.PlainItem(w, baseItem) is { } plain) return Describe(w, plain);
        return null;
    }

    /// <summary>The plain armor, shields and weapons that can be made (one blueprint each, see <see cref="ItemMaterials.PlainBlueprints"/>).</summary>
    public static IEnumerable<Option> Options(World w)
    {
        foreach (var (baseItem, _) in ItemMaterials.PlainBlueprints(w))
            if (ItemMaterials.PlainItem(w, baseItem) is { } plain && Describe(w, plain) is { } o) yield return o;
        foreach (var o in AlchemicalOptions(w)) yield return o;
    }

    public static Option? Describe(World w, Item plain)
    {
        var part = ItemPricing.KindOf(w, plain.BaseItem) switch
        {
            ItemPricing.ItemKind.Armor => Part.Armor, ItemPricing.ItemKind.Shield => Part.Shield, ItemPricing.ItemKind.Weapon => Part.Weapon, _ => (Part?)null,
        };
        if (part == null) return null;
        int price = Math.Max(1, w.Inventory.Rules.GoldValue(plain));
        var (skill, dc) = part == Part.Armor ? (SkillArmor, 10 + Math.Max(0, CreatureRules.ArmourItemAC(w, plain))) : ForkSunder.RepairCheck(w, plain);
        return new Option(plain.BaseItem, ItemName(w, plain), part.Value, price, skill, dc);
    }

    static string ItemName(World w, Item item) => item.Name.Resolve(w.Resources.Talk) is { Length: > 0 } n ? n : w.Resources.TwoDA("baseitems").Get(item.BaseItem, "label");

    public sealed record Plan(Option Option, string Material, bool Masterwork, bool Hurry, int Surcharge, int PriceGp, int MasterworkGp, int RawGp,
        int Dc, int MasterworkCheckDc, int Skill, int SkillTotal, int Weeks, bool Instant, List<string> Problems);

    /// <summary>What it would cost this maker and how long (weeks) it would take if he rolled as he does on average (the check's 10.5).</summary>
    public static Plan Evaluate(World w, Creature maker, string key, string material, bool masterwork, bool hurry)
    {
        var why = new List<string>();
        var settings = ItemCrafting.Current(w);
        var option = Find(w, key);
        if (option == null)
        {
            why.Add("This item can't be made in this module.");
            return new Plan(new Option(-1, "", Part.Weapon, 0, SkillWeapon, 0), material, masterwork, hurry, 0, 0, 0, 0, 0, 0, SkillWeapon, 0, 0, true, why);
        }
        bool alchemical = option.Part == Part.Alchemical;
        if (alchemical) { material = ""; masterwork = false; }
        int surcharge = 0;
        if (material.Length > 0)
        {
            var plain = ItemMaterials.PlainItem(w, option.BaseItem);
            if (w.ClassicRules) why.Add("Special materials follow the tabletop rules.");
            surcharge = plain == null ? -1 : ItemMaterials.Gold(w, plain, material);
            if (surcharge < 0) { why.Add("This item can't be made of that material."); surcharge = 0; }
        }
        if (option.Skill < 0) why.Add("This module has no Craft (alchemy) skill.");
        bool materialMasterwork = material is ItemMaterials.Mithral or ItemMaterials.Adamantine;
        int mw = masterwork && !materialMasterwork ? (option.Part == Part.Weapon ? MasterworkWeaponGp : MasterworkArmorGp) : 0;
        int price = option.Price + surcharge;
        int raw = (int)Math.Ceiling((price + mw) / 3m);
        bool instant = !settings.TakesTime;
        int dc = option.Dc + (hurry && !instant ? HurryDc : 0);
        int total = option.Skill < 0 ? 0 : Math.Max(0, CreatureRules.SkillRank(w, maker, option.Skill));
        if (maker.Gold < raw) why.Add($"You need {raw} gold.");
        if (instant && total + 10 < dc && option.Skill >= 0) why.Add($"The work needs a Craft check of {dc}.");
        // average progress per week: a result of (10.5 + skill) times the DC, counted only when it meets the DC
        decimal perWeek = Math.Max(0m, (10.5m + total) * dc);
        int weeks = instant ? 0 : perWeek <= 0 || 10.5m + total < dc ? -1 : (int)Math.Ceiling(((decimal)price * 10) / perWeek)
            + (mw > 0 ? (int)Math.Ceiling(((decimal)mw * 10) / Math.Max(1m, (10.5m + total) * MasterworkDc)) : 0);
        if (!instant && weeks < 0 && option.Skill >= 0) why.Add("Your Craft skill can't meet the DC; the work would never advance.");
        return new Plan(option, material, masterwork && (mw > 0 || materialMasterwork), hurry && !instant, surcharge, price, mw, raw, dc, mw > 0 ? MasterworkDc : 0,
            option.Skill, total, Math.Max(0, weeks), instant, why);
    }

    // ------------------------------------------------------------------ jobs

    /// <summary>
    /// Starts the work (or does it at once when the rules take no time). Takes the raw materials' gold; tells the maker the outcome.
    /// Returns false when nothing was begun.
    /// </summary>
    public static bool Begin(World w, Creature maker, string key, string material, bool masterwork, bool hurry)
    {
        var plan = Evaluate(w, maker, key, material, masterwork, hurry);
        if (plan.Problems.Count > 0) { foreach (var m in plan.Problems) w.Output?.SendMessage(maker, m); return false; }
        w.Inventory.ChangeGold(maker, -plan.RawGp);
        if (plan.Instant)
        {
            int roll = Roll(w, 20) + plan.SkillTotal;
            bool ok = roll >= plan.Dc && (plan.MasterworkGp == 0 || Roll(w, 20) + plan.SkillTotal >= MasterworkDc);
            if (!ok)
            {
                int refund = roll <= plan.Dc - 5 ? plan.RawGp - plan.RawGp / 2 : plan.RawGp;   // a miss by 5 or more ruins half the materials
                w.Inventory.ChangeGold(maker, refund);
                w.Output?.SendMessage(maker, "The work failed.");
                return true;
            }
            return Finish(w, maker, plan.Option.Key, plan.Material, plan.Masterwork);
        }
        w.System<MundaneCraftJobs>().Add(new MundaneCraftJobs.Job
        {
            Maker = maker.Id, Key = plan.Option.Key, Material = plan.Material, Masterwork = plan.Masterwork, MasterworkGp = plan.MasterworkGp, Hurry = plan.Hurry,
            PriceSp = plan.PriceGp * 10, Dc = plan.Dc, Skill = plan.Skill, RawGp = plan.RawGp, StartMs = w.Clock.TotalMs, NextMs = w.Clock.TotalMs,
        });
        w.Output?.SendMessage(maker, $"Work begun: {plan.RawGp} gold for the raw materials; one Craft check each week (about {plan.Weeks} weeks).");
        return true;
    }

    /// <summary>One week of a job's work for its maker (public for tests): roll, add progress, pay a ruined half.</summary>
    public static void Week(World w, Creature maker, MundaneCraftJobs.Job j, int roll)
    {
        int total = Math.Max(0, CreatureRules.SkillRank(w, maker, j.Skill));
        int dc = j.Component == 0 ? j.Dc : MasterworkDc;
        int result = roll + total;
        if (result >= dc) j.ProgressSp += result * dc;
        else if (result <= dc - 5)
        {
            int half = Math.Max(1, j.RawGp / 2);
            w.Inventory.ChangeGold(maker, -Math.Min(maker.Gold, half));
            w.Output?.SendMessage(maker, "The week's work failed and half the raw materials are ruined.");
        }
    }

    /// <summary>Whether the job's current component is complete; moves to the masterwork component when the item is done.</summary>
    public static bool Advance(MundaneCraftJobs.Job j)
    {
        if (j.Component == 0 && j.ProgressSp >= j.PriceSp)
        {
            if (j.MasterworkGp > 0) { j.Component = 1; j.ProgressSp = 0; return false; }
            return true;
        }
        return j.Component == 1 && j.ProgressSp >= j.MasterworkGp * 10;
    }

    static int Roll(World w, int sides) => w.System<CombatSystem>().Dice.Roll(sides);

    /// <summary>The finished item goes into the maker's pack: the plain one, the special material, the masterwork quality.</summary>
    public static bool Finish(World w, Creature maker, string key, string material, bool masterwork)
    {
        var option = Find(w, key);
        if (option == null) return false;
        if (option.Part == Part.Alchemical)
        {
            var made = w.Items.FromBlueprint(option.Resref);
            if (made == null || w.Inventory.CreateOn(made, maker, 1, "") == null) return false;
            w.Output?.SendMessage(maker, "Item created.");
            return true;
        }
        if (ItemMaterials.PlainItem(w, option.BaseItem) is not { } plain) return false;
        var item = w.Inventory.CreateOn(plain, maker, 1, "");
        if (item == null) return false;
        if (material.Length > 0)
        {
            // the surcharge was paid inside the raw materials; ItemMaterials.Make charges it again, so lend it first
            int extra = ItemMaterials.Gold(w, item, material);
            if (extra > 0) w.Inventory.ChangeGold(maker, extra);
            if (!ItemMaterials.Make(w, maker, item, material)) { if (extra > 0) w.Inventory.ChangeGold(maker, -extra); w.Destroy(item); return false; }
        }
        if (masterwork && ItemEnchanting.NeedsMasterwork(w, item)) ItemEnchanting.Apply(w, item, [], ItemEnchanting.MasterworkRow(w), 0);
        w.Output?.SendMessage(maker, "Item created.");
        return true;
    }

    public static string Wire(MundaneCraftJobs.Job j) => string.Join('|', new[]
    {
        j.Maker.ToString(CultureInfo.InvariantCulture), j.Key, j.Material, j.Masterwork ? "1" : "0",
        j.MasterworkGp.ToString(CultureInfo.InvariantCulture), j.Hurry ? "1" : "0", j.PriceSp.ToString(CultureInfo.InvariantCulture),
        j.Dc.ToString(CultureInfo.InvariantCulture), j.Skill.ToString(CultureInfo.InvariantCulture), j.RawGp.ToString(CultureInfo.InvariantCulture),
        j.StartMs.ToString(CultureInfo.InvariantCulture), j.NextMs.ToString(CultureInfo.InvariantCulture), j.ProgressSp.ToString(CultureInfo.InvariantCulture),
        j.Component.ToString(CultureInfo.InvariantCulture),
    });
}
