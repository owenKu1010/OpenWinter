using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Brawler, a base class restored from the old class pack (no rulebook has it, so it follows the pack's class
/// description and its old scripts prc_brawler, prc_brawl_xatt and prc_inc_unarmed, the same under both rules): Brawler
/// Fists (bigger unarmed dice, and from 6th level fists that overcome damage reduction as a magic weapon), Brawler
/// Blocking, extra unarmed attacks and the class's damage reduction. A feat's strength follows the levels of its class
/// (fork_classfeat.2da, <see cref="DervishRules.Level"/>).
/// </summary>
public static class BrawlerRules
{
    public const int FeatFists = 28310, FeatBlock1 = 28311, FeatExtra1 = 28316, FeatReduction3 = 28319;
    const int Blocks = 5, Extras = 3, Reductions = 3, Torch = 15;

    // Dice by six-level step (levels 1-5, 6-11, ... 48 and on), as the old pack's unarmed_dmg.2da has them.
    static readonly (int, int)[] Small = { (1, 4), (1, 6), (1, 8), (1, 10), (2, 6), (2, 8), (3, 6), (3, 8), (3, 10) };
    static readonly (int, int)[] Medium = { (1, 6), (1, 8), (1, 10), (2, 6), (2, 8), (2, 10), (3, 8), (3, 10), (6, 6) };
    static readonly (int, int)[] Large = { (1, 8), (2, 6), (2, 8), (3, 6), (3, 8), (4, 8), (4, 8), (6, 8), (8, 6) };

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>The highest of a run of feats the creature has: 1 to <paramref name="count"/>, or 0.</summary>
    static int Rank(World w, Creature c, int first, int count)
    {
        for (int n = count; n > 0; n--)
            if (Has(w, c, first + n - 1)) return n;
        return 0;
    }

    /// <summary>Nothing in the main hand, and nothing in the other but a torch.</summary>
    public static bool BareHanded(Creature c) =>
        !c.Equipment.ContainsKey(EquipSlot.RightHand)
        && (!c.Equipment.TryGetValue(EquipSlot.LeftHand, out var left) || left.BaseItem == Torch);

    static int Level(World w, Creature c) => BareHanded(c) ? DervishRules.Level(w, c, FeatFists) : 0;

    /// <summary>The unarmed dice Brawler Fists give, or null without them or with a weapon or shield in hand.</summary>
    public static (int Count, int Die)? FistDice(World w, Creature c)
    {
        int level = Level(w, c);
        if (level <= 0) return null;
        var table = c.WieldSize <= 2 ? Small : c.WieldSize >= 4 ? Large : Medium;
        return table[Math.Min(level / 6, table.Length - 1)];
    }

    /// <summary>The better of the two on average: Brawler Fists don't add to a monk's.</summary>
    public static (int Count, int Die) Better(World w, Creature c, (int Count, int Die) own) =>
        FistDice(w, c) is { } mine && mine.Count * (mine.Die + 1) > own.Count * (own.Die + 1) ? mine : own;

    /// <summary>The enhancement the fists count as against damage reduction: +1 at level 6 and 1 more every six levels.</summary>
    public static int FistPower(World w, Creature c) => Level(w, c) / 6;

    /// <summary>Brawler Blocking: a shield bonus to AC while bare-handed.</summary>
    public static int Block(World w, Creature c) => BareHanded(c) ? Rank(w, c, FeatBlock1, Blocks) : 0;

    /// <summary>Brawler Extra Attack: 1 to 3 more unarmed attacks a round, never with monk levels or natural weapons.</summary>
    public static int ExtraAttacks(World w, Creature c, int naturalWeapons) =>
        naturalWeapons == 0 && BareHanded(c) && CreatureRules.ClassLevel(c, NwRules.ClassMonk) <= 0 ? Rank(w, c, FeatExtra1, Extras) : 0;

    /// <summary>Brawler Damage Reduction 3, 6 or 9/-; it takes the place of the epic feat's, the better counting.</summary>
    public static int Reduction(World w, Creature c) => 3 * Rank(w, c, FeatReduction3, Reductions);
}
