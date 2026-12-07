using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The rule clock during an encounter, and who is in one (a fork addition).
/// Effects, timers, heartbeats and the calendar run on <see cref="World.RuleTime"/>. While an encounter is under way that clock
/// stands at the turn under way: encounter start + <see cref="ForkTurnOrder.Elapsed"/>, six seconds a round, each combatant's
/// turns exactly six seconds apart (d20 SRD 3.5 "The Combat Round": a round is 6 seconds, and an effect that lasts a number of
/// rounds ends just before the same initiative count it began on). The action clock (<see cref="World.Time"/>) goes on as ever.
/// </summary>
public sealed partial class ForkTurnBased
{
    /// <summary>Friends this near a combatant, and enemies this near that perceive it or that it perceives, are in the fight
    /// with it (metres; 100 ft, the distance of an encounter in the open).</summary>
    public const float AllyRange = 30f;

    /// <summary><see cref="World.RuleTime"/> when the encounter began.</summary>
    double _ruleStart;

    /// <summary>The rule time of the turn under way; the rule clock as it is without an encounter.</summary>
    public double RuleTarget => _order == null ? _world.RuleTime : _ruleStart + _order.Elapsed;

    /// <summary><see cref="World.RuleStep"/>, set only while an encounter is on: the rule clock goes only up to the turn under way.</summary>
    float RuleSeconds(float dt)
    {
        if (_order != null) return (float)Math.Max(0, RuleTarget - _world.RuleTime);
        HoldRules(false);
        return dt;
    }

    // The rule clock is held only during an encounter: without one World.RuleStep stays null, so that what keys on it
    // (World.AfterAction, a script's short DelayCommand) is as it ever was.
    void HoldRules(bool on)
    {
        bool mine = _world.RuleStep is { } f && ReferenceEquals(f.Target, this);
        if (on && !mine) _world.RuleStep = RuleSeconds;
        else if (!on && mine) _world.RuleStep = null;
    }

    /// <summary>
    /// Who fights when <paramref name="a"/> turns on <paramref name="b"/>: the two of them, then, of the living creatures in the
    /// area, every enemy of one already in that it or the other perceives within <see cref="AllyRange"/>, and every friend
    /// within that distance of one already in. Neutral bystanders stay out. (Perceiving alone reached across a whole area:
    /// a creature heard sixty metres off, or one that heard it, came into the fight, and the friends of that one after it.) Aware (it acts in a surprise round, SRD "Surprise"): the one that starts
    /// it, and whoever sees or hears an enemy among the combatants.
    /// </summary>
    public List<(Creature Creature, bool Aware)> Gather(Creature a, Creature b)
    {
        var result = new List<(Creature, bool)>();
        if (a.Area == null || a.Area != b.Area || !Fights(a) || !Fights(b)) return result;
        var factions = _world.Factions;
        var pool = a.Area.Objects.OfType<Creature>().Where(c => Fights(c) && c.Area == a.Area && c != a && c != b).ToList();
        var inFight = new List<Creature> { a, b };
        bool Enemies(Creature x, Creature y) => factions.IsEnemy(x, y) || factions.IsEnemy(y, x);
        bool Perceives(Creature x, Creature y) => x.Society.Seen.Contains(y.Id) || x.Society.Heard.Contains(y.Id);
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (var c in pool.ToList())
            {
                bool joins = inFight.Any(m => System.Numerics.Vector3.Distance(c.Position, m.Position) <= AllyRange
                    && (Enemies(c, m) ? Perceives(c, m) || Perceives(m, c) : factions.IsFriend(c, m)));
                if (!joins) continue;
                pool.Remove(c);
                inFight.Add(c);
                grew = true;
            }
        }
        foreach (var c in inFight)
            result.Add((c, c == a || inFight.Any(m => m != c && Enemies(c, m) && Perceives(c, m))));
        return result;
    }

    /// <summary><paramref name="a"/> turns on <paramref name="b"/>: an encounter begins among those <see cref="Gather"/> finds.</summary>
    public bool Begin(Creature a, Creature b) => Begin(Gather(a, b));
}
