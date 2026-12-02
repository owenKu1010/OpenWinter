using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Climbing without a climb speed (a fork addition, tabletop rules; PHB p.69 Climb; the user, 2026-12-02: as the book has
/// it). A player of any race may go onto the rock faces and ledges that only climbers stand on. Each round of 6 seconds
/// there it makes a Climb check (the Climb skill's modifier, or Strength without the skill, less the load; DC 15, a rough
/// natural rock wall, or the module local OW_CLIMB_DC): a pass moves at a quarter of its speed that round, a fail by 4 or
/// less makes no headway, a fail by 5 or more and it falls to the ground below, 1d6 for every 10 feet (at least 1d6).
/// While climbing it loses its Dexterity bonus to AC. Classic rules leave rock faces to the races with a climb speed.
/// Not restored: accelerated climbing (half speed at -5), catching a falling companion, and the other walls' DCs.
/// </summary>
public static class ForkClimb
{
    public const string RoundLocal = "OW_CLIMB_ROUND", PassLocal = "OW_CLIMB_OK", DcLocal = "OW_CLIMB_DC";
    public const int DefaultDc = 15;
    const double Round = 6.0;
    const int Bludgeoning = 1;

    public static Func<int> Dice = () => Random.Shared.Next(20) + 1;

    /// <summary>A player who may climb rock faces by the Climb skill: tabletop rules, no climb speed of its own.</summary>
    public static bool BySkill(World w, Creature c) =>
        c.IsPC && !c.IsDead && ForkRaceGaps.Tabletop(w) && !CreatureRules.IsClimber(c) && CreatureRules.ClimbSpeed(w, c) <= 0;

    /// <summary>Climbing by the skill right now: on a rock face.</summary>
    public static bool Climbing(World w, Creature c) => BySkill(w, c) && CreatureRules.IsClimbing(w, c);

    public static int Dc(World w) => w.Module.Locals.Ints.GetValueOrDefault(DcLocal) is > 0 and var dc ? dc : DefaultDc;

    /// <summary>The Climb check's modifier: the skill (or Strength without it), and the load.</summary>
    public static int Bonus(World w, Creature c)
    {
        var skills = w.System<Skills.SkillSystem>();
        int skill = skills.Added("Climb");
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
        return ThisRound(w, c) ? 0.25f : 0f;
    }

    /// <summary>Climbing costs the Dexterity bonus to AC.</summary>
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
        int outcome = Outcome(roll + Bonus(w, c), Dc(w));
        c.Locals.Ints[PassLocal] = outcome == 0 ? 1 : 0;
        if (outcome == 1) w.Output?.SendMessage(c, "You can't find a hold and make no headway.");
        if (outcome == 2) Fall(w, c);
        return outcome == 0;
    }

    /// <summary>Falls off the rock face to the nearest ground: 1d6 for each 10 feet, at least 1d6.</summary>
    public static void Fall(World w, Creature c)
    {
        c.Locals.Ints.Remove(PassLocal);
        c.Locals.Ints.Remove(RoundLocal);
        if (c.Area?.Walkmesh is not { } walk || walk.NearestWalkable(c.Position) is not { } ground) return;
        float feet = Math.Max(0f, c.Position.Z - ground.Z) / CreatureRules.FeetToMeters;
        c.Position = ground;
        c.Area.CreatureGrid.Update(c);
        w.MarkChanged(c);
        w.Output?.SendMessage(c, "You lose your hold and fall!");
        int dice = Math.Max(1, (int)(feet / 10f)), damage = 0;
        for (int i = 0; i < dice; i++) damage += Random.Shared.Next(1, 7);
        HitPoints.Damage(w, c, GameObject.InvalidId, new Dictionary<int, int> { [Bludgeoning] = damage }, 0, ignoreReductions: true);
    }
}
