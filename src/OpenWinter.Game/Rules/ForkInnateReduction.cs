using OpenWinter.Game.Objects;
namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 440: a creature's own damage reduction by its string local OW_DR, "10/adamantine", "20/piercing|slashing", "10/adamantine+bludgeoning",
/// "10/evil", "10/-"; several with ";" (the best of those the blow does not overcome counts). What overcomes it is read like
/// <see cref="ReductionBypass.Parse"/> (magic, epic, good, evil, lawful, chaotic, silver, coldiron, adamantine, bludgeoning, piercing, slashing).
/// "magic" alone is "x/magic". Tabletop rules only.
/// </summary>
public static partial class ForkReduction
{
    public const string InnateLocal = "OW_DR";

    /// <summary>The soak of the creature's OW_DR against the blow; 0 when it has none or the rules are the classic game's.</summary>
    public static int Innate(World w, GameObject o, ReductionBlow blow)
    {
        if (!blow.Tabletop || !o.Locals.Strings.TryGetValue(InnateLocal, out var text) || text.Length == 0) return 0;
        int best = 0;
        foreach (var entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int slash = entry.IndexOf('/');
            if (slash <= 0 || !int.TryParse(entry[..slash].Trim(), out int amount) || amount <= 0) continue;
            if (ReductionBypass.Parse(entry[(slash + 1)..].Replace(" ", "")) is { } bypass && blow.StoppedBy(bypass)) best = Math.Max(best, amount);
        }
        return best;
    }
}
