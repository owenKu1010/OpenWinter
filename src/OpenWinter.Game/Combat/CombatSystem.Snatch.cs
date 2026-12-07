using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Snatch feat's holding (request 515; MM p.304, dragons p.70-71). A fork_grab row with Snatch = n (sizes: 3 for the
/// feat) hurts the creature it holds, if that is at least n sizes smaller, by itself every round, in place of the grapple
/// check for damage (the damage of the bite or claw that grabbed, or SnatchDice, a dice string like 8d6+26, of the damage
/// type SnatchType, 2 piercing by default). <see cref="Fling"/> lets go of it with a throw: 1d6 times 10 feet away (toward
/// a point, else straight away from the holder, stopped by a wall or a closed door), 1d6 of bludgeoning damage for every
/// 10 feet it flew; one in the air takes the higher of that and the damage of falling from where it was. A standard action
/// (letting go is free: OW_GrappleAction's release). Tabletop only.
/// </summary>
public sealed partial class CombatSystem
{
    public const int FlingNone = 0, FlingDone = 1, FlingNotHolding = -1, FlingStopped = -2;

    /// <summary>The holder grapples <paramref name="foe"/> with a snatching hold and the foe is small enough to be hurt by it.</summary>
    bool SnatchHolds(Creature c, Grappler g, Creature foe) =>
        g.Grab is { Snatch: > 0 } k && g.Partners.GetValueOrDefault(foe.Id) && foe.Size <= c.Size - k.Snatch;

    /// <summary>The damage a snatching hold does each round, with no check.</summary>
    void SnatchHurt(Creature c, Grappler g, Creature foe)
    {
        var k = g.Grab!;
        int dealt;
        if (k.SnatchDice.Length > 0 && RollDice(k.SnatchDice) is > 0 and var roll)
            dealt = HitPoints.Damage(_world, foe, c.Id, new Dictionary<int, int> { [k.SnatchType] = roll }, 0, combat: true);
        else dealt = GrappleHurt(c, foe, g, grabbing: false);
        TellBoth(c, foe, $"Grapple: snatched, {dealt} damage.");
    }

    /// <summary>
    /// <paramref name="c"/> flings the one it holds (see the class): 1 done, -1 it isn't holding it so, -2 an event
    /// subscriber stopped it (OW_ON_GRAPPLE_ACTION, ACTION "fling"), 0 the old engine's grapple is in use.
    /// </summary>
    public int Fling(Creature c, Creature foe, Vector3? toward = null)
    {
        if (!GrappleReplaced) return FlingNone;
        if (!_grapples.TryGetValue(c.Id, out var g) || !SnatchHolds(c, g, foe) || c.IsDead || foe.IsDead || foe.Area != c.Area) return FlingNotHolding;
        var ev = GrappleEvent("OW_ON_GRAPPLE_ACTION", c, foe)?.Add("ACTION", "fling");
        if (ev?.Before() == true) return FlingStopped;
        TurnEconomy.Note(_world, c, TurnEconomy.Standard);
        var from = foe.Position;
        var way = toward is { } to && new Vector2(to.X - c.Position.X, to.Y - c.Position.Y) is { } d && d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : Heading(c, foe);
        Unlink(c.Id, foe.Id, "release");
        int tens = Dice.Roll(6), flown = 0;
        for (int i = 0; i < tens * 2 && way != Vector2.Zero && Movement.StepTo(_world, foe, way * Square); i++) if (i % 2 == 1) flown++;
        int hurt = 0;
        for (int i = 0; i < flown; i++) hurt += Dice.Roll(6);
        float up = CreatureRules.FlyHeight(foe);
        if (up > 0)
        {
            int fallen = 0, dice = Math.Clamp((int)(up / CreatureRules.FeetToMeters / 10f), 0, ForkGravity.MaxFallDice), die = ForkGravity.FallDie(_world, foe);
            for (int i = 0; i < dice; i++) fallen += Dice.Roll(Math.Max(1, die));
            hurt = Math.Max(hurt, fallen);
        }
        hurt = ForkGravity.FallHurt(foe, hurt);
        TellBoth(c, foe, flown > 0 ? $"Fling: thrown {flown * 10} feet." : "Fling: thrown against what is in the way.");
        if (hurt > 0) HitPoints.Damage(_world, foe, c.Id, new Dictionary<int, int> { [DamageBludgeoning] = hurt }, 0, ignoreReductions: true);
        ev?.After();
        return FlingDone;
    }
}
