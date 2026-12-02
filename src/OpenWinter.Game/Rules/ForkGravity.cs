using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>The gravity of a place (Dungeon Master's Guide, planar traits).</summary>
public enum Gravity { Normal, Heavy, Light, None, Objective, Subjective }

/// <summary>
/// Gravity (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it off), for planes and for what Genesis makes.
/// Never guessed: the local int OW_GRAVITY of a trigger, or else of the area, is a <see cref="Gravity"/>: 1 heavy, 2 light, 3 none,
/// 4 objective directional, 5 subjective directional; 0 or nothing is normal. Without it, the area's local string OW_PLANE_GRAVITY
/// (the planes system's word: heavy, light, none, objective, subjective, or the number); without that, the gravity trait of the
/// area's plane, which the planes system keeps (<see cref="IPlaneRules.Trait"/>, trait <see cref="PlaneTrait"/>).
/// Heavy: -2 on attacks and on Balance, Climb, Jump, Ride, Swim and Tumble; things weigh twice as much, ranges are halved, and
/// falling does 1d10 a 10 feet (at most 20d10). Light: -2 on attacks and on Balance, Ride, Swim and Tumble, +2 on Climb and Jump;
/// things weigh half as much, ranges are doubled, falling does 1d4 a 10 feet (at most 20d4). None: creatures float, nothing weighs
/// anything and nobody falls. Objective directional: normal strength, only "down" is elsewhere. Subjective directional: each creature
/// with a mind picks its own "down" (a free action, a Wisdom check DC 16, once a round, 6 more each round in a row) and falls that way
/// 150 feet the first round and 300 a round after; the mindless and what nobody holds float.
/// Weight, ranges and falling belong to other systems, which ask <see cref="WeightFactor"/>, <see cref="RangeFactor"/> and
/// <see cref="FallDie"/>. <see cref="ForkGravitySystem"/> puts the penalties on creatures where a player is (tagged OW_GRAVITY).
/// </summary>
public static class ForkGravity
{
    public const string GravityLocal = "OW_GRAVITY", PlaneLocal = "OW_PLANE_GRAVITY", Tag = "OW_GRAVITY";
    /// <summary>The planes system's number for the gravity trait (<see cref="IPlaneRules.Trait"/>; its values are a <see cref="Gravity"/>).</summary>
    public const int PlaneTrait = 2;
    public const int MaxFallDice = 20, ChangeDownDc = 16, ChangeDownEach = 6, FirstFallFeet = 150, FallFeet = 300;

    /// <summary>The gravity at a place; always normal under classic rules.</summary>
    public static Gravity Of(World w, Area area, Vector3 at)
    {
        if (!w.Pnp(PnpRule.Environment)) return Gravity.Normal;
        int marked = ForkTerrain.Marked(area, at, GravityLocal);
        if (marked > 0) return marked <= (int)Gravity.Subjective ? (Gravity)marked : Gravity.Normal;
        if (area.Locals.Strings.GetValueOrDefault(PlaneLocal) is { Length: > 0 } word) return Parse(word);
        var planes = ForkPlaneRules.Of(w);
        if (ForkPlanes.LayerTrait(w, planes.Of(area), ForkPlanes.LayerOf(area), "Gravity") is { } layered) return Parse(layered);   // a layer unlike its plane (G8)
        int? trait = planes.Trait(planes.Of(area), PlaneTrait);
        return trait is > 0 and <= (int)Gravity.Subjective ? (Gravity)trait.Value : Gravity.Normal;
    }

    /// <summary>
    /// The planes' word for a gravity (normal, heavy, light, none, objective, subjective; the planes system's local string
    /// OW_PLANE_GRAVITY, set on an area unlike its plane) or its number; anything else is normal.
    /// </summary>
    public static Gravity Parse(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Contains(',')) return Gravity.Normal;
        if (int.TryParse(text, out int n)) return n is > 0 and <= (int)Gravity.Subjective ? (Gravity)n : Gravity.Normal;
        return Enum.TryParse(text, true, out Gravity g) && Enum.IsDefined(g) ? g : Gravity.Normal;
    }

    /// <summary>The gravity where the creature is.</summary>
    public static Gravity Of(World w, Creature c) => c.Area is { } area ? Of(w, area, c.Position) : Gravity.Normal;

    /// <summary>
    /// What gravity adds to the DC of a climb by the skill (<see cref="ForkClimb.GravityDc"/>): where skills.2da has a Climb
    /// row the gravity's -2 or +2 is already on the skill (<see cref="SkillChanges"/>), so nothing; without one (the check
    /// falls back on Strength) +2 in heavy gravity and -2 in light.
    /// </summary>
    public static int ClimbDc(World w, Creature c) =>
        w.System<Skills.SkillSystem>().Added("Climb") >= 0 ? 0 : Of(w, c) switch { Gravity.Heavy => 2, Gravity.Light => -2, _ => 0 };

    /// <summary>Whether the creature floats where it is: no gravity, or subjective gravity (it moves by falling where it will).</summary>
    public static bool Floats(World w, Creature c) => Of(w, c) is Gravity.None or Gravity.Subjective;

    /// <summary>What things weigh where the creature is, as a factor of their weight.</summary>
    public static float WeightFactor(World w, Creature c) => Of(w, c) switch { Gravity.Heavy => 2f, Gravity.Light => 0.5f, Gravity.None => 0f, _ => 1f };

    /// <summary>The factor on the range of what is thrown or shot from where the creature is.</summary>
    public static float RangeFactor(World w, Creature c) => Of(w, c) switch { Gravity.Heavy => 0.5f, Gravity.Light => 2f, _ => 1f };

    /// <summary>Creature local int: the percent taken off its falling and collision damage (50 = half, 100 or more = none, below 0 adds).</summary>
    public const string FallReduceLocal = "OW_FALL_REDUCE";

    /// <summary>What the creature takes of <paramref name="damage"/> from a fall or from being thrown into something (<see cref="FallReduceLocal"/>; rounded down, at least 1 short of 100 percent).</summary>
    public static int FallHurt(Creature c, int damage)
    {
        int off = c.Locals.Ints.GetValueOrDefault(FallReduceLocal);
        if (off == 0 || damage <= 0) return damage;
        return off >= 100 ? 0 : (int)Math.Clamp((long)damage * (100 - off) / 100, 1, 100000);
    }

    /// <summary>The die of falling damage for every 10 feet where the creature is (0: it doesn't fall); at most <see cref="MaxFallDice"/>.</summary>
    public static int FallDie(World w, Creature c) => Of(w, c) switch { Gravity.Heavy => 10, Gravity.Light => 4, Gravity.None => 0, _ => 6 };

    /// <summary>The DC of the Wisdom check to change "down" in subjective gravity, after so many rounds in a row of doing it.</summary>
    public static int ChangeDown(int roundsInRow) => ChangeDownDc + ChangeDownEach * Math.Max(0, roundsInRow);

    /// <summary>Feet a creature falls toward its own "down" in subjective gravity in a round (the first, or a later one).</summary>
    public static int SubjectiveFall(bool first) => first ? FirstFallFeet : FallFeet;

    /// <summary>The skill penalties (negative) and bonuses of a gravity, by the skill's label in skills.2da.</summary>
    public static IReadOnlyList<(string Skill, int Amount)> SkillChanges(Gravity g) => g switch
    {
        Gravity.Heavy => [("Balance", -2), ("Climb", -2), ("Jump", -2), ("Ride", -2), ("Swim", -2), ("Tumble", -2)],
        Gravity.Light => [("Balance", -2), ("Ride", -2), ("Swim", -2), ("Tumble", -2), ("Climb", 2), ("Jump", 2)],
        _ => [],
    };

    /// <summary>What a gravity takes off attacks.</summary>
    public static int AttackPenalty(Gravity g) => g is Gravity.Heavy or Gravity.Light ? 2 : 0;
}

/// <summary>Puts the penalties of heavy and light gravity on the creatures in areas where a player is.</summary>
public sealed class ForkGravitySystem : IWorldSystem
{
    public const string AppliedLocal = "OW_GRAVITY_ON";
    const float Interval = 0.5f;
    readonly World _world;
    float _wait;

    public ForkGravitySystem(World world) => _world = world;

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        var watched = _world.AllObjects.OfType<Creature>().Where(c => c.IsPC && c.Area != null).Select(c => c.Area).ToHashSet();
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(c => c.Area != null && watched.Contains(c.Area)
            || c.Locals.Ints.ContainsKey(AppliedLocal)).ToList())
            Update(c);
    }

    /// <summary>Makes the creature's gravity penalties those of where it is.</summary>
    public void Update(Creature c)
    {
        var g = c.IsDead ? Gravity.Normal : ForkGravity.Of(_world, c);
        int on = c.Locals.Ints.GetValueOrDefault(AppliedLocal);
        bool penalised = ForkGravity.AttackPenalty(g) > 0;
        if (on == (int)g && (!penalised || c.Effects.Any(e => e.Tag == ForkGravity.Tag))) return;
        var fx = _world.System<EffectSystem>();
        fx.RemoveWhere(c, e => e.Tag == ForkGravity.Tag);
        if (g == Gravity.Normal) c.Locals.Ints.Remove(AppliedLocal);
        else c.Locals.Ints[AppliedLocal] = (int)g;
        c.Locals.Touch(AppliedLocal);
        if (!penalised) return;
        var k = EffectConstants.Of(_world);
        Apply(c, k, "EFFECT_TYPE_ATTACK_DECREASE", ForkGravity.AttackPenalty(g), 0);
        var skills = _world.Resources.TwoDA("skills");
        foreach (var (label, amount) in ForkGravity.SkillChanges(g))
            for (int s = 0; s < skills.RowCount; s++)
                if (skills.Get(s, "Label").Equals(label, StringComparison.OrdinalIgnoreCase))
                {
                    Apply(c, k, amount < 0 ? "EFFECT_TYPE_SKILL_DECREASE" : "EFFECT_TYPE_SKILL_INCREASE", s, Math.Abs(amount));
                    break;
                }
    }

    void Apply(Creature c, EffectConstants k, string type, int a, int b)
    {
        var e = new Effect { Type = k[type], SubType = k.Extraordinary, Creator = c.Id, Tag = ForkGravity.Tag, IgnoreImmunity = true };
        e.Ints[0] = a;
        e.Ints[1] = b;
        _world.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
    }
}
