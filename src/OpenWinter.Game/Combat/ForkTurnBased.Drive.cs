using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Turn-based combat joined to the fight itself (a fork addition): a creature going into combat starts an encounter
/// (<see cref="CombatSystem.CombatEntered"/>, <see cref="Gather"/>), everyone in it but the one whose turn it is stands
/// still (<see cref="ActGates"/>), and that one's round of attacks begins and ends with its turn
/// (<see cref="CombatSystem.RoundDriver"/>). A creature no player gives orders to (<see cref="Awaited"/>) has a turn of six seconds of
/// acting and ends it when it has nothing left to do; a turn that waits for a player has no limit and ends when the player ends
/// it with <see cref="EndTurn"/>. When no two enemies are left the world goes back to real time.
/// </summary>
public sealed partial class ForkTurnBased
{
    /// <summary>How long a creature without a player may stand with nothing queued before its turn is passed.</summary>
    public const float IdleSeconds = 0.5f;

    // What started the encounter that is to begin at the next step (the event comes in the middle of an attack order).
    uint _startA, _startB;
    // Of the turn under way: seconds spent acting, and seconds with nothing queued.
    double _acted, _idle;

    /// <summary>Seconds of acting left in the turn under way.</summary>
    public double TurnSecondsLeft => _order == null ? 0 : Math.Max(0, ForkTurnOrder.RoundSeconds - _acted);

    bool Driver(Creature c) => _order?.Find(c.Id) != null;

    ActHold Gate(GameObject o) =>
        _order != null && o is Creature c && _order.Current != c.Id && _order.Find(c.Id) != null ? ActHold.Hold : ActHold.None;

    // Which combat system this one listens to: kept outside the instance, so that a saved game does not bring it along.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CombatSystem, ForkTurnBased> Listening = new();

    // Listens for creatures going into combat always (that costs nothing); drives the rounds and holds the others only
    // while an encounter is on, so that nothing is different without one.
    CombatSystem Hooked()
    {
        var combat = _world.System<CombatSystem>();
        TellStatus();
        HoldRules(_order != null);      // after loading a game saved in an encounter
        if (!Listening.TryGetValue(combat, out var who) || !ReferenceEquals(who, this))
        {
            Listening.AddOrUpdate(combat, this);
            combat.CombatEntered += OnEntered;
            // A fight that began before this first step was not heard of: taken up from two enemies already in combat.
            if (_order == null && _startA == 0 && Enabled(_world))
                foreach (var area in _world.Areas)
                {
                    if (Barred(area)) continue;
                    var fighting = area.Objects.OfType<Creature>().Where(c => c.InCombat && Fights(c)).ToList();
                    var first = fighting.FirstOrDefault(c => fighting.Any(o => o != c && _world.Factions.IsEnemy(c, o)));
                    if (first == null) continue;
                    (_startA, _startB) = (first.Id, fighting.First(o => o != first && _world.Factions.IsEnemy(first, o)).Id);
                    break;
                }
        }
        bool mine = ReferenceEquals(combat.RoundDriver?.Target, this);
        if (_order != null && mine && !ReferenceEquals(_world.ActionCostGate?.Target, this)) _world.ActionCostGate = CostGate;
        if (_order != null && !mine)
        {
            combat.RoundDriver = Driver;
            combat.SwingGate = Swing;
            _world.ActionCostGate = CostGate;
            combat.FullAttackGate = FullAttackNow;
            _world.ActGates.Remove(Gate);
            _world.ActGates.Add(Gate);
        }
        else if (_order == null && mine)
        {
            combat.RoundDriver = null;
            if (ReferenceEquals(combat.SwingGate?.Target, this)) combat.SwingGate = null;
            if (ReferenceEquals(_world.ActionCostGate?.Target, this)) _world.ActionCostGate = null;
            if (ReferenceEquals(combat.FullAttackGate?.Target, this)) combat.FullAttackGate = null;
            _world.ActGates.Remove(Gate);
        }
        return combat;
    }

    void OnEntered(Creature c, GameObject? foe)
    {
        if (!Enabled(_world) || Barred(c.Area)) return;
        if (_order != null)
        {
            // It turns on one that is in the fight, or one in the fight turns on it: both are in.
            if (foe is Creature other && (InEncounter(c) || InEncounter(other))) { Join(c); Join(other); }
            return;
        }
        if (_startA == 0 && foe is Creature f && f != c && c.Area != null && c.Area == f.Area) (_startA, _startB) = (c.Id, f.Id);
    }

    public void Step(float dt)
    {
        Drive(dt);
        Flush();
    }

    void Drive(float dt)
    {
        var combat = Hooked();
        OfferEndTurn();
        if (_order == null)
        {
            if (_startA == 0) return;
            var (a, b) = (_world.Get<Creature>(_startA), _world.Get<Creature>(_startB));
            _startA = _startB = 0;
            if (a != null && b != null && Enabled(_world)) Begin(a, b);
            if (_order == null) return;
            Hooked();
        }
        if (!Enabled(_world) || Barred(_world.Get(_area) as Areas.Area) || !Opposed()) { Finish(combat); return; }
        if (_world.Get<Creature>(_order.Current) is not { } c || !Fights(c) || c.Area!.Id != _area) { Next(combat); return; }

        KeepInCombat(combat, c);
        Walked(c);
        // Something queued, or an attack order the turn still has attacks for.
        bool busy = c.Actions.Count > 0 || !_swingsDone && combat.TargetOf(c) != GameObject.InvalidId;
        bool waits = Awaited(c);
        if (busy) { _acted += dt; _idle = 0; } else if (!waits) _idle += dt;      // a player may think as long as it likes
        // A turn that waits for a player ends only when the player says so (EndTurn); the six seconds of acting and the idle pass are for the rest.
        if (!waits && (_acted >= ForkTurnOrder.RoundSeconds || !busy && _idle >= IdleSeconds)) Next(combat);
    }

    /// <summary>The one whose turn it is ends it (the player's button). False when it is not that creature's turn.</summary>
    public bool EndTurn(Creature c)
    {
        if (_order == null || _order.Current != c.Id) return false;
        Next(Hooked());
        Flush();
        return true;
    }

    // The turn under way ends, its round of attacks with it, and the next begins.
    void Next(CombatSystem combat)
    {
        if (_order == null) return;
        if (_world.Get<Creature>(_order.Current) is { } done && Fights(done)) combat.EndRound(done);
        _acted = _idle = 0;
        _walker = 0;
        _stepFeet = 0;
        _full = _swingsDone = false;
        if (_order == null) return;                      // a script of the round's end may have ended it
        if (Advance() is not { } c) { if (_order != null) Finish(combat); return; }
        // Under party control its player goes over to it first (what its AI had queued is dropped).
        _world.System<ForkPartyControl>().TurnStart(c);
        combat.BeginRound(c);
        Rules.ForkBonuses.TurnBegan(c);   // request 455: what lasted until its next turn ends
        TellTurn();
        // A creature without a player that has nothing queued decides now, as it would at the end of a round.
        if (!Awaited(c) && c.Actions.Count == 0) _world.RunEvent(c, "ScriptEndRound", new EventContext());
    }

    void Finish(CombatSystem combat)
    {
        if (_order == null) return;
        // The round of the one acting is open; the clock takes it over from here.
        if (_world.Get<Creature>(_order.Current) is { } c && Fights(c)) combat.EndRound(c);
        _acted = _idle = 0;
        End();
        Hooked();
    }

    const float MetresPerFoot = 0.3048f, StepFeet = 5, Slack = 0.05f;
    // The one whose steps are being counted this turn, and where it stood when they last were.
    uint _walker;
    System.Numerics.Vector3 _stood;
    // Feet walked so far that may yet be the turn's 5-foot step (nothing paid for them until it is clear which).
    float _stepFeet;

    // What the one acting walked since the last step comes off its movement (SRD "Move Actions": its speed for a move
    // action, twice that when the standard action goes to a second move). Up to five feet with no other movement may
    // still be the 5-foot step ("5-Foot Step"): it becomes one if a full attack follows, a move once it goes farther.
    // Past what the turn allows it is put back where it stood.
    void Walked(Creature c)
    {
        if (_walker != c.Id) { _walker = c.Id; _stood = c.Position; return; }
        float feet = System.Numerics.Vector3.Distance(c.Position, _stood) / MetresPerFoot;
        if (feet < 0.01f) return;
        var budget = _order!.Find(c.Id)!.Budget;
        if (budget.Moved == 0 && budget.Steps == 0 && budget.Limit != ForkTurnBudget.Limits.Closed && _stepFeet + feet <= StepFeet + Slack)
        {
            _stepFeet += feet;
            _stood = c.Position;
            return;
        }
        if (budget.Move(FlagsOf(c), _stepFeet + feet, Rules.CreatureRules.LandSpeedFeet(_world, c)) == TurnRefusal.None)
        {
            _stepFeet = 0;
            _stood = c.Position;
            return;
        }
        Movement.Stop(c);
        c.Position = _stood;
        _world.MarkChanged(c);
    }

    // Of the turn under way: the attacks have become a full attack; no more attacks this turn.
    bool _full, _swingsDone;

    // Each attack of the round of the one acting (CombatSystem.SwingGate; n from 1): the first is the standard action
    // (SRD "Attack"), the second turns it into a full attack ("Full Attack": the move action too, and no movement but a
    // 5-foot step), the rest come with it. Refused, the attack order stays and the turn has no more attacks.
    bool Swing(Creature c, int n)
    {
        if (_order == null || _order.Current != c.Id || _swingsDone) return false;
        bool may;
        if (n == 1) may = Try(c, TurnActionKind.Attack) == TurnRefusal.None;
        else if (_full) may = true;
        else
        {
            may = n == 2 && Can(c, TurnActionKind.FullAttack) == TurnRefusal.None;
            if (may && _stepFeet > 0) _order.Find(c.Id)!.Budget.Step();
            _full = may = may && Try(c, TurnActionKind.FullAttack) == TurnRefusal.None;
        }
        if (!may) _swingsDone = true;
        return may;
    }

    // A swing of the one acting asks whether its attacks are a full attack (request 322): they are once the second swing
    // made them one; before that, the first swing declares it now when the move action is still there for it.
    bool FullAttackNow(Creature c)
    {
        if (_order == null || _order.Current != c.Id || _swingsDone) return false;
        if (_full) return true;
        if (Can(c, TurnActionKind.FullAttack) != TurnRefusal.None) return false;
        if (_stepFeet > 0) _order.Find(c.Id)!.Budget.Step();
        return _full = Try(c, TurnActionKind.FullAttack) == TurnRefusal.None;
    }

    // An action with a turn cost starts (World.ActionCostGate, request 761): casting, an item, a skill, a feat, a maneuver
    // comes off the turn's actions as an attack does (SRD "Action Types": a standard and a move action, or a full-round
    // action; one swift action). Refused, it goes as if never queued and its player is told why. Only the one whose turn
    // it is is asked about; the others are held anyway.
    string? CostGate(Creature c, GameAction action, int cost)
    {
        if (_order == null || _order.Current != c.Id || _order.Find(c.Id) is not { } e) return null;
        var why = e.Budget.Spend(FlagsOf(c), cost);
        if (why == TurnRefusal.None) { Poke(); return null; }
        return RefusalText(why, cost);
    }

    /// <summary>What a player is told when an action is refused (English keys, cn.tsv).</summary>
    public static string RefusalText(TurnRefusal why, int cost) => why switch
    {
        TurnRefusal.NotYourTurn => "It is not your turn.",
        TurnRefusal.NeedsWholeRound => "A full-round action needs both the standard and the move action of the round to be unused.",
        TurnRefusal.OneActionOnly => "In the surprise round you may take only one action, a standard or a move action.",
        TurnRefusal.AlreadyMoved => "You have already moved this turn.",
        TurnRefusal.AlreadyStepped => "You have already taken a 5-foot step this turn.",
        TurnRefusal.TooFar => "That is farther than you can still move this turn.",
        TurnRefusal.FlatFooted => "You are flat-footed until your first turn.",
        TurnRefusal.NotReadied => "Only a standard, move or free action can be readied.",
        _ => cost switch
        {
            TurnEconomy.Standard => "This round's standard action is already used.",
            TurnEconomy.Move => "This round's move action is already used.",
            TurnEconomy.Swift => "This round's swift action is already used.",
            TurnEconomy.Immediate => "This round's immediate action is already used.",
            TurnEconomy.FullRound => "The full-round action of this round is already used.",
            _ => "This round's action of this kind is already used.",
        },
    };

    // Two of them that are enemies and can still fight: otherwise there is nothing to take turns over.
    bool Opposed()
    {
        var alive = _order!.Entries.Select(e => _world.Get<Creature>(e.Id)).Where(c => c != null && Fights(c) && c.Area!.Id == _area).ToList();
        var factions = _world.Factions;
        for (int i = 0; i < alive.Count; i++)
            for (int j = i + 1; j < alive.Count; j++)
                if (factions.IsEnemy(alive[i]!, alive[j]!) || factions.IsEnemy(alive[j]!, alive[i]!)) return true;
        return false;
    }

    // The one acting is not held, so its eight seconds of hostility would run out while a player thinks: kept alive
    // against an enemy in the fight (the held ones' own timers are moved along by the gate).
    void KeepInCombat(CombatSystem combat, Creature c)
    {
        var factions = _world.Factions;
        foreach (var e in _order!.Entries)
            if (e.Id != c.Id && _world.Get<Creature>(e.Id) is { } foe && Fights(foe) && (factions.IsEnemy(c, foe) || factions.IsEnemy(foe, c)))
            {
                combat.RecordScriptHostility(c, foe, _world.Time, damage: true);
                return;
            }
    }
}
