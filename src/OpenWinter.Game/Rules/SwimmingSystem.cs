using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The rounds of swimming for players without a swim speed (tabletop rules; see <see cref="CreatureRules.CanSwim"/>): the
/// Swim check, going under the water, holding breath and drowning. Each 6-second round in deep water a Swim check is
/// rolled; short by 5 or more puts the swimmer under, where the breath lasts twice the Constitution score in rounds, then
/// a Constitution check (DC 10, +1 each further round) fails into 0 hit points, -1 and death. A pass brings the swimmer up.
/// A creature that breathes water doesn't go under. The state is in creature locals (OW_SWIM_*).
/// An area with the local OW_NO_AIR set has nothing to breathe: every living creature in it that breathes holds its
/// breath and then suffocates by the same checks (fork addition; rules in force or not, the area opts in).
/// </summary>
public sealed class SwimmingSystem : IWorldSystem
{
    const float Interval = 0.5f;
    readonly World _world;
    float _wait;

    public SwimmingSystem(World world) { _world = world; }

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        bool tabletop = _world.Pnp(PnpRule.Swimming);
        StepAirless();
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => x.IsPC && !x.IsDead).ToList())
        {
            if (c.Area == null) continue;
            var ints = c.Locals.Ints;
            StepDry(c);
            bool swimming = tabletop && CreatureRules.SwimSpeed(_world, c) == 0 && CreatureRules.IsSwimming(_world, c);
            if (!swimming)
            {
                if (ints.ContainsKey(CreatureRules.LocalSwimRound)) Reset(c);
                continue;
            }
            int round = (int)(_world.Time / CreatureRules.SwimRoundSeconds);
            if (ints.GetValueOrDefault(CreatureRules.LocalSwimRound, -1) == round) continue;
            ints[CreatureRules.LocalSwimRound] = round;
            Round(c, Random.Shared.Next(1, 21), Random.Shared.Next(1, 21));
        }
    }

    /// <summary>One round in the water: <paramref name="swimRoll"/> is the d20 for the Swim check, <paramref name="breathRoll"/> the one for a drowning check.</summary>
    public void Round(Creature c, int swimRoll, int breathRoll)
    {
        var ints = c.Locals.Ints;
        int outcome = ForkFreeMove.Has(_world, c) ? 0 : CreatureRules.SwimOutcome(swimRoll, CreatureRules.SwimBonus(_world, c), ForkWind.WaterDc(_world, c));   // 563-15: freedom of movement swims as if on land
        ints[CreatureRules.LocalSwimPass] = outcome == 0 ? 1 : 0;
        if (ForkGround.Active(_world, c))
        {
            // Held at the surface (request 563 item 11): swims on, doesn't go under, and the held breath starts over.
            ints[CreatureRules.LocalUnderwater] = 0;
            ints[CreatureRules.LocalBreath] = 0;
            ints[CreatureRules.LocalDrowning] = 0;
            return;
        }
        bool breathes = CreatureRules.BreathesWater(_world, c) || !CreatureRules.NeedsBreath(_world, c);
        if (outcome == 0)
        {
            ints[CreatureRules.LocalUnderwater] = 0;
            ints[CreatureRules.LocalBreath] = 0;
            ints[CreatureRules.LocalDrowning] = 0;
            return;
        }
        if (outcome == 2 && !breathes && ints.GetValueOrDefault(CreatureRules.LocalUnderwater) == 0)
        {
            ints[CreatureRules.LocalUnderwater] = 1;
            _world.Output?.SendMessage(c, "You go under the water!");
        }
        else if (outcome == 1) _world.Output?.SendMessage(c, "You struggle against the water.");
        if (breathes)
        {
            // Breathing water: the held breath starts over when that ends (request 201).
            ints[CreatureRules.LocalBreath] = 0;
            ints[CreatureRules.LocalDrowning] = 0;
            return;
        }
        if (ints.GetValueOrDefault(CreatureRules.LocalUnderwater) == 0) return;
        int breath = ints.GetValueOrDefault(CreatureRules.LocalBreath) + 1;
        ints[CreatureRules.LocalBreath] = breath;
        int over = breath - CreatureRules.BreathRounds(_world, c);
        if (over <= 0) return;
        // The check's DC is 10, and 1 more each round: the first round past the breath is 10.
        if (ForkOnceEffect.CheckPasses(_world, c, breathRoll, CreatureRules.Modifier(CreatureRules.AbilityScore(_world, c, NwRules.AbilityCon)) + Combat.ForkClassRules.AbilityCheck(_world, c, NwRules.AbilityCon, rolled: true) + CreatureRules.EnduranceBonus(_world, c), 9 + over, out _)) return;
        Drown(c);
    }

    /// <summary>A race that can't breathe air (ForkPnpDry): the rounds out of deep water, the same drowning checks when they run out.</summary>
    void StepDry(Creature c)
    {
        var ints = c.Locals.Ints;
        if (CreatureRules.DryRounds(_world, c) == 0 || CreatureRules.IsSwimming(_world, c) || !CreatureRules.NeedsBreath(_world, c))
        {
            if (ints.ContainsKey(CreatureRules.LocalDryRound))
                foreach (var name in new[] { CreatureRules.LocalDryRound, CreatureRules.LocalDryCount, CreatureRules.LocalDrowning }) ints.Remove(name);
            return;
        }
        int round = (int)(_world.Time / CreatureRules.SwimRoundSeconds);
        if (ints.GetValueOrDefault(CreatureRules.LocalDryRound, -1) == round) return;
        ints[CreatureRules.LocalDryRound] = round;
        DryRound(c, Random.Shared.Next(1, 21));
    }

    /// <summary>One round out of the water for a creature that can't breathe air.</summary>
    public void DryRound(Creature c, int breathRoll)
    {
        int count = c.Locals.Ints[CreatureRules.LocalDryCount] = c.Locals.Ints.GetValueOrDefault(CreatureRules.LocalDryCount) + 1;
        int limit = CreatureRules.DryRounds(_world, c), over = count - limit;
        if (count == 1 || count == limit / 2) _world.Output?.SendMessage(c, "You can't breathe air: get back into deep water.");
        if (over <= 0 || breathRoll + CreatureRules.Modifier(CreatureRules.AbilityScore(_world, c, NwRules.AbilityCon)) + CreatureRules.EnduranceBonus(_world, c) >= 9 + over) return;
        Drown(c);
    }

    public const string LocalNoAir = "OW_NO_AIR", LocalNoBreath = "OW_NO_BREATH", LocalAirRound = "OW_AIR_ROUND", LocalAirCount = "OW_AIR_COUNT";

    /// <summary>Doesn't breathe at all: undead, constructs, elementals, or the creature local OW_NO_BREATH.</summary>
    public static bool Breathes(Creature c) =>
        c.Race is not (Combat.CombatK.RaceUndead or Combat.CombatK.RaceConstruct or 16) && c.Locals.Ints.GetValueOrDefault(LocalNoBreath) == 0
        && !ForkUndeadTraits.Has(c, ForkUndeadTraits.NoBreath);   // 接口 222

    /// <summary>Creature local (seconds on the world clock, as an integer): until then nothing here can be breathed (request 411, <see cref="NoAir"/>).</summary>
    public const string LocalNoAirUntil = "OW_NO_AIR_UNTIL";
    public const int NoAirGiven = 1, NoAirNotApplicable = 2;
    readonly Dictionary<uint, Creature> _smothered = new();

    /// <summary>Whether the creature breathes air: not the undead, constructs, elementals, a creature that doesn't breathe, one that breathes water, or a water-subtype or aquatic one.</summary>
    public static bool BreathesAir(World w, Creature c) =>
        Breathes(c) && CreatureRules.NeedsBreath(w, c) && !CreatureRules.BreathesWater(w, c)
        && !ForkRaceGaps.HasSubtype(w, c, "Water") && !ForkRaceGaps.HasSubtype(w, c, "Aquatic");

    /// <summary>
    /// Request 411 (a slime cloud in the water): for <paramref name="seconds"/> the creature has no air to breathe, wherever it is.
    /// If it breathes air it holds its breath and then suffocates by the same checks as <see cref="LocalNoAir"/>; 2 (nothing happens)
    /// for one that doesn't breathe air. A longer give-time is kept; 0 seconds or less lets it breathe again. Both rule sets.
    /// </summary>
    public static int NoAir(World w, Creature c, float seconds)
    {
        if (c.IsDestroyed) return NoAirNotApplicable;
        if (seconds <= 0) { c.Locals.Ints.Remove(LocalNoAirUntil); c.Locals.Touch(LocalNoAirUntil); return NoAirGiven; }
        if (!BreathesAir(w, c)) return NoAirNotApplicable;
        int until = (int)Math.Ceiling(w.Time + seconds);
        if (until > c.Locals.Ints.GetValueOrDefault(LocalNoAirUntil)) { c.Locals.Ints[LocalNoAirUntil] = until; c.Locals.Touch(LocalNoAirUntil); }
        w.System<SwimmingSystem>()._smothered[c.Id] = c;
        return NoAirGiven;
    }

    /// <summary>Request 430: whether the air at a place is gone: a zone's OW_NO_AIR (1 none, -1 air in it) beats the area's.</summary>
    static bool NoAirAt(Areas.Area area, System.Numerics.Vector3 at)
    {
        int high = 0, low = 0;
        WorldObjects.AreaZones.Mark(area, at, LocalNoAir, ref high, ref low);
        return high > 0 || low == 0 && area.Locals.Ints.GetValueOrDefault(LocalNoAir) != 0;
    }

    bool NoAirHere(Creature c) =>
        c.Area != null && NoAirAt(c.Area, c.Position)
        || c.Locals.Ints.GetValueOrDefault(LocalNoAirUntil) is > 0 and var until && _world.Time < until && BreathesAir(_world, c);

    void StepAirless()
    {
        foreach (var (id, sm) in _smothered.ToList())     // a give that ran out (or its creature gone) is forgotten, dead or alive
        {
            int left = sm.IsDestroyed ? 0 : sm.Locals.Ints.GetValueOrDefault(LocalNoAirUntil);
            if (left > 0 && _world.Time < left) continue;
            _smothered.Remove(id);
            if (sm.Locals.Ints.Remove(LocalNoAirUntil)) sm.Locals.Touch(LocalNoAirUntil);
        }
        bool any = _smothered.Count > 0;
        foreach (var a in _world.Areas) if (a.Locals.Ints.GetValueOrDefault(LocalNoAir) != 0 || WorldObjects.AreaZones.Marks(a, LocalNoAir)) { any = true; break; }
        if (!any && !_airless) return;
        _airless = any;
        int round = (int)(_world.Time / CreatureRules.SwimRoundSeconds);
        foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
        {
            var ints = c.Locals.Ints;
            if (c.IsDead || c.Area == null || !NoAirHere(c) || !Breathes(c))
            {
                if (ints.ContainsKey(LocalAirRound))
                    foreach (var name in new[] { LocalAirRound, LocalAirCount, CreatureRules.LocalDrowning }) ints.Remove(name);
                continue;
            }
            if (ints.GetValueOrDefault(LocalAirRound, -1) == round) continue;
            ints[LocalAirRound] = round;
            AirlessRound(c, Random.Shared.Next(1, 21));
        }
    }
    bool _airless;

    /// <summary>One round with nothing to breathe. Breathing water is no help.</summary>
    public void AirlessRound(Creature c, int breathRoll)
    {
        int count = c.Locals.Ints[LocalAirCount] = c.Locals.Ints.GetValueOrDefault(LocalAirCount) + 1;
        int over = count - CreatureRules.BreathRounds(_world, c);
        if (count == 1) _world.Output?.SendMessage(c, "There is no air here: you hold your breath.");
        if (over <= 0 || ForkOnceEffect.CheckPasses(_world, c, breathRoll, CreatureRules.Modifier(CreatureRules.AbilityScore(_world, c, NwRules.AbilityCon)) + Combat.ForkClassRules.AbilityCheck(_world, c, NwRules.AbilityCon, rolled: true), 9 + over, out _)) return;
        Drown(c, "You are suffocating!");
    }

    /// <summary>A drowning check failed: 0 hit points, then -1, then death.</summary>
    public void Drown(Creature c, string message = "You are drowning!")
    {
        var ints = c.Locals.Ints;
        int stage = ints.GetValueOrDefault(CreatureRules.LocalDrowning) + 1;
        ints[CreatureRules.LocalDrowning] = stage;
        _world.Output?.SendMessage(c, message);
        int hp = HitPoints.Current(c);
        if (stage >= 3) { HitPoints.Kill(_world, c, GameObject.InvalidId); return; }
        // 0 hit points, then -1.
        int amount = stage == 1 ? hp : hp > 0 ? hp + 1 : 1;
        if (amount > 0) HitPoints.Damage(_world, c, GameObject.InvalidId, new Dictionary<int, int> { [1] = amount }, 0, ignoreReductions: true);
    }

    void Reset(Creature c)
    {
        foreach (var name in new[] { CreatureRules.LocalSwimRound, CreatureRules.LocalSwimPass, CreatureRules.LocalUnderwater, CreatureRules.LocalBreath, CreatureRules.LocalDrowning })
            c.Locals.Ints.Remove(name);
    }
}
