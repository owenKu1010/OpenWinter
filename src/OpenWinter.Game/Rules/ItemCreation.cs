using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Making potions, scrolls and wands (engine-native; a fork addition, replaces the stock x2_pc_craft script for a player).
/// A spell cast at a blank bottle, scroll or wand (base items 101 / 102 / 103) in the caster's pack makes the item:
/// the rules are <see cref="ItemCrafting"/>'s (3.5 or classic by mode and switches). The spell slot has been spent by the
/// cast; the spell itself doesn't go off. See 設計-打造物品.md.
/// </summary>
public static class ItemCreation
{
    public const int BlankPotion = 101, BlankScroll = 102, BlankWand = 103;
    public const string PotionBlueprint = "x2_it_pcpotion", ScrollBlueprint = "x2_it_pcscroll", WandBlueprint = "x2_it_pcwand";

    public static CraftKind? KindOf(int baseItem) => baseItem switch
    {
        BlankPotion => CraftKind.Potion, BlankScroll => CraftKind.Scroll, BlankWand => CraftKind.Wand, _ => null,
    };

    /// <summary>iprp_chargecost row of the spell property: a wand takes a charge a use (6), a potion or scroll is used up (1).</summary>
    public static int UseValue(CraftKind kind) => kind == CraftKind.Wand ? 6 : 1;

    /// <summary>fork_spellcomp (Spell, Gold, XP): costly components of a spell; 0 when the table or the row is missing (J's SpellTable.ComponentGold/Xp, interface 133).</summary>
    public static (int Gold, int Xp) Components(World w, int spell)
    {
        try
        {
            var t = w.Resources.TwoDA("fork_spellcomp")   /* J4 owns the table (zh-api-cast); this becomes SpellTable.ComponentGold/Xp */;
            for (int r = 0; r < t.RowCount; r++)
                if (t.GetInt(r, "Spell", -1) == spell) return (t.GetInt(r, "Gold", 0), t.GetInt(r, "XP", 0));
        }
        catch (Exception) { }
        return (0, 0);
    }

    public const string NeverAnItem = "This spell can't be made into an item.";

    /// <summary>
    /// Request 713: what the maker of a scroll, potion or wand pays for the spell's components (DMG 3.5): fork_spellcomp's
    /// CraftGold and CraftXP where the row fills them, else its Gold and XP. Casting never reads the two. CraftXP -1: the spell
    /// can't be put into such an item.
    /// </summary>
    public static (int Gold, int Xp, bool Never) CraftComponents(World w, int spell)
    {
        var (gold, xp) = Components(w, spell);
        var t = w.Resources.TwoDA("fork_spellcomp");
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Spell", -1) != spell) continue;
            gold = Math.Max(0, t.GetInt(r, "CraftGold", gold));
            xp = t.GetInt(r, "CraftXP", xp);
            break;
        }
        return (gold, Math.Max(0, xp), xp < 0);
    }

    /// <summary>A quote and the reasons against, for a maker, a spell and a kind of blank.</summary>
    public readonly record struct Plan(CraftKind Kind, int SpellLevel, int CasterLevel, ItemCrafting.Quote Quote, List<string> Problems);

    /// <summary>The cost of the thing and what stands in the way, without changing anything.</summary>
    public static Plan Evaluate(World w, Creature maker, CraftKind kind, int spell, int casterClass, int casterLevel)
    {
        var s = ItemCrafting.Current(w);
        int level = casterClass >= 0 && casterClass < 255 ? CreatureRules.SpellLevelForClass(w, casterClass, spell) : -1;
        if (level < 0) level = Math.Max(0, w.Resources.TwoDA("spells").GetInt(spell, "Innate", 0));
        int cl = casterLevel > 0 ? casterLevel : Math.Max(1, level);
        var (gold, spellXp, never) = CraftComponents(w, spell);
        if (kind == CraftKind.Wand) spellXp *= 50;   // each of the fifty charges (DMG 3.5)
        decimal market = ItemCrafting.SpellMarketPrice(kind, level, cl, gold);
        var q = ItemCrafting.ForMaker(w, maker, ItemCrafting.Cost(market, s, spellXp, oneDay: kind == CraftKind.Potion));
        int makerCl = 0;
        foreach (var c in maker.Classes)
            if (CreatureRules.IsSpellCaster(w, c.Class)) makerCl = Math.Max(makerCl, CreatureRules.CasterLevel(w, maker, c.Class));
        int min = casterClass is >= 0 and < 255 ? ItemCrafting.MinCasterLevel(w, casterClass, level) : 1;
        bool feat = CreatureRules.HasFeat(w, maker, ItemCrafting.FeatOf(kind)) || ForkCraftToken.Near(w, maker);   // a workshop's token waives the feat
        var feats = new List<int>();
        var m = new ItemCrafting.Maker(feat, makerCl, maker.Gold, maker.Experience, ItemCrafting.XpFloor(w, maker), feats);
        var problems = ItemCrafting.Problems(kind, s, m, level, cl, min, q);
        if (never) problems.Insert(0, NeverAnItem);
        return new Plan(kind, level, cl, q, problems);
    }

    /// <summary>
    /// Handles a spell cast at a blank item: true when this was an item creation (the spell's own impact must not run).
    /// A failure is told to the maker and nothing is spent besides the slot.
    /// </summary>
    public static bool TryCraft(World w, Creature maker, SpellCastInfo info, Item? blank)
    {
        if (!maker.IsPC || blank == null || KindOf(blank.BaseItem) is not { } kind) return false;
        if (w.Inventory.Owner(blank) != maker) return false;
        var plan = Evaluate(w, maker, kind, info.SpellId, info.ClassType, info.CasterLevel);
        Report(w, maker, info.SpellId, plan, false);
        if (plan.Problems.Count > 0)
        {
            foreach (var why in plan.Problems) w.Output?.SendMessage(maker, why);
            return true;
        }
        return Complete(w, maker, kind, info.SpellId, info.ClassType, info.CasterLevel, plan, blank);
    }

    // The blueprints the finished item is made on: the HotU shells first, then the base game's own, for a module that lacks them (the scroll shell is in neither key nor hak).
    static readonly Dictionary<CraftKind, string[]> Products = new()
    {
        [CraftKind.Potion] = [PotionBlueprint, "nw_it_mpotion001"],
        [CraftKind.Scroll] = [ScrollBlueprint, "nw_it_sparscr001"],
        [CraftKind.Wand] = [WandBlueprint, "nw_it_mwand001"],
    };

    /// <summary>The blueprint a finished potion, scroll or wand is made on: the first of its candidates the module has (the first when none is).</summary>
    public static string Product(World w, CraftKind kind)
    {
        var list = Products[kind == CraftKind.Potion || kind == CraftKind.Scroll ? kind : CraftKind.Wand];
        return list.FirstOrDefault(r => w.Resources.Contains(r, OpenWinter.Aurora.Resources.ResType.Uti)) ?? list[0];
    }

    /// <summary>The making itself, once the plan has no problems: the item (or its work) comes into being, the price is paid, the blank is used up.</summary>
    static bool Complete(World w, Creature maker, CraftKind kind, int spellId, int classType, int casterLevel, Plan plan, Item blank)
    {
        int row = SpellRow(w, spellId, plan.CasterLevel);
        if (row < 0) { w.Output?.SendMessage(maker, "This spell can't be put into that item."); return true; }
        string resref = Product(w, kind);
        int charges = 0;
        if (kind == CraftKind.Wand)
        {
            int classLevels = classType is >= 0 and < 255 ? CreatureRules.ClassLevel(maker, classType) : 0;
            charges = ItemCrafting.WandCharges(ItemCrafting.Current(w), classLevels, w.System<Combat.CombatSystem>().Dice.Roll(20));
        }
        if (plan.Quote.Days > 0)
        {
            // the work takes days; its first day is this cast
            w.System<ItemCreationJobs>().Add(new ItemCreationJobs.Job
            {
                Maker = maker.Id, Spell = spellId, SpellRow = row, Kind = (int)kind, CasterLevel = plan.CasterLevel, Charges = charges,
                Days = plan.Quote.Days, Done = 1, StartMs = w.Clock.TotalMs, Resref = resref,
            });
        }
        else
        {
            var made = w.Inventory.CreateOn(resref, maker, 1, "");
            if (made == null) { w.Output?.SendMessage(maker, "The blank item can't be made into this."); return true; }
            made.Properties.RemoveAll(p => p.Type == ItemRules.PropCastSpell);
            made.Properties.Add(new ItemProperty { Type = ItemRules.PropCastSpell, SubType = row, CostTable = 3, CostTableValue = UseValue(kind), OnItem = true });
            if (charges > 0) made.Charges = charges;
        }
        if (plan.Quote.Gold > 0) w.Inventory.ChangeGold(maker, -plan.Quote.Gold);
        if (plan.Quote.Xp > 0) CreatureRules.SetXP(w, maker, maker.Experience - plan.Quote.Xp);
        if (!ItemCrafting.Free(maker))   // request 687 M
            if (blank.StackSize > 1) blank.StackSize--; else w.Inventory.DestroyItem(blank);
        Report(w, maker, spellId, plan, true);
        w.Output?.SendMessage(maker, plan.Quote.Days > 0
            ? $"Item work begun: {plan.Quote.Gold} gold, {plan.Quote.Xp} experience; it takes {plan.Quote.Days} days."
            : $"Item created: {plan.Quote.Gold} gold, {plan.Quote.Xp} experience.");
        return true;
    }

    /// <summary>The class the maker casts a spell as (the one that has it at the lowest level, the higher class level on a tie) and her caster level in it; (-1, 0) when none.</summary>
    public static (int Class, int CasterLevel) ClassFor(World w, Creature maker, int spell)
    {
        int best = -1, bestLevel = int.MaxValue, bestCl = 0;
        foreach (var c in maker.Classes)
        {
            if (!CreatureRules.IsSpellCaster(w, c.Class)) continue;
            int level = CreatureRules.SpellLevelForClass(w, c.Class, spell);
            if (level < 0) continue;
            int cl = CreatureRules.CasterLevel(w, maker, c.Class);
            if (level < bestLevel || (level == bestLevel && cl > bestCl)) { best = c.Class; bestLevel = level; bestCl = cl; }
        }
        return (best, bestCl);
    }

    /// <summary>The blank the maker carries for this kind, or null.</summary>
    public static Item? BlankFor(World w, Creature maker, CraftKind kind)
    {
        int baseItem = kind switch { CraftKind.Potion => BlankPotion, CraftKind.Scroll => BlankScroll, _ => BlankWand };
        return w.Inventory.AllItems(maker).FirstOrDefault(i => i.BaseItem == baseItem);
    }

    /// <summary>The page's quote: the same plan as casting the spell at a blank, plus the reason when she carries no blank.</summary>
    public static Plan EvaluateChosen(World w, Creature maker, CraftKind kind, int spell)
    {
        var (cls, cl) = ClassFor(w, maker, spell);
        var plan = Evaluate(w, maker, kind, spell, cls, cl);
        if (cls < 0) plan.Problems.Add("You can't cast this spell.");
        else if (SpellRow(w, spell, plan.CasterLevel) < 0) plan.Problems.Add("This spell can't be put into that item.");
        if (BlankFor(w, maker, kind) == null) plan.Problems.Add("You need a blank item of that kind.");
        if (!w.System<ItemCreationJobs>().CanCast(maker, spell)) plan.Problems.Add("A spell the item needs isn't at hand.");
        return plan;
    }

    /// <summary>The page's start: the same as casting the spell at a blank (the spell is spent from the prepared ones).</summary>
    public static bool BeginChosen(World w, Creature maker, CraftKind kind, int spell)
    {
        var plan = EvaluateChosen(w, maker, kind, spell);
        if (plan.Problems.Count > 0) { foreach (var why in plan.Problems) w.Output?.SendMessage(maker, why); return false; }
        var blank = BlankFor(w, maker, kind)!;
        var (cls, cl) = ClassFor(w, maker, spell);
        if (!w.System<ItemCreationJobs>().CastDay(maker, spell.ToString())) { w.Output?.SendMessage(maker, "A spell the item needs isn't at hand."); return false; }
        Report(w, maker, spell, plan, false);
        Complete(w, maker, kind, spell, cls, cl, plan, blank);
        return true;
    }

    /// <summary>
    /// Before the cast is committed: a spell cast at a blank item that can't make anything says why and is stopped, so the
    /// slot isn't wasted. True = stop the cast.
    /// </summary>
    public static bool Preview(World w, Creature maker, SpellCastInfo info, Item blank)
    {
        if (KindOf(blank.BaseItem) is not { } kind || w.Inventory.Owner(blank) != maker) return false;
        var plan = Evaluate(w, maker, kind, info.SpellId, info.ClassType, info.CasterLevel);
        if (SpellRow(w, info.SpellId, plan.CasterLevel) < 0) plan.Problems.Add("This spell can't be put into that item.");
        if (plan.Problems.Count == 0) return false;
        Report(w, maker, info.SpellId, plan, false);
        foreach (var why in plan.Problems) w.Output?.SendMessage(maker, why);
        return true;
    }

    /// <summary>Tells the client what making this costs (the crafting window): the plan, the reasons against, and whether it went ahead.</summary>
    public static void Report(World w, Creature maker, int spell, Plan plan, bool made) =>
        w.Output?.Notify("craft-quote", maker, new
        {
            spell, name = SpellName(w, spell), kind = plan.Kind.ToString(), level = plan.SpellLevel, casterLevel = plan.CasterLevel,
            market = (long)plan.Quote.Market, gold = plan.Quote.Gold, xp = plan.Quote.Xp, days = plan.Quote.Days,
            problems = plan.Problems, made,
        }, maker);

    internal static string SpellName(World w, int spell)
    {
        var t = w.Resources.TwoDA("spells");
        int strref = t.GetInt(spell, "Name", -1);
        return strref >= 0 ? ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref))) : t.Get(spell, "Label");
    }

    /// <summary>The iprp_spells row for a spell at a caster level (the nearest row of that spell), or -1.</summary>
    public static int SpellRow(World w, int spell, int casterLevel)
    {
        var ip = w.Resources.TwoDA("iprp_spells");
        int row = -1;
        for (int r = 0; r < ip.RowCount; r++)
        {
            if (ip.GetInt(r, "SpellIndex", -1) != spell) continue;
            if (row < 0) row = r;
            if (ip.GetInt(r, "CasterLvl", 0) == casterLevel) return r;
        }
        return row;
    }
}
