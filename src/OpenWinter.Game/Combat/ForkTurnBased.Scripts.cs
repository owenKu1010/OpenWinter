using System.Runtime.CompilerServices;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// 接口 11: turn-based combat as scripts see it. The module's local strings name scripts for the start and end of an
/// encounter (run on its area) and of a creature's turn (run on the creature); an area with the local int
/// <see cref="NoTurnBased"/> never holds an encounter. The scripts run once the engine has finished the change that
/// raised them (at the latest at the next step), so one may end a turn or the encounter itself.
/// </summary>
public sealed partial class ForkTurnBased
{
    /// <summary>Area local int: 1 bars turn-based combat there (an encounter under way goes back to real time).</summary>
    public const string NoTurnBased = "OW_NO_TURN_BASED";

    public const string BeginScript = "OW_TB_BEGIN_SCRIPT", EndScript = "OW_TB_END_SCRIPT",
        TurnBeginScript = "OW_TB_TURN_BEGIN_SCRIPT", TurnEndScript = "OW_TB_TURN_END_SCRIPT";

    /// <summary>Test hook: an event script is about to run (the module variable, the script, the object it runs on).</summary>
    public static Action<string, string, uint>? Raised;

    // At most so many scripts in one go: a pair of scripts that end every turn they are told of goes on at the next step.
    const int MostScriptsAtOnce = 32;

    sealed class Waits
    {
        public readonly Queue<(string Variable, string Script, uint On)> Queue = new();
        public bool Running;
    }

    // Outside the instance, so that a saved game does not bring it along.
    static readonly ConditionalWeakTable<ForkTurnBased, Waits> _waits = new();

    static bool Barred(Area? area) => area != null && area.Locals.Ints.GetValueOrDefault(NoTurnBased) != 0;

    void Raise(string variable, uint on)
    {
        if (_world.Module.Locals.Strings.GetValueOrDefault(variable) is { Length: > 0 } script)
            _waits.GetValue(this, _ => new()).Queue.Enqueue((variable, script, on));
    }

    /// <summary>The NWNX event of a creature's own round beginning (request 706-14; data CREATURE, TURNBASED).</summary>
    public const string RoundStartEvent = "OW_ON_ROUND_START";

    // In the queue with the turn scripts, so that it comes after them and in their order.
    void RaiseRound(uint on) => _waits.GetValue(this, _ => new()).Queue.Enqueue((RoundStartEvent, "", on));

    // The turn under way is about to be over: its owner's script, unless it is a readied action or already closed.
    void TurnOver()
    {
        if (_order?.Find(_order.Current) is { Budget.Limit: ForkTurnBudget.Limits.Full or ForkTurnBudget.Limits.OneAction } e)
            Raise(TurnEndScript, e.Id);
    }

    void Flush()
    {
        if (!_waits.TryGetValue(this, out var w) || w.Running) return;
        w.Running = true;
        try
        {
            for (int n = 0; n < MostScriptsAtOnce && w.Queue.TryDequeue(out var next); n++)
            {
                if (_world.Get(next.On) is not { IsDestroyed: false } who) continue;
                if (next.Variable == RoundStartEvent)
                {
                    Nwnx.NwnxEvent.Begin(_world, RoundStartEvent, who)?.Add("CREATURE", who).Add("TURNBASED", 1).Fire();
                    continue;
                }
                Raised?.Invoke(next.Variable, next.Script, next.On);
                _world.Scripts?.Run(next.Script, next.On);
            }
        }
        finally { w.Running = false; }
    }

    // ---- what scripts ask

    /// <summary>A creature in the encounter; an area (or the module) with the encounter in it.</summary>
    public bool Involves(GameObject? o) => _order != null && o switch
    {
        null => true,
        Creature c => InEncounter(c),
        Area a => a.Id == _area,
        _ => o == _world.Module || o.Area?.Id == _area,
    };

    /// <summary>The round under way: 0 the surprise round, 1 the first regular one; -1 without an encounter.</summary>
    public int Round => _order?.Round ?? -1;

    /// <summary>
    /// What the creature could still do, as bits: 1 standard, 2 move, 4 full-round, 8 swift, 16 immediate, 32 a 5-foot
    /// step. In real time what the round's used actions allow.
    /// </summary>
    public int ActionsLeft(Creature c)
    {
        int bits = 0;
        void Add(int bit, TurnActionKind kind, int cost) { if (Can(c, kind, cost) == TurnRefusal.None) bits |= bit; }
        Add(1, TurnActionKind.Skill, TurnEconomy.Standard);
        Add(2, TurnActionKind.Skill, TurnEconomy.Move);
        Add(4, TurnActionKind.Skill, TurnEconomy.FullRound);
        Add(8, TurnActionKind.Feat, TurnEconomy.Swift);
        Add(16, TurnActionKind.Feat, TurnEconomy.Immediate);
        Add(32, TurnActionKind.FiveFootStep, 0);
        return bits;
    }

    /// <summary>Feet the creature could still move this turn; 0 off turn and in real time.</summary>
    public float FeetLeft(Creature c) => InEncounter(c) ? Option(c, TurnActionKind.Move, TurnEconomy.Move, 0).Feet : 0;

    /// <summary>Back to real time at once (a script's word). False without an encounter.</summary>
    public bool Stop()
    {
        if (_order == null) return false;
        Finish(Hooked());
        Flush();
        return true;
    }
}
