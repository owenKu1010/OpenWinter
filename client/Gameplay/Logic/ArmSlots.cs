namespace OpenWinter.Client.Gameplay;

/// <summary>A Sudden feat the spellbook can arm: its metamagic bit, whether it waits on the next spell, uses left (-1 unlimited).</summary>
public readonly record struct ArmSudden(int Feat, int Bit, string Name, string Icon, bool On, int Left);
/// <summary>An Instant Metamagic feat and the metamagic it may take (sub, name).</summary>
public sealed record ArmInstant(int Feat, string Name, int Left, (int Sub, string Name)[] Choices);

/// <summary>
/// A spell slot on the action bar that arms metamagic first (Sudden feats, Instant Metamagic): its Arg is
/// "arm:" then tokens "s&lt;feat&gt;" (a Sudden feat) or "i&lt;feat&gt;/&lt;sub&gt;" (Instant Metamagic with that metamagic), comma-separated.
/// Using it sends the feats that aren't armed yet, then casts the spell.
/// </summary>
public static class ArmSlots
{
    public const string Prefix = "arm:";
    public static bool Is(string arg) => arg.StartsWith(Prefix, StringComparison.Ordinal);

    public static string Arg(IEnumerable<int> sudden, (int Feat, int Sub)? instant)
    {
        var tokens = sudden.Select(f => "s" + f).ToList();
        if (instant is { } i) tokens.Add($"i{i.Feat}/{i.Sub}");
        return tokens.Count == 0 ? "" : Prefix + string.Join(",", tokens);
    }

    public static (List<int> Sudden, (int Feat, int Sub)? Instant) Parse(string arg)
    {
        var sudden = new List<int>();
        (int, int)? instant = null;
        if (!Is(arg)) return (sudden, instant);
        foreach (var t in arg[Prefix.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (t[0] == 's' && int.TryParse(t.AsSpan(1), out int f)) sudden.Add(f);
            else if (t[0] == 'i' && t.IndexOf('/') is > 1 and var slash && int.TryParse(t.AsSpan(1, slash - 1), out int fi) && int.TryParse(t.AsSpan(slash + 1), out int sub)) instant = (fi, sub);
        return (sudden, instant);
    }

    /// <summary>
    /// The use-feat requests (feat, sub) to send before the cast, or an error naming what has no uses left: Sudden feats
    /// already armed and Instant Metamagic already holding that metamagic are skipped. A feat the character lacks is skipped.
    /// </summary>
    public static (List<(int Feat, int Sub)> Send, string? NoUses) Plan(string arg, IReadOnlyList<ArmSudden> sudden, IReadOnlyList<ArmInstant> instant, int instantSub)
    {
        var (s, i) = Parse(arg);
        var send = new List<(int, int)>();
        foreach (int f in s)
        {
            if (sudden.FirstOrDefault(x => x.Feat == f) is not { Feat: > 0 } x || x.On) continue;
            if (x.Left == 0) return (send, x.Name);
            send.Add((f, 0));
        }
        if (i is { } want && want.Sub != instantSub && instant.FirstOrDefault(x => x.Feat == want.Feat) is { } fi)
        {
            // Either Instant Metamagic feat will do: the one asked for, else another with uses left.
            var use = fi.Left != 0 ? fi : instant.FirstOrDefault(x => x.Left != 0 && x.Choices.Any(c => c.Sub == want.Sub));
            if (use == null) return (send, fi.Name);
            send.Add((use.Feat, want.Sub));
        }
        return (send, null);
    }

    /// <summary>The names of what the slot arms, for its label (a feat the character lacks shows nothing).</summary>
    public static List<string> Names(string arg, IReadOnlyList<ArmSudden> sudden, IReadOnlyList<ArmInstant> instant)
    {
        var (s, i) = Parse(arg);
        var names = s.Select(f => sudden.FirstOrDefault(x => x.Feat == f).Name).Where(n => !string.IsNullOrEmpty(n)).ToList();
        if (i is { } want && instant.SelectMany(x => x.Choices).FirstOrDefault(c => c.Sub == want.Sub) is { Name: { Length: > 0 } n }) names.Add(n);
        return names;
    }

    /// <summary>Reads the spellbook's "arm" (empty lists when it has none).</summary>
    public static (List<ArmSudden> Sudden, List<ArmInstant> Instant, int InstantSub, string InstantName) Read(System.Text.Json.JsonElement book)
    {
        var sudden = new List<ArmSudden>();
        var instant = new List<ArmInstant>();
        if (!book.TryGetProperty("arm", out var arm) || arm.ValueKind != System.Text.Json.JsonValueKind.Object) return (sudden, instant, 0, "");
        static string Str(System.Text.Json.JsonElement e, string k) => e.TryGetProperty(k, out var v) ? v.GetString() ?? "" : "";
        foreach (var x in arm.GetProperty("sudden").EnumerateArray())
            sudden.Add(new ArmSudden(x.GetProperty("feat").GetInt32(), x.GetProperty("bit").GetInt32(), Str(x, "name"), Str(x, "icon"),
                x.GetProperty("on").GetBoolean(), x.GetProperty("left").GetInt32()));
        foreach (var x in arm.GetProperty("instant").EnumerateArray())
            instant.Add(new ArmInstant(x.GetProperty("feat").GetInt32(), Str(x, "name"), x.GetProperty("left").GetInt32(),
                x.GetProperty("choices").EnumerateArray().Select(c => (c.GetProperty("sub").GetInt32(), Str(c, "name"))).ToArray()));
        return (sudden, instant, arm.GetProperty("instantSub").GetInt32(), Str(arm, "instantName"));
    }

    /// <summary>The arm Arg for what is armed now: the Sudden feats switched on, and Instant Metamagic's held metamagic.</summary>
    public static string Current(IReadOnlyList<ArmSudden> sudden, IReadOnlyList<ArmInstant> instant, int instantSub) =>
        Arg(sudden.Where(x => x.On).Select(x => x.Feat),
            instantSub != 0 && instant.FirstOrDefault(x => x.Choices.Any(c => c.Sub == instantSub)) is { } fi ? (fi.Feat, instantSub) : null);
}
