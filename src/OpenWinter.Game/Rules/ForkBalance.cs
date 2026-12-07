using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Balance on narrow footing, and what climbing and balancing share (request 543; PHB p.67–68 Balance, p.69 Climb, p.84; CAd p.83–84
/// the thief-acrobat). A trigger or area with the local int <see cref="DcLocal"/> (a beam, a rope, a ledge) is a narrow surface: a
/// creature moving on it makes a Balance check each round (the skill row labelled "Balance", else Tumble), d20 + modifier against
/// that DC; moving at more than half speed is -5 and a full-speed tumble (<see cref="TumbleLocal"/> 1) -10, unless
/// <see cref="QuickLocal"/> is 1 (Quick Acrobatics) waives those two. A pass moves on; a fail by 4 or less stops it where it
/// stands; a fail by 5 or more is a fall: prone for a round, and the drop in feet of the surface's local int <see cref="DropLocal"/>
/// (when set) goes through <see cref="ForkFall"/>. Hurt while balancing or climbing it checks again at once: failing a balance
/// check is a fall; the thief-acrobat's <see cref="SteadyLocal"/> (creature int, its class levels) is not flat-footed while it
/// balances or climbs and adds that many to the re-check. The classic rules have none of it.
/// </summary>
public static class ForkBalance
{
    public const string DcLocal = "OW_BALANCE_DC", DropLocal = "OW_BALANCE_DROP", TumbleLocal = "OW_BALANCE_TUMBLE",
        QuickLocal = "OW_BALANCE_QUICK", SteadyLocal = "OW_BALANCE_STEADY", RoundLocal = "OW_BALANCE_ROUND", PassLocal = "OW_BALANCE_OK";
    const double Round = 6.0;
    public static Func<int> Dice = () => Random.Shared.Next(20) + 1;

    /// <summary>The DC of the narrow surface under the creature, 0 when it stands on none.</summary>
    public static int Dc(World w, Creature c) =>
        ForkClassRules.Pnp(w) && c.Area is { } a ? Math.Max(0, ForkTerrain.Marked(a, c.Position, DcLocal)) : 0;

    public static bool Balancing(World w, Creature c) => !c.IsDead && !ForkTerrain.Unhampered(w, c) && Dc(w, c) > 0;

    public static bool Quick(Creature c) => c.Locals.Ints.GetValueOrDefault(QuickLocal) == 1;
    public static int Steady(Creature c) => c.Locals.Ints.GetValueOrDefault(SteadyLocal);

    /// <summary>Balancing or climbing costs the Dexterity bonus to AC, unless the thief-acrobat's steady stance (<see cref="SteadyLocal"/>) holds.</summary>
    public static bool LosesDex(World w, Creature c) => Steady(c) <= 0 && Balancing(w, c);

    /// <summary>The check's modifier for moving at the given pace (<paramref name="full"/> = faster than half speed).</summary>
    public static int Bonus(World w, Creature c, bool full)
    {
        var skills = w.System<Skills.SkillSystem>();
        int skill = skills.Found("Balance");
        if (skill < 0) skill = skills.Found("Tumble");
        int bonus = skill >= 0 ? skills.Bonus(c, skill) : 0;
        bonus -= CreatureRules.LoadCheckPenalty(c);
        if (!Quick(c))
            bonus -= c.Locals.Ints.GetValueOrDefault(TumbleLocal) == 1 ? 10 : full ? 5 : 0;
        return bonus;
    }

    /// <summary>0 pass, 1 stopped (short by 4 or less), 2 a fall.</summary>
    public static int Outcome(int total, int dc) => ForkClimb.Outcome(total, dc);

    /// <summary>One round's check with this d20: true when it keeps moving.</summary>
    public static bool Check(World w, Creature c, int roll, bool full)
    {
        int dc = Dc(w, c);
        if (dc <= 0) return true;
        int outcome = Outcome(roll + Bonus(w, c, full), dc);
        c.Locals.Ints[PassLocal] = outcome == 0 ? 1 : 0;
        if (outcome == 1) { w.Output?.SendMessage(c, "You can't keep your footing and stop."); Movement.Stop(c); }
        if (outcome == 2) Fall(w, c);
        return outcome == 0;
    }

    /// <summary>Once a round while it moves on a narrow surface (called by the world's balance tick).</summary>
    public static void Tick(World w, Creature c)
    {
        if (!Balancing(w, c) || c.Speed <= 0 || c.MoveDirection == System.Numerics.Vector3.Zero) return;
        int round = (int)(w.Time / Round);
        if (c.Locals.Ints.GetValueOrDefault(RoundLocal, -1) == round) return;
        c.Locals.Ints[RoundLocal] = round;
        Movement.MaxSpeed(w, c, out bool walking, rooted: false);
        Check(w, c, Dice(), full: !walking);
    }

    /// <summary>Hurt while balancing: another check at once, with the steady stance's bonus; a failure is a fall.</summary>
    public static void TookDamage(World w, Creature c)
    {
        if (!Balancing(w, c)) return;
        if (Dice() + Bonus(w, c, full: false) + Steady(c) < Dc(w, c)) Fall(w, c);
    }

    public static void Fall(World w, Creature c)
    {
        c.Locals.Ints[PassLocal] = 0;
        w.Output?.SendMessage(c, "You lose your balance and fall!");
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = CombatK.EffectKnockdown, SubType = k.Extraordinary, Creator = c.Id }, k.Temporary, c, (float)Round);
        if (c.Area is { } a && ForkTerrain.Marked(a, c.Position, DropLocal) is > 0 and var feet)
            ForkFall.Fall(w, c, feet * CreatureRules.FeetToMeters, FallSource.Climb, minDice: 1);
    }
}
