using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>The kinds of magic item a creation feat makes.</summary>
public enum CraftKind { Potion, Scroll, Wand, Wondrous, ArmsArmor, Rod, Staff, Ring, Construct, Contingent, SkullTalisman, Scepter, PsionicItem, MinorSchema, Relic, RelicDesign, RuneCircle, ElementBind, Phylactery, SpecialItem, AbolethGlyph }

/// <summary>
/// Making magic items (a fork addition, engine-native; not PRC's crafting). Tabletop rules follow the 3.5 books (PHB item
/// creation feats, DMG "Creating Magic Items" pp.282-288): the maker pays 1/2 of the market price in gold and 1/25 of it in
/// XP, needs the feat and its caster level, and spends a day per 1000 gp. The classic rules follow Hordes of the Underdark's
/// x2_inc_craft: the whole price in gold, XP of 1/25 of that, the feat but no caster level, no time. See 設計-打造物品.md.
/// </summary>
public static class ItemCrafting
{
    public const int FeatBrewPotion = 944, FeatScribeScroll = 945, FeatCraftWand = 946, FeatCraftConstruct = 2920,
        FeatWondrous = 2925, FeatArmsArmor = 2926, FeatRod = 2927, FeatStaff = 2928, FeatRing = 2929;
    public const int Paladin = 6, Ranger = 7;

    /// <summary>Module locals that override a switch on either side (unset = the mode's default).</summary>
    public const string VarXp = "OW_CRAFT_XP", VarCasterLevel = "OW_CRAFT_CL", VarFeat = "OW_CRAFT_FEAT",
        VarGoldPercent = "OW_CRAFT_GOLD_PCT", VarTime = "OW_CRAFT_TIME";

    /// <summary>What the rules in force ask of a maker.</summary>
    public readonly record struct Settings(bool Pnp, bool NeedFeat, bool NeedCasterLevel, bool SpendXp, int GoldPercent, bool TakesTime);

    public static Settings Tabletop => new(true, true, true, true, 50, true);
    public static Settings Classic => new(false, true, false, true, 100, false);

    /// <summary>The settings now: the mode's, relaxed by the PnP sub-rules, then any module local.</summary>
    public static Settings Current(World w)
    {
        bool pnp = !w.ClassicRules;
        var s = pnp ? Tabletop : Classic;
        if (pnp)
            s = s with
            {
                SpendXp = w.Pnp(PnpRule.CraftXp), NeedCasterLevel = w.Pnp(PnpRule.CraftCasterLevel), NeedFeat = w.Pnp(PnpRule.CraftFeat),
                GoldPercent = w.Pnp(PnpRule.CraftGold) ? 50 : 100, TakesTime = w.Pnp(PnpRule.CraftTime),
            };
        var ints = w.Module.Locals.Ints;
        if (ints.TryGetValue(VarXp, out int xp)) s = s with { SpendXp = xp != 0 };
        if (ints.TryGetValue(VarCasterLevel, out int cl)) s = s with { NeedCasterLevel = cl != 0 };
        if (ints.TryGetValue(VarFeat, out int ft)) s = s with { NeedFeat = ft != 0 };
        if (ints.TryGetValue(VarGoldPercent, out int pct)) s = s with { GoldPercent = Math.Clamp(pct, 0, 500) };
        if (ints.TryGetValue(VarTime, out int t)) s = s with { TakesTime = t != 0 };
        return s;
    }

    public static int FeatOf(CraftKind k) => k switch
    {
        CraftKind.Potion => FeatBrewPotion, CraftKind.Scroll => FeatScribeScroll, CraftKind.Wand => FeatCraftWand,
        CraftKind.Wondrous => FeatWondrous, CraftKind.ArmsArmor => FeatArmsArmor, CraftKind.Rod => FeatRod,
        CraftKind.Staff => FeatStaff, CraftKind.Ring => FeatRing, _ => FeatCraftConstruct,
    };

    /// <summary>The caster level the feat asks (PHB/DMG feat prerequisites).</summary>
    public static int FeatCasterLevel(CraftKind k) => k switch
    {
        CraftKind.Potion => 3, CraftKind.Scroll => 1, CraftKind.Wand => 5, CraftKind.Wondrous => 3, CraftKind.ArmsArmor => 5,
        CraftKind.Rod => 9, CraftKind.Staff => 12, CraftKind.Ring => 12, _ => 5,
    };

    /// <summary>Highest spell level a spell-storing kind takes (potion 3, wand 4, scroll 9); -1 for kinds that store no single spell.</summary>
    public static int MaxSpellLevel(CraftKind k) => k switch { CraftKind.Potion => 3, CraftKind.Wand => 4, CraftKind.Scroll => 9, _ => -1 };

    /// <summary>Gold per spell level per caster level (the market price formula's constant).</summary>
    public static int PriceFactor(CraftKind k) => k switch { CraftKind.Potion => 50, CraftKind.Scroll => 25, CraftKind.Wand => 750, _ => 0 };

    /// <summary>A 0-level spell counts as half a level in the price formulas.</summary>
    static decimal LevelFactor(int spellLevel) => spellLevel <= 0 ? 0.5m : spellLevel;

    /// <summary>Market price of a potion, scroll or wand of one spell (DMG pp.286-287); the spell's own gold components add to it (times 50 for a wand).</summary>
    public static decimal SpellMarketPrice(CraftKind k, int spellLevel, int casterLevel, int componentGold = 0)
    {
        int f = PriceFactor(k);
        if (f == 0) return 0;
        return f * LevelFactor(spellLevel) * Math.Max(1, casterLevel) + componentGold * (k == CraftKind.Wand ? 50 : 1);
    }

    /// <summary>
    /// Staff market price: the dearest spell at 375 x level x caster level, the next at 75%, each other at half; a spell put in
    /// at half cost is paid at half (DMG p.287). The caster level is the same for all spells.
    /// </summary>
    public static decimal StaffMarketPrice(IReadOnlyList<int> spellLevels, int casterLevel)
    {
        var costs = spellLevels.Select(l => 375m * LevelFactor(l) * Math.Max(1, casterLevel)).OrderByDescending(x => x).ToList();
        decimal total = 0;
        for (int i = 0; i < costs.Count; i++) total += costs[i] * (i == 0 ? 1m : i == 1 ? 0.75m : 0.5m);
        return total;
    }

    /// <summary>Enhancement price of a weapon (2000 x bonus squared) or armor and shield (1000 x bonus squared), without the masterwork base.</summary>
    public static decimal EnhancementPrice(bool weapon, int bonus) => (weapon ? 2000m : 1000m) * bonus * bonus;

    /// <summary>The lowest caster level to make an enhancement of this bonus: three times it.</summary>
    public static int EnhancementCasterLevel(int bonus) => 3 * bonus;

    /// <summary>Spell-activated item prices per spell level per caster level (DMG p.282): spell trigger 750, command word 1800, use-activated 2000.</summary>
    public enum Activation { SpellTrigger = 750, CommandWord = 1800, UseActivated = 2000, Continuous = 2000 }
    public static decimal ActivatedPrice(Activation a, int spellLevel, int casterLevel) => (int)a * LevelFactor(spellLevel) * Math.Max(1, casterLevel);

    /// <summary>Several abilities on one item: the dearest in full, the next at 75%, the rest at half (items that take no body slot).</summary>
    public static decimal SimilarAbilities(IEnumerable<decimal> prices)
    {
        decimal total = 0; int i = 0;
        foreach (var p in prices.OrderByDescending(x => x)) total += p * (i++ == 0 ? 1m : i == 2 ? 0.75m : 0.5m);
        return total;
    }

    /// <summary>
    /// The lowest caster level at which a class can cast a spell of this level: the first class level whose spell table
    /// reaches it; a paladin's or ranger's caster level is half the class level.
    /// </summary>
    public static int MinCasterLevel(World w, int cls, int spellLevel)
    {
        for (int l = 1; l <= 40; l++)
            if (ProgressionRules.MaxSpellLevel(w, cls, l) >= spellLevel)
                return cls is Paladin or Ranger ? Math.Max(1, l / 2) : l;
        return int.MaxValue;
    }

    /// <summary>What making one thing costs the maker.</summary>
    public readonly record struct Quote(decimal Market, int Gold, int Xp, int Days);

    /// <summary>
    /// Cost of an item of this market price. Tabletop: gold GoldPercent (50) of it, XP 1/25 of it (at least 1 for a priced item),
    /// a day for each 1000 gp (at least one). Classic: the same rounding with the settings' own percent. Extra XP the spell
    /// itself costs is added.
    /// </summary>
    public static Quote Cost(decimal market, Settings s, int spellXp = 0, bool oneDay = false)
    {
        int gold = (int)Math.Ceiling(market * s.GoldPercent / 100m);
        int xp = s.SpendXp ? (int)Math.Ceiling(market / 25m) + spellXp : 0;
        int days = !s.TakesTime ? 0 : oneDay ? 1 : Math.Max(1, (int)Math.Ceiling(market / 1000m));
        return new Quote(market, gold, xp, days);
    }

    /// <summary>The Eberron item creation feats that cut what any item costs its maker (ECS ch.3): feat.2da labels.</summary>
    public const string ExceptionalArtisan = "ZH_ExceptionalArtisan", ExtraordinaryArtisan = "ZH_ExtraordinaryArtisan", LegendaryArtisan = "ZH_LegendaryArtisan";

    /// <summary>
    /// The quote for this maker: Exceptional Artisan takes 25% off the time, Extraordinary Artisan 25% off the gold, Legendary
    /// Artisan 25% off the experience (Eberron Campaign Setting, item creation feats). A feat the game has no row for does nothing.
    /// </summary>
    public static Quote ForMaker(World w, Creature maker, Quote q)
    {
        bool Has(string label) => w.Resources.TwoDA("feat").Find("LABEL", label) is >= 0 and var f && CreatureRules.HasFeat(w, maker, f);
        q = Artisan(q, Has(ExceptionalArtisan), Has(ExtraordinaryArtisan), Has(LegendaryArtisan));
        return Free(maker) ? q with { Gold = 0, Xp = 0 } : q;   // request 687 M
    }

    /// <summary>Creature local int (request 687 M, the cheat console): crafting costs it no gold, experience or blank.</summary>
    public const string FreeCraftLocal = "OW_CHEAT_FREECRAFT";

    public static bool Free(Creature maker) => maker.Locals.Ints.GetValueOrDefault(FreeCraftLocal) == 1;

    /// <summary>A quarter off the days (at least one is left when there were any), the gold and the experience, rounded up.</summary>
    public static Quote Artisan(Quote q, bool time, bool gold, bool xp)
    {
        if (time && q.Days > 0) q = q with { Days = Math.Max(1, (int)Math.Ceiling(q.Days * 0.75m)) };
        if (gold) q = q with { Gold = (int)Math.Ceiling(q.Gold * 0.75m) };
        if (xp) q = q with { Xp = (int)Math.Ceiling(q.Xp * 0.75m) };
        return q;
    }

    /// <summary>The wand's charges under the classic rules: class levels in the casting class plus a d20 (10 plus d20 with none); 50 under tabletop rules.</summary>
    public static int WandCharges(Settings s, int classLevels, int d20) =>
        s.Pnp ? 50 : (classLevels > 0 ? classLevels : 10) + d20;

    /// <summary>What is wrong with making this, in words for the maker; empty when nothing.</summary>
    public readonly record struct Maker(bool HasFeat, int CasterLevel, int Gold, int Experience, int XpFloor, IReadOnlyCollection<int> Feats);

    public static List<string> Problems(CraftKind kind, Settings s, Maker m, int spellLevel, int chosenCasterLevel, int minCasterLevel, Quote q)
    {
        var why = new List<string>();
        if (s.NeedFeat && !m.HasFeat) why.Add("You don't have the feat to make this.");
        if (kind == CraftKind.Construct && s.NeedFeat && !(m.Feats.Contains(FeatArmsArmor) && m.Feats.Contains(FeatWondrous)))
            why.Add("Craft Construct needs Craft Magic Arms and Armor and Craft Wondrous Item.");
        int cap = MaxSpellLevel(kind);
        if (cap >= 0 && spellLevel > cap) why.Add($"A {kind.ToString().ToLowerInvariant()} takes a spell of level {cap} or lower.");
        if (s.NeedCasterLevel)
        {
            if (m.CasterLevel < FeatCasterLevel(kind)) why.Add($"This needs caster level {FeatCasterLevel(kind)}.");
            if (chosenCasterLevel < minCasterLevel) why.Add($"The spell needs at least caster level {minCasterLevel}.");
            if (chosenCasterLevel > m.CasterLevel) why.Add("The item can't have a higher caster level than yours.");
        }
        if (m.Gold < q.Gold) why.Add($"You need {q.Gold} gold.");
        if (q.Xp > 0 && m.Experience - q.Xp < m.XpFloor) why.Add($"You would lose a level; making it takes {q.Xp} XP.");
        return why;
    }

    /// <summary>Experience a creature can't be spent below: what its present level needs.</summary>
    public static int XpFloor(World w, Creature c) => CreatureRules.XPForLevel(w, Math.Max(1, c.TotalLevel));

    // ------------------------------------------------------------------ spell prerequisites

    /// <summary>How a prerequisite spell is cast on a day of work.</summary>
    public enum SupplyKind
    {
        /// <summary>The maker's own prepared (or known) spell: one slot a day.</summary>
        Maker,
        /// <summary>Another caster who works with the maker: casts it each day of the work.</summary>
        Assistant,
        /// <summary>Spell-completion items (scrolls): each one gives a single day; it is used up.</summary>
        Scrolls,
        /// <summary>An item that casts the spell once a day without running out (a ring or wondrous item of it): gives every day.</summary>
        DailyItem,
        /// <summary>A charged item (wand, staff): a charge a day.</summary>
        Charges,
    }

    /// <summary>One source of a prerequisite spell; <see cref="Count"/> is the scrolls or charges on offer.</summary>
    public readonly record struct Supply(SupplyKind Kind, int Count = 1);

    /// <summary>
    /// Casts of a prerequisite spell the work needs: one for each day (the spell is cast every day of work, DMG pp.285-288). A
    /// work with no time (classic rules, or the time switch off) needs one.
    /// </summary>
    public static int CastsNeeded(int days) => Math.Max(1, days);

    /// <summary>Days of a prerequisite spell the offered sources cover: the maker, an assistant or a daily item cover all of them; scrolls and charges one day each.</summary>
    public static int DaysCovered(int days, IEnumerable<Supply> sources)
    {
        int need = CastsNeeded(days), covered = 0;
        foreach (var s in sources)
        {
            if (s.Kind is SupplyKind.Maker or SupplyKind.Assistant or SupplyKind.DailyItem) return need;
            covered += Math.Max(0, s.Count);
        }
        return Math.Min(need, covered);
    }

    /// <summary>Whether one prerequisite spell is met for a work of this many days.</summary>
    public static bool PrerequisiteMet(int days, IEnumerable<Supply> sources) => DaysCovered(days, sources) >= CastsNeeded(days);

    /// <summary>Words for the maker about a prerequisite spell that isn't met.</summary>
    public static string PrerequisiteProblem(string spell, int days, IEnumerable<Supply> sources) =>
        $"{spell}: needed on each of {CastsNeeded(days)} days; only {DaysCovered(days, sources)} covered (the maker, a helper or an item that casts it daily covers all; a scroll or a charge covers one day).";
}
