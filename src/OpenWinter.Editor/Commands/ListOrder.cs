using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>A list's entries put in another order, as one change; Undo puts back the order there was.</summary>
public sealed class ReorderCommand(List<GffStruct> list, IReadOnlyList<GffStruct> order, string label) : IEditCommand
{
    List<GffStruct>? _was;
    public string Label => label;
    public void Do()
    {
        _was = [.. list];
        list.Clear();
        list.AddRange(order);
    }
    public void Undo()
    {
        if (_was == null) return;
        list.Clear();
        list.AddRange(_was);
        _was = null;
    }
}

/// <summary>Several entries of a list moved at once: a step up or down, or dragged onto another entry.</summary>
public static class ListOrder
{
    /// <summary>
    /// The chosen entries each a step up (by −1) or down (by 1), keeping their order; null when
    /// one of them is at the end it would go past, none is chosen, or an index is not in the list.
    /// </summary>
    public static IEditCommand? Step(List<GffStruct> list, IReadOnlyCollection<int> chosen, int by, string label)
    {
        if (by is not (1 or -1) || chosen.Count == 0 || chosen.Any(i => i < 0 || i >= list.Count)) return null;
        if (chosen.Min() + by < 0 || chosen.Max() + by >= list.Count) return null;
        var order = list.ToList();
        foreach (int i in by < 0 ? chosen.Order() : chosen.OrderDescending())
            (order[i], order[i + by]) = (order[i + by], order[i]);
        return new ReorderCommand(list, order, label);
    }

    /// <summary>
    /// The chosen entries taken out and put together where <paramref name="onto"/> is: before
    /// it when they came from below it, after it when from above. Null when nothing moves.
    /// </summary>
    public static IEditCommand? Drop(List<GffStruct> list, IReadOnlyCollection<int> chosen, int onto, string label)
    {
        if (chosen.Count == 0 || onto < 0 || onto >= list.Count || chosen.Contains(onto) || chosen.Any(i => i < 0 || i >= list.Count)) return null;
        var moving = chosen.Order().Select(i => list[i]).ToList();
        var target = list[onto];
        bool down = chosen.Min() < onto;
        var order = list.Where(e => !moving.Any(m => ReferenceEquals(m, e))).ToList();
        int at = order.FindIndex(e => ReferenceEquals(e, target)) + (down ? 1 : 0);
        order.InsertRange(at, moving);
        return order.Select((e, i) => ReferenceEquals(e, list[i])).All(x => x) ? null : new ReorderCommand(list, order, label);
    }

    /// <summary>The indexes after the change of the entries that were chosen, to choose them again.</summary>
    public static List<int> Where(List<GffStruct> list, IEnumerable<GffStruct> entries) =>
        entries.Select(e => list.FindIndex(x => ReferenceEquals(x, e))).Where(i => i >= 0).ToList();
}
