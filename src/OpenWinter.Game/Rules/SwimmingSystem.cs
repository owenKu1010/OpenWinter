using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The rounds of swimming for players without a swim speed (tabletop rules; see <see cref="CreatureRules.CanSwim"/>): the
/// Swim check, going under the water, holding breath and drowning. Each 6-second round in deep water a Swim check is
/// rolled; short by 5 or more puts the swimmer under, where the breath lasts twice the Constitution score in rounds, then
/// a Constitution check (DC 10, +1 each further round) fails into 0 hit points, -1 and death. A pass brings the swimmer up.
/// A creature that breathes water doesn't go under. The state is in creature locals (OW_SWIM_*).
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
        int outcome = CreatureRules.SwimOutcome(swimRoll, CreatureRules.SwimBonus(_world, c));
        ints[CreatureRules.LocalSwimPass] = outcome == 0 ? 1 : 0;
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
        if (ints.GetValueOrDefault(CreatureRules.LocalUnderwater) == 0 || breathes) return;
        int breath = ints.GetValueOrDefault(CreatureRules.LocalBreath) + 1;
        ints[CreatureRules.LocalBreath] = breath;
        int over = breath - CreatureRules.BreathRounds(_world, c);
        if (over <= 0) return;
        // The check's DC is 10, and 1 more each round: the first round past the breath is 10.
        if (breathRoll + CreatureRules.Modifier(c.Abilities[NwRules.AbilityCon]) + Combat.ForkClassRules.AbilityCheckPenalty(c) + CreatureRules.EnduranceBonus(_world, c) >= 9 + over) return;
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
        if (over <= 0 || breathRoll + CreatureRules.Modifier(c.Abilities[NwRules.AbilityCon]) + CreatureRules.EnduranceBonus(_world, c) >= 9 + over) return;
        Drown(c);
    }

    void Drown(Creature c)
    {
        var ints = c.Locals.Ints;
        int stage = ints.GetValueOrDefault(CreatureRules.LocalDrowning) + 1;
        ints[CreatureRules.LocalDrowning] = stage;
        _world.Output?.SendMessage(c, "You are drowning!");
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
