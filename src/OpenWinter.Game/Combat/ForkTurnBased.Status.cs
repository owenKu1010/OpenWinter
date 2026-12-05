using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;

namespace OpenWinter.Game.Combat;

/// <summary>
/// What an encounter tells its players (ForkStatus, requests 38 and 55): the initiative order (shared rows of the group
/// <see cref="Group"/>), how far the one acting may still walk and which actions it has used (an own row), and the "End turn" chip of the one
/// acting (a row of the status strip; answered by <see cref="EndAct"/>). The client draws the order bar, the ring under the feet and the move pip from them;
/// the rows hold nothing but what the game already shows. Nothing is saved; a loaded encounter says it again.
/// </summary>
public sealed partial class ForkTurnBased
{
    /// <summary>The group of the rows below; the client keeps them out of the status strip and the class panel.</summary>
    public const string Group = "turn";

    /// <summary>The act of the end-turn chip (ForkStatus.OnAction). G6's party-control branch (bc191822) has the same chip, under
    /// the party-control rules, in ForkTurnBased.Players.cs: when that comes in, this chip and its act go.</summary>
    public const string EndAct = "ow_turn_end";

    /// <summary>Flags of the "turn:move" row's Arg.</summary>
    public const int MyTurn = 1, StandardFree = 2, MoveUsed = 4, SurpriseRound = 8;
    /// <summary>Flags of an order row's Arg.</summary>
    public const int RowCurrent = 1, RowActed = 2, RowDown = 4, RowMine = 8;

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ForkStatus, ForkTurnBased> Telling = new();

    // Tells ForkStatus where to ask, once for each status system (the source answers nothing outside an encounter).
    void TellStatus()
    {
        var status = _world.System<ForkStatus>();
        if (Telling.TryGetValue(status, out var who) && ReferenceEquals(who, this)) return;
        Telling.AddOrUpdate(status, this);
        status.Add(OwnRows);
        status.AddShared(OrderRows);
        status.OnAction(EndAct, (pc, _, _) => { if (_order?.Current == pc.Id) EndTurn(pc); });
    }

    // The players' status is worked out again soon: a turn began, ended or changed hands.
    void Poke()
    {
        if (_order == null) return;
        var status = _world.System<ForkStatus>();
        foreach (var e in _order.Entries)
            if (_world.Get<Creature>(e.Id) is { HasPlayer: true } pc) status.Soon(pc);
    }

    IEnumerable<StatusRow> OrderRows(World w, Creature pc)
    {
        if (_order == null || !InEncounter(pc)) yield break;
        int rounds = Math.Max(1, _order.Round - _order.FirstRound + 1);
        int n = 0;
        foreach (var e in _order.Entries)
        {
            var c = w.Get<Creature>(e.Id);
            int flags = (e.Id == _order.Current ? RowCurrent : 0) | (e.TurnRound == _order.Round && e.Id != _order.Current ? RowActed : 0)
                | (c == null || c.IsDead ? RowDown : 0) | (e.Id == pc.Id ? RowMine : 0);
            yield return new StatusRow
            {
                Id = $"turn:order:{n++:D2}", Group = Group, Kind = StatusKind.Text,
                Title = c?.DisplayName(w.Resources.Talk) ?? "", Value = e.Total.ToString(),
                Icon = c != null ? Portraits.Display(w, c) : "",
                Arg = flags, Sub = rounds, Max = _order.SurpriseRound ? 1 : 0, Objects = [e.Id],
            };
        }
    }

    IEnumerable<StatusRow> OwnRows(World w, Creature pc)
    {
        if (_order == null || _order.Find(pc.Id) is not { } e) yield break;
        bool mine = _order.Current == pc.Id && e.Budget.Limit != ForkTurnBudget.Limits.Closed;
        var flags = FlagsOf(pc);
        float speed = Rules.CreatureRules.LandSpeedFeet(w, pc);
        float total = mine ? e.Budget.Reach(flags, speed) : 0;
        // The move action alone: what is left of the one under way and the one still unused (the outer ring adds the standard).
        float inner = mine && e.Budget.Steps == 0 ? Math.Min(total, e.Budget.MoveLeft + (flags.Used(TurnEconomy.Move) ? 0 : speed)) : 0;
        yield return new StatusRow
        {
            Id = "turn:move", Group = Group, Kind = StatusKind.Text, Current = inner, Max = total, Sub = (int)speed,
            Arg = (mine ? MyTurn : 0) | (flags.Used(TurnEconomy.Standard) ? 0 : StandardFree) | (flags.Used(TurnEconomy.Move) ? MoveUsed : 0)
                | (_order.SurpriseRound ? SurpriseRound : 0),
        };
        if (mine && pc.IsPC)
            yield return new StatusRow { Id = "ow_turn", Kind = StatusKind.Action, Title = "End turn", Act = EndAct, Detail = ["End your turn now: the next one in the initiative order acts."] };
    }
}
