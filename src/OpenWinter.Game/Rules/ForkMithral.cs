namespace OpenWinter.Game.Rules;

using OpenWinter.Game.Objects;

/// <summary>
/// Mithral gear (request 419, 3.5 book): an item whose integer local <see cref="Local"/> is 1 counts as mithral in
/// tabletop rules. Armour and shield: arcane spell failure -10, check penalty -3 (at least 0), armour maximum Dexterity +2
/// (no cap stays no cap) are fixed numbers; only movement and class/feat armour-category checks treat armour one
/// category lighter (<see cref="LighterAC"/>); the item's weight is halved. Classic rules ignore all of it.
/// </summary>
public static class ForkMithral
{
    public const string Local = "OW_MITHRAL";
    public const int AsfCut = 10, CheckCut = 3, DexBonus = 2;

    public static bool Is(World w, Item? item) => item != null && !w.ClassicRules && item.Locals.Ints.GetValueOrDefault(Local) == 1;

    /// <summary>Check penalty (positive) after the mithral cut.</summary>
    public static int Check(World w, Item item, int penalty) => Is(w, item) ? Math.Max(0, penalty - CheckCut) : penalty;

    /// <summary>Arcane spell failure percent after the mithral cut.</summary>
    public static int Failure(World w, Item item, int percent) => Is(w, item) ? Math.Max(0, percent - AsfCut) : percent;

    /// <summary>Maximum Dexterity bonus (100 or more: none) after the mithral raise.</summary>
    public static int MaxDex(World w, Item item, int max) => Is(w, item) && max < 100 ? max + DexBonus : max;

    /// <summary>Armour base AC as movement and category judgements see it: one lower (at least 0) for mithral.</summary>
    public static int LighterAC(World w, Item item, int ac) => Is(w, item) ? Math.Max(0, ac - 1) : ac;
}
