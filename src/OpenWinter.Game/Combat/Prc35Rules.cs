using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The archers restored from the old class pack (fork additions): the Bowman (a base class) and the Blood Archer (a
/// prestige class). Neither comes from a rulebook; the numbers follow the pack's own class and feat descriptions.
/// A feat's strength follows the levels of its class (fork_classfeat.2da, <see cref="DervishRules.Level"/>).
/// </summary>
public static class Prc35Rules
{
    public const int FeatSniper = 27491, FeatBowmanSneak = 27492, FeatBloodBow = 27495, FeatBloodRegen = 27496, FeatBloodSneak = 27497;
    const int Longbow = 8, Shortbow = 11;
    const double Round = 6;

    static readonly ConditionalWeakTable<World, StrongBox<double>> NextRound = new();

    static bool Shoots(AttackContext a, bool shortbowToo) =>
        a.Ranged && !a.Thrown && a.Weapon is { } bow && (bow.BaseItem == Longbow || shortbowToo && bow.BaseItem == Shortbow);

    /// <summary>
    /// Sneak attack dice: the Bowman's 1d6 and one more every four levels (any weapon), and the Blood Archer's Ranged
    /// Sneak Attack, 1d6 / 2d6 / 3d6 at levels 5 / 8 / 10 (a longbow only). They add to other sneak attack dice.
    /// </summary>
    public static int SneakDice(World w, Creature c, Item? weapon)
    {
        int bowman = DervishRules.Level(w, c, FeatBowmanSneak);
        int dice = bowman > 0 ? 1 + bowman / 4 : 0;
        int blood = weapon?.BaseItem == Longbow ? DervishRules.Level(w, c, FeatBloodSneak) : 0;
        return dice + (blood >= 10 ? 3 : blood >= 8 ? 2 : blood >= 5 ? 1 : 0) + UltimateRangerRules.SneakDice(w, c);
    }

    /// <summary>Sniper's Skill: the Dexterity bonus (if any) on damage with a longbow or shortbow.</summary>
    public static int SniperDamage(AttackContext a) =>
        Shoots(a, shortbowToo: true) && CreatureRules.HasFeat(a.World, a.Attacker, FeatSniper, ignoreUses: true)
            ? Math.Max(0, CreatureRules.AbilityModifier(a.World, a.Attacker, NwRules.AbilityDex)) : 0;

    /// <summary>Blood Bow: +1 for every three Blood Archer levels, to attack rolls with a longbow and to that bow's Mighty rating.</summary>
    public static int BloodBow(AttackContext a) => Shoots(a, shortbowToo: false) ? DervishRules.Level(a.World, a.Attacker, FeatBloodBow) / 3 : 0;

    /// <summary>The Blood Archer's Regeneration: 1 hit point a round, 2 from level 7. Not while dying or dead.</summary>
    public static int Regeneration(World w, Creature c) =>
        DervishRules.Level(w, c, FeatBloodRegen) switch { >= 7 => 2, >= 1 => 1, _ => 0 };

    /// <summary>Once a round of rule time, every living Blood Archer with Regeneration heals.</summary>
    public static void Step(World w, double now)
    {
        var next = NextRound.GetOrCreateValue(w);
        if (now < next.Value) return;
        next.Value = now + Round;
        foreach (var c in w.AllObjects.OfType<Creature>().ToList())
        {
            if (c.IsDead || c.IsDying || c.IsDestroyed || c.Area == null) continue;
            int amount = Regeneration(w, c);
            if (amount > 0) HitPoints.Heal(w, c, amount);
        }
    }
}
