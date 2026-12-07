namespace OpenWinter.Game.Rules;

using OpenWinter.Game.Objects;

/// <summary>
/// Mithral gear (request 419, 3.5 book): an item whose integer local <see cref="Local"/> is 1 counts as mithral in
/// tabletop rules. Armour and shield: arcane spell failure -10, check penalty -3 (at least 0), armour maximum Dexterity +2
/// (no cap stays no cap) are fixed numbers (the check cut of 3 is the whole of it, the masterwork -1 included: no more is taken off);
/// movement, class/feat armour-category checks and armour proficiency treat armour one category lighter (<see cref="LighterAC"/>;
/// DMG "movement and other limits", MIC "movement, proficiency and other limits"); the item's weight is halved. Classic rules ignore all of it.
/// </summary>
public static class ForkMithral
{
    public const string Local = "OW_MITHRAL";
    public const int AsfCut = 10, CheckCut = 3, DexBonus = 2;

    /// <summary>Whether the item is of a material that changes armour numbers or weight (mithral, or any fork_material row); false under classic rules.</summary>
    public static bool Is(World w, Item? item) => ForkMaterial.Of(w, item) != null;

    /// <summary>Check penalty (positive) after the material's cut.</summary>
    public static int Check(World w, Item item, int penalty) => Math.Max(0, (ForkMaterial.Of(w, item) is { } m ? penalty - m.CheckCut : penalty) + ForkGear.CheckAdd(w, item) - (ForkMaterial.AlwaysMasterwork(w, item) ? 1 : 0));

    /// <summary>Arcane spell failure percent after the material's cut.</summary>
    public static int Failure(World w, Item item, int percent) => Math.Max(0, (ForkMaterial.Of(w, item) is { } m ? percent - m.AsfCut : percent) + ForkGear.ArcaneAdd(w, item));

    /// <summary>Maximum Dexterity bonus (100 or more: none) after the material's raise.</summary>
    public static int MaxDex(World w, Item item, int max) => max < 100 ? Math.Max(0, max + (ForkMaterial.Of(w, item)?.DexUp ?? 0) + ForkGear.DexAdd(w, item)) : max;

    /// <summary>The item's weight in percent of the normal (50 for mithral).</summary>
    public static int WeightPct(World w, Item item) => ForkMaterial.Of(w, item)?.WeightPct ?? 100;

    /// <summary>Armour base AC as movement and category judgements see it: a "lighter" material is one category lighter (heavy 6+ to 5, medium 4-5 to 3, light unchanged).</summary>
    public static int LighterAC(World w, Item item, int ac) =>
        ForkMaterial.Of(w, item) is not { Lighter: true } ? ac : ac >= 6 ? 5 : ac >= 4 ? 3 : ac;   // heavy (6+) counts as medium (top of it), medium (4-5) as light, light stays
}
