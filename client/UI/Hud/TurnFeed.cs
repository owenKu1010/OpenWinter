namespace OpenWinter.Client.UI;

/// <summary>
/// What the server's turn-based combat says through the status channel (the rows of the group "turn": the initiative order
/// and the move budget, ForkTurnBased.Status.cs). The status strip hands them on; the order bar, the ring under the feet and
/// the action pips read them. Empty outside an encounter.
/// </summary>
public static class TurnFeed
{
    public const string Group = "turn";
    /// <summary>Flags of the move row's Arg (the server's ForkTurnBased.MyTurn…).</summary>
    public const int MyTurn = 1, StandardFree = 2, MoveUsed = 4, SurpriseRound = 8;
    /// <summary>Flags of an order row's Arg.</summary>
    public const int RowCurrent = 1, RowActed = 2, RowDown = 4, RowMine = 8;

    static IReadOnlyList<StatusEntry> _rows = [];
    public static event Action? Changed;

    public static IReadOnlyList<StatusEntry> Rows => _rows;
    public static bool Active => _rows.Any(r => r.Id.StartsWith("turn:order:", StringComparison.Ordinal));

    /// <summary>The order rows, first to act first.</summary>
    public static IEnumerable<StatusEntry> Order => _rows.Where(r => r.Id.StartsWith("turn:order:", StringComparison.Ordinal)).OrderBy(r => r.Id, StringComparer.Ordinal);

    /// <summary>The move row of the player's own creature, or null.</summary>
    public static StatusEntry? Move => _rows.FirstOrDefault(r => r.Id == "turn:move");

    /// <summary>The row that ends the turn under way, while this player may (the server's ForkTurnBased.TurnRow), or null.</summary>
    public static StatusEntry? EndTurn => _rows.FirstOrDefault(r => r.Id == "ow_turn");

    public static void Set(IReadOnlyList<StatusEntry> rows)
    {
        // The same rows again (the time of the message moves on every send): nothing to tell.
        if (rows.Count == _rows.Count && rows.Zip(_rows).All(p => Same(p.First, p.Second))) return;
        _rows = rows;
        Changed?.Invoke();
    }

    static bool Same(StatusEntry a, StatusEntry b) => a.Id == b.Id && a.Arg == b.Arg && a.Sub == b.Sub && a.Max == b.Max && a.Current == b.Current
        && a.Value == b.Value && a.Title == b.Title && a.Icon == b.Icon && a.Objects.SequenceEqual(b.Objects);
}
