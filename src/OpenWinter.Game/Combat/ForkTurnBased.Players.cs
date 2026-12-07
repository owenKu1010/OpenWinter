using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Turn-based combat and the players (a fork addition): whose turn waits for one, and the button that ends it, a row of
/// the group "turn" of the status channel (<see cref="ForkStatus"/>), which the initiative bar shows as a button. Under party control the turns of a player's companions are hers too
/// (<see cref="ForkPartyControl.Commander"/>).
/// </summary>
public sealed partial class ForkTurnBased
{
    /// <summary>The status row and its act.</summary>
    public const string TurnRow = "ow_turn", EndTurnAct = "ow_turn_end";

    // Which status channel this one told: kept outside the instance, so that a saved game does not bring it along.
    static readonly ConditionalWeakTable<ForkTurnBased, ForkStatus> Offered = new();

    /// <summary>Whether the turn of a creature waits for a player's orders.</summary>
    public bool Awaited(Creature c) => c.HasPlayer
        || c.IsPC && c.FamiliarController is not { PartyControl: true }
        || ForkPartyControl.Enabled(_world, c.Area) && ForkPartyControl.Commander(_world, c) != null;

    // The one whose turn it is, when this player creature may end that turn.
    Creature? Mine(Creature pc)
    {
        if (_order == null || _world.Get<Creature>(_order.Current) is not { } c) return null;
        var own = pc.Player?.PlayerCreature ?? pc;
        return c == pc || c == own || Awaited(c) && ForkPartyControl.Commander(_world, c) == own ? c : null;
    }

    IEnumerable<StatusRow> TurnRows(World w, Creature pc)
    {
        if (Mine(pc) is not { } c) yield break;
        yield return new StatusRow { Id = TurnRow, Group = Group, Title = "End turn", Value = c.DisplayName(w.Resources.Talk), Kind = StatusKind.Action, Act = EndTurnAct };
    }

    void OfferEndTurn()
    {
        var status = _world.System<ForkStatus>();
        if (Offered.TryGetValue(this, out var told) && ReferenceEquals(told, status)) return;
        Offered.AddOrUpdate(this, status);
        status.Add(TurnRows);
        status.OnAction(EndTurnAct, (pc, _, _) => { if (Mine(pc) is { } c) EndTurn(c); });
    }

    // Another turn: the players' rows are worked out again shortly.
    void TellTurn()
    {
        var status = _world.System<ForkStatus>();
        foreach (var pc in _world.ConnectedPCs.ToList())
            status.Soon(pc.FamiliarController?.Creature ?? pc);
    }
}
