using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// One reversible change to a module. Every edit the screen makes is one of these; nothing on
/// screen writes to the data directly.
/// </summary>
public interface IEditCommand
{
    /// <summary>What the change is, in English; the client translates it for the undo menu.</summary>
    string Label { get; }
    void Do();
    void Undo();
}

/// <summary>The history of changes to one module, with undo and redo.</summary>
public sealed class CommandStack
{
    readonly List<IEditCommand> _done = new();
    readonly List<IEditCommand> _undone = new();

    /// <summary>Raised after every change to the history.</summary>
    public event Action? Changed;

    public bool CanUndo => _done.Count > 0;
    public bool CanRedo => _undone.Count > 0;
    public string? UndoLabel => CanUndo ? _done[^1].Label : null;
    public string? RedoLabel => CanRedo ? _undone[^1].Label : null;

    /// <summary>Applies a change and records it. Anything undone before it can no longer be redone.</summary>
    public void Do(IEditCommand command)
    {
        command.Do();
        _done.Add(command);
        _undone.Clear();
        Changed?.Invoke();
    }

    public bool Undo()
    {
        if (!CanUndo) return false;
        var command = _done[^1];
        command.Undo();
        _done.RemoveAt(_done.Count - 1);
        _undone.Add(command);
        Changed?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (!CanRedo) return false;
        var command = _undone[^1];
        command.Do();
        _undone.RemoveAt(_undone.Count - 1);
        _done.Add(command);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Forgets the history, as when a module is closed.</summary>
    public void Clear()
    {
        _done.Clear();
        _undone.Clear();
        Changed?.Invoke();
    }
}

/// <summary>Sets one field of a struct, adding it when absent. Undo restores the old value or removes the field.</summary>
public sealed class SetFieldCommand(GffStruct node, string field, uint type, object value, string label) : IEditCommand
{
    bool _existed;
    uint _oldType;
    object _oldValue = 0u;

    public string Label => label;

    public void Do()
    {
        var f = node.Find(field);
        _existed = f != null;
        if (f != null) { _oldType = f.Type; _oldValue = f.Value; }
        node.Set(field, type, value);
    }

    public void Undo()
    {
        if (_existed) node.Set(field, _oldType, _oldValue);
        else node.Fields.RemoveAll(f => f.Label == field);
    }
}

/// <summary>Several changes that undo and redo as one.</summary>
public sealed class CompositeCommand(string label, IReadOnlyList<IEditCommand> parts) : IEditCommand
{
    public string Label => label;

    public void Do()
    {
        foreach (var p in parts) p.Do();
    }

    public void Undo()
    {
        for (int i = parts.Count - 1; i >= 0; i--) parts[i].Undo();
    }
}
