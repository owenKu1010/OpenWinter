namespace OpenWinter.Client.Gameplay;

/// <summary>The identity box of the classic character sheet and of an associate's record: race and alignment, then the classes.</summary>
public static class IdentityText
{
    /// <summary>The server sends the alignment's English name: <paramref name="translate"/> gives the interface's.</summary>
    public static List<string> Lines(string race, string alignment, IReadOnlyList<string> classes, Func<string, string> translate) =>
        [$"{race}, {translate(alignment)}", .. ClassLines(classes)];

    /// <summary>One class a line up to two; more (MULTICLASS_LIMIT) share lines two by two: a third own line crowds the abilities.</summary>
    public static IEnumerable<string> ClassLines(IReadOnlyList<string> classes) =>
        classes.Count <= 2 ? classes : classes.Chunk(2).Select(pair => string.Join(" / ", pair));
}
