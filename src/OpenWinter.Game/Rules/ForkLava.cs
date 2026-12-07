using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 597 item 12 (lava; DMG 3.5 chapter 8, "Lava Effects"; tabletop rules, with the Environment rule). A creature in contact with lava or magma takes 2d6 fire damage a
/// round; immersed in it, 20d6 (and has no air). When contact stops the harm goes on for 1d3 rounds at half: 1d6, or 10d6 after immersion. Fire resistance and immunity
/// work as for any fire damage ("whoever resists fire resists lava"); a creature immune to fire still has no air in the lava (DMG: it may drown).
/// Marked ground does not reach those who fly or float above it; what a script says touched them, and what goes on after, still does.
/// Where: a trigger, a zone or an area with the integer <see cref="Local"/> (1 contact, 2 immersed) marks the ground; a script may say a creature touched it this round with
/// <see cref="Touch"/>. Checked every round (six seconds). Body Adjustment (XPH) halves the damage of a lava that gives one or more dice: the creature local
/// <see cref="HalfLocal"/> above 0 does that. Vacuum is the no-air rule that exists already (OW_NO_AIR, OW_NO_AIR_UNTIL); this class adds nothing to it.
/// </summary>
public sealed class ForkLava(World world) : IWorldSystem
{
    public const string Local = "OW_LAVA", TouchLocal = "OW_LAVA_TOUCH", AfterLocal = "OW_LAVA_AFTER", AfterDiceLocal = "OW_LAVA_DICE", HalfLocal = "OW_ENV_HALF";
    const float Round = 6f;
    float _wait;
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    public void Step(float dt)
    {
        if ((_wait += dt) < Round) return;
        _wait = 0;
        if (!world.Pnp(PnpRule.Environment)) return;
        foreach (var c in world.AllObjects.OfType<Creature>().ToList())
            if (!c.IsDead && !c.IsDestroyed && c.Area != null) Tick(c);
    }

    /// <summary>A script says the creature is in lava this round (1 contact, 2 immersed).</summary>
    public static void Touch(Creature c, int level)
    {
        c.Locals.Ints[TouchLocal] = Math.Clamp(level, 1, 2);
        c.Locals.Touch(TouchLocal);
    }

    /// <summary>One round for one creature: the damage it takes now (0 for none), after the marks and the aftermath are looked at.</summary>
    public int Tick(Creature c)
    {
        bool above = CreatureRules.IsFlying(c) || ForkGravity.Floats(world, c);
        int level = Math.Max(c.Locals.Ints.GetValueOrDefault(TouchLocal), c.Area == null || above ? 0 : ForkTerrain.Marked(c.Area, c.Position, Local));
        if (c.Locals.Ints.Remove(TouchLocal)) c.Locals.Touch(TouchLocal);
        int dice;
        if (level > 0)
        {
            dice = level >= 2 ? 20 : 2;
            if (c.HasPlayer) world.Output?.SendMessage(c, level >= 2 ? "The lava burns you!" : "The lava scorches you!");
            c.Locals.Ints[AfterLocal] = Dice(3);                                // it goes on 1d3 rounds after
            c.Locals.Ints[AfterDiceLocal] = dice / 2;
            c.Locals.Touch(AfterLocal); c.Locals.Touch(AfterDiceLocal);
            if (level >= 2) SwimmingSystem.NoAir(world, c, Round);                // immersed: no air
        }
        else if (c.Locals.Ints.GetValueOrDefault(AfterLocal) is > 0 and var left)
        {
            dice = c.Locals.Ints.GetValueOrDefault(AfterDiceLocal);
            if (left <= 1) { c.Locals.Ints.Remove(AfterLocal); c.Locals.Ints.Remove(AfterDiceLocal); } else c.Locals.Ints[AfterLocal] = left - 1;
            c.Locals.Touch(AfterLocal); c.Locals.Touch(AfterDiceLocal);
        }
        else return 0;
        int total = 0;
        for (int i = 0; i < dice; i++) total += Dice(6);
        if (c.Locals.Ints.GetValueOrDefault(HalfLocal) > 0 && dice >= 1) total /= 2;
        if (total <= 0) return 0;
        return HitPoints.Damage(world, c, GameObject.InvalidId, total, CombatK.DamageFire);
    }
}
