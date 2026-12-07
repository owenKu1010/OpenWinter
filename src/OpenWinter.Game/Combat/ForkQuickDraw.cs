using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 776 item 1 (PHB p.142 "Draw or Sheathe a Weapon", Quick Draw), tabletop rules. Taking a weapon in hand in a fight is a move
/// action; with a base attack bonus of +1 or more it goes into a move already made this round; with Two-Weapon Fighting the second hand
/// comes with the first. With Quick Draw (feat label <see cref="Label"/>) it is free. Without it a thrown weapon is thrown once a round
/// for each hand, the next one having to be drawn (shuriken are drawn as ammunition is, and a mind blade is not drawn at all).
/// </summary>
public static class ForkQuickDraw
{
    public const string Label = "ZH_QuickDraw";
    /// <summary>Creature local int: the hand slots already drawn this round (bits), cleared by the round's end.</summary>
    public const string DrawnLocal = "OW_DRAWN_HANDS";
    const int Shuriken = 59;

    public static bool Has(World w, Creature c) =>
        w.Resources.TwoDA("feat").Find("LABEL", Label) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>Whether only one of this thrown weapon goes out a round from a hand.</summary>
    public static bool OneThrowARound(World w, Creature c, Item? weapon) =>
        weapon != null && ForkClassRules.Pnp(w) && weapon.BaseItem != Shuriken && !SoulknifeRules.IsThrownBlade(w, c, weapon) && !Has(w, c);

    /// <summary>
    /// A command to take <paramref name="item"/> in the hand slot <paramref name="slot"/>: pays what it costs. False (and the player is
    /// told) when this round has no action left for it.
    /// </summary>
    public static bool Pay(World w, Creature c, Item item, int slot)
    {
        if (slot is not (4 or 5 or 20 or 21) || !ForkClassRules.Pnp(w) || !c.InCombat || !w.Inventory.Rules.IsWeapon(item.BaseItem)
            || c.Equipment.Values.Contains(item) || Has(w, c)) return true;
        var combat = w.System<CombatSystem>();
        int drawn = c.Locals.Ints.GetValueOrDefault(DrawnLocal), bit = 1 << (slot - 4);
        if (drawn != 0 && (drawn & bit) == 0 && CreatureRules.HasFeat(w, c, CombatK.FeatTwoWeaponFighting, ignoreUses: true)) { c.Locals.Ints[DrawnLocal] = drawn | bit; return true; }
        if (CreatureRules.BaseAttackBonus(w, c) >= 1 && combat.MovedThisRound(c)) { c.Locals.Ints[DrawnLocal] = drawn | bit; return true; }
        if (TurnEconomy.Check(w, c, TurnEconomy.Move, pnp: true) is { } refusal) { ForkManeuvers.Tell(w, c, refusal); return false; }
        if (!combat.GiveUpFullAttack(c)) { ForkManeuvers.Tell(w, c, "You are making a full attack and cannot draw a weapon this round."); return false; }
        TurnEconomy.Note(w, c, TurnEconomy.Move);
        c.Locals.Ints[DrawnLocal] = drawn | bit;
        return true;
    }
}

public sealed partial class CombatSystem
{
    /// <summary>Whether the creature has gone more than a 5-foot step from where its round began.</summary>
    public bool MovedThisRound(Creature c) =>
        TryState(c) is { RoundStart: >= 0 } s && Vector2.Distance(new(c.Position.X, c.Position.Y), s.RoundPlace) > FiveFootStep.Reach + 0.1f;

    /// <summary>A move action taken during a round of attacks leaves at most one attack. False when more than one has been made.</summary>
    public bool GiveUpFullAttack(Creature c)
    {
        if (TryState(c) is not { RoundStart: >= 0 } s || s.Plan.Count <= 1) return true;
        if (s.NextAttack > 1) return false;
        s.Plan.RemoveRange(1, s.Plan.Count - 1);
        return true;
    }
}
