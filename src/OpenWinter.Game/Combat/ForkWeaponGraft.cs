using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// A grafted weapon (request 597 item 18, CPsi Weapon Graft, power 20800): a weapon item whose local int <see cref="Local"/> is not 0 is part of its bearer's body.
/// Damage that gets through its hardness hurts the bearer for as much (force damage, no save), and when it is destroyed the bearer loses 2 points of Constitution for good
/// (the base score; at least 1). Tabletop rules only. The weapon counting as a natural weapon for touch abilities is for the item to say (OW_NATURAL_TOUCH, request 456-33).
/// </summary>
public static class ForkWeaponGraft
{
    public const string Local = "OW_GRAFTED";
    public const int ConLoss = 2;

    public static bool Is(Item? item) => item != null && item.Locals.Ints.GetValueOrDefault(Local) != 0;

    /// <summary>The graft took <paramref name="dealt"/> points of damage; <paramref name="destroyed"/> when that finished it.</summary>
    public static void Hurt(World w, Item item, int dealt, bool destroyed)
    {
        if (!Is(item) || !ForkClassRules.Pnp(w) || w.Get(item.Possessor) is not Creature bearer || bearer.IsDead) return;
        if (dealt > 0) HitPoints.Damage(w, bearer, item.Id, dealt, CombatK.DamageMagical);
        if (destroyed)
        {
            bearer.Abilities[NwRules.AbilityCon] = Math.Max(1, bearer.Abilities[Rules.NwRules.AbilityCon] - ConLoss);
            w.MarkChanged(bearer);
            w.Output?.SendMessage(bearer, "Your grafted weapon is destroyed, and your body is the poorer for it.");
        }
    }
}
