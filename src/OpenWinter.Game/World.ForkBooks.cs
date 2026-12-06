using OpenWinter.Game.Rules;

namespace OpenWinter.Game;

/// <summary>The host's book switches (request 547; <see cref="ForkBooks"/>): written to the module string each time a module loads.</summary>
public sealed partial class World
{
    /// <summary>The host's choices (book code → on); a book not named follows its default or the module. Set before <see cref="LoadModule"/>, or at any time after.</summary>
    public readonly Dictionary<string, bool> BookChoices = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Turns one book on or off at once.</summary>
    public void ChooseBook(string code, bool on)
    {
        BookChoices[code.Trim().ToUpperInvariant()] = on;
        ApplyBookChoices();
    }

    /// <summary>Replaces all the host's book choices.</summary>
    public void ChooseBooks(IReadOnlyDictionary<string, bool> values)
    {
        BookChoices.Clear();
        foreach (var (k, v) in values) BookChoices[k.Trim().ToUpperInvariant()] = v;
        ApplyBookChoices();
    }

    internal void CarryBooks(World next)
    {
        foreach (var (k, v) in BookChoices) next.BookChoices[k] = v;
    }

    void ApplyBookChoices()
    {
        if (BookChoices.Count == 0) return;   // a saved game keeps what it had
        var locals = Module.Locals;
        string value = string.Join(";", BookChoices.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => (x.Value ? "+" : "-") + x.Key));
        locals.Strings[ForkBooks.Variable] = value;
        locals.Touch(ForkBooks.Variable);
    }
}
