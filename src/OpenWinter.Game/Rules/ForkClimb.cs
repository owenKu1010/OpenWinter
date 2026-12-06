using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Climbing without a climb speed (a fork addition, tabletop rules; PHB p.69 Climb; the user, 2026-12-02: as the book has
/// it). A player of any race may go onto the rock faces and ledges that only climbers stand on. Each round of 6 seconds
/// there it makes a Climb check (the Climb skill's modifier, or Strength without the skill, less the load) against the face's
/// DC: the local int OW_CLIMB_DC of a trigger there, else of the area, else of the module, else 15 (a rough natural rock wall);
/// -1 on a trigger or area is a face with no holds, which it drops off. A pass moves at a quarter of its speed that round
/// (half with OW_CLIMB_FAST set on the climber, accelerated climbing, at -5); a fail by 4 or less makes no headway; a fail by
/// 5 or more and it falls to the ground below, 1d6 for every 10 feet (at least 1d6, at most 20d6). Damage taken while
/// climbing asks for a check at once, and any fail is a fall. While climbing it loses its Dexterity bonus to AC and its
/// shield's. Classic rules leave rock faces to the races with a climb speed. Not restored: catching a falling companion.
/// Gravity (G1's ForkGravity) adds to the DC through <see cref="GravityDc"/> and sets the fall's die (d10 heavy, d4 light;
/// with none there is no fall).
/// </summary>
public static class ForkClimb
{
    public const string RoundLocal = "OW_CLIMB_ROUND", PassLocal = "OW_CLIMB_OK", DcLocal = "OW_CLIMB_DC", FastLocal = "OW_CLIMB_FAST";
    public const int DefaultDc = 15, NoHolds = -1, FastPenalty = 5, MaxFallDice = 20;
    const double Round = 6.0;
    const int Bludgeoning = 1;
    [ThreadStatic] static bool _falling;

    public static Func<int> Dice = () => Random.Shared.Next(20) + 1;
    /// <summary>What gravity adds to a climb's DC (+2 heavy, -2 light, where the skill doesn't carry it already).</summary>
    public static Func<World, Creature, int> GravityDc = ForkGravity.ClimbDc;

    /// <summary>A player who may climb rock faces by the Climb skill: tabletop rules, no climb speed of its own.</summary>
    public static bool BySkill(World w, Creature c) =>
        c.IsPC && !c.IsDead && ForkRaceGaps.Tabletop(w) && w.Pnp(PnpRule.Climb) && !CreatureRules.IsClimber(c) && CreatureRules.ClimbSpeed(w, c) <= 0;

    /// <summary>Climbing by the skill right now: on a rock face.</summary>
    public static bool Climbing(World w, Creature c) => BySkill(w, c) && CreatureRules.IsClimbing(w, c);

    public static int Dc(World w) => w.Module.Locals.Ints.GetValueOrDefault(DcLocal) is > 0 and var dc ? dc : DefaultDc;

    /// <summary>The DC of the face the creature is on: a trigger's or the area's OW_CLIMB_DC, else the module's, else 15; -1 no holds.</summary>
    public static int Dc(World w, Creature c)
    {
        int marked = c.Area is { } area ? ForkTerrain.Marked(area, c.Position, DcLocal, lowest: true) : 0;
        if (marked < 0) return NoHolds;
        return (marked > 0 ? marked : Dc(w)) + GravityDc(w, c);
    }

    public static bool Fast(Creature c) => c.Locals.Ints.GetValueOrDefault(FastLocal) != 0;

    /// <summary>The Climb check's modifier: the skill (or Strength without it), and the load.</summary>
    public static int Bonus(World w, Creature c)
    {
        var skills = w.System<Skills.SkillSystem>();
        int skill = skills.Found("Climb");
        int bonus = skill >= 0 ? skills.Bonus(c, skill)
            : CreatureRules.Modifier(c.Abilities[NwRules.AbilityStr]) - CreatureRules.ExtraArmourCheckPenalty(w, c) + Combat.ForkClassRules.AbilityCheckPenalty(c);
        return bonus - CreatureRules.LoadCheckPenalty(c);
    }

    /// <summary>How the check went: 0 pass, 1 no headway (short by 4 or less), 2 a fall (by 5 or more).</summary>
    public static int Outcome(int total, int dc) => total >= dc ? 0 : total > dc - 5 ? 1 : 2;

    /// <summary>The factor on movement while climbing by the skill: a quarter on a passed round, 0 otherwise; 1 when not climbing.</summary>
    public static float SpeedFactor(World w, Creature c)
    {
        if (!Climbing(w, c)) return 1f;
        return ThisRound(w, c) ? Fast(c) ? 0.5f : 0.25f : 0f;
    }

    /// <summary>Climbing costs the Dexterity bonus to AC, and the shield's (both hands are on the wall).</summary>
    public static bool LosesDex(World w, Creature c) => Climbing(w, c);

    /// <summary>This round's check, rolled the first time it is asked: whether the climber moves.</summary>
    static bool ThisRound(World w, Creature c)
    {
        var ints = c.Locals.Ints;
        int round = (int)(w.Time / Round);
        if (ints.GetValueOrDefault(RoundLocal, -1) == round) return ints.GetValueOrDefault(PassLocal) != 0;
        ints[RoundLocal] = round;
        return Check(w, c, Dice());
    }

    /// <summary>One round's Climb check with this d20: true when it moves; a fall by 5 or more drops it to the ground.</summary>
    public static bool Check(World w, Creature c, int roll)
    {
        int dc = Dc(w, c);
        if (dc == NoHolds) { Fall(w, c); return false; }
        int outcome = Outcome(roll + Bonus(w, c) - (Fast(c) ? FastPenalty : 0), dc);
        c.Locals.Ints[PassLocal] = outcome == 0 ? 1 : 0;
        if (outcome == 1) w.Output?.SendMessage(c, "You can't find a hold and make no headway.");
        if (outcome == 2) Fall(w, c);
        return outcome == 0;
    }

    /// <summary>Hurt while climbing: a Climb check against the face at once, and any fail is a fall (PHB p.69).</summary>
    public static void TookDamage(World w, Creature c)
    {
        if (_falling || !Climbing(w, c)) return;     // a fall's own damage is not a new reason to fall
        int dc = Dc(w, c);
        if (dc == NoHolds || Dice() + Bonus(w, c) < dc) Fall(w, c);
    }

    /// <summary>Falls off the rock face to the nearest ground: 1d6 for each 10 feet, at least 1d6 (the die is gravity's, <see cref="ForkGravity.FallDie"/>).</summary>
    public static void Fall(World w, Creature c)
    {
        // No new check until the next round: the landing spot can itself read as a face (under a chest, a torch,
        // a table), and a check every tick there fell it again and again within a moment.
        c.Locals.Ints[PassLocal] = 0;
        c.Locals.Ints[RoundLocal] = (int)(w.Time / Round);
        if (ForkGravity.Of(w, c) == Gravity.None) return;               // nothing pulls it down: it lets go and floats
        if (c.Area?.Walkmesh is not { } walk || walk.NearestWalkable(c.Position) is not { } ground) return;
        float feet = Math.Max(0f, c.Position.Z - ground.Z) / CreatureRules.FeetToMeters;
        c.Position = ground;
        c.Area.CreatureGrid.Update(c);
        w.MarkChanged(c);
        w.Output?.SendMessage(c, "You lose your hold and fall!");
        if (w.System<ForkFlight>().Catch(c, feet * CreatureRules.FeetToMeters)) return;      // a friend aloft may catch it
        int reduce = ForkBonuses.FallReduce(w, c);   // request 451
        feet = Math.Max(0f, feet - reduce);
        if (reduce > 0 && feet < 10f) return;
        int dice = Math.Clamp((int)(feet / 10f), 1, MaxFallDice), damage = 0, die = ForkGravity.FallDie(w, c);
        for (int i = 0; i < dice; i++) damage += Random.Shared.Next(1, die + 1);
        damage = ForkGravity.FallHurt(c, damage);
        if (damage <= 0) return;
        _falling = true;
        try { HitPoints.Damage(w, c, GameObject.InvalidId, new Dictionary<int, int> { [Bludgeoning] = damage }, 0, ignoreReductions: true); }
        finally { _falling = false; }
    }
}
