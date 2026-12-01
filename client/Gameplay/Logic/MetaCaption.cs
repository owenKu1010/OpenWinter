namespace OpenWinter.Client.Gameplay;

public static class MetaCaption
{
    /// <summary>
    /// The names of the metamagic ticked for preparing, for the line above the spells. It used to look the chosen value up among
    /// the six original metamagic and threw for any other (chain, twin, persistent...) or for two together, which stopped the
    /// list there: no spells, and no slots of the levels after it.
    /// </summary>
    public static string Of(IEnumerable<int> picks, Func<int, string?> nameOf)
        => string.Join(", ", picks.Select(nameOf).Where(n => !string.IsNullOrEmpty(n))!);
}
