namespace OpenWinter.Client.Gameplay;

/// <summary>
/// 接口 336: the names of the small icons the client ships itself (see UI.Kit.PackIcons, which loads them). A set is a
/// pair of name prefixes and a folder: the template icons (W007) are <c>tm_</c> (silhouette) and <c>tmc_</c> (colour) in
/// <c>Assets/ui/template/</c>. Sizes: <c>name</c> 32x32, <c>name_s</c> 16x16 (the simpler shape drawn at 20 px or less),
/// <c>name_l</c> 64x64 (drawn at 48 px or more), <c>name_xl</c> 128x128 (96 px or more, the moon's). The moon phases (HUD, G12/J4 request 475) are
/// <c>moon_0</c>..<c>moon_7</c> (silhouette) and <c>moonc_0</c>..<c>moonc_7</c> (colour) in <c>Assets/ui/moon/</c>, and <c>moon_full_ring</c> (a full-moon day's ring).
/// </summary>
public static class PackIconNames
{
    public readonly record struct Set(string Silhouette, string Colour, string Folder);

    public static readonly Set[] Sets = [new("tm_", "tmc_", "template"), new("moon_", "moonc_", "moon")];

    /// <summary>The variant suffix by drawn size: 20 px or less the small shape, 48 px or more the large one, 96 px or more the extra large, else none (also for 0).</summary>
    public static string SizeSuffix(int pixels) => pixels <= 0 ? "" : pixels <= 20 ? "_s" : pixels >= 96 ? "_xl" : pixels >= 48 ? "_l" : "";

    /// <summary>The set a name belongs to and its code (the name without prefix, size suffix or extension); false for other names.</summary>
    public static bool Parse(string? name, out Set set, out string code)
    {
        name = (name ?? "").Trim().ToLowerInvariant();
        if (name.EndsWith(".png", StringComparison.Ordinal)) name = name[..^4];
        foreach (var s in Sets)
            // The longer prefix first: tmc_ also starts with tm.
            foreach (var prefix in new[] { s.Colour, s.Silhouette })
            {
                if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                code = name[prefix.Length..];
                if (code.EndsWith("_xl", StringComparison.Ordinal)) code = code[..^3];
                else if (code.EndsWith("_s", StringComparison.Ordinal) || code.EndsWith("_l", StringComparison.Ordinal)) code = code[..^2];
                set = s;
                return code.Length > 0;
            }
        set = default;
        code = "";
        return false;
    }

    /// <summary>Whether the name is one of these sets' names.</summary>
    public static bool Handles(string? name) => Parse(name, out _, out _);

    /// <summary>
    /// The file names (without .png) to try for a code, best first: the chosen set at the drawn size, then its 32x32, then
    /// the other set the same way (a missing colour icon shows the silhouette, and the other way round).
    /// </summary>
    public static IEnumerable<string> Candidates(Set set, string code, bool colour, int pixels)
    {
        string size = SizeSuffix(pixels);
        foreach (var prefix in colour ? new[] { set.Colour, set.Silhouette } : new[] { set.Silhouette, set.Colour })
        {
            if (size.Length > 0) yield return prefix + code + size;
            yield return prefix + code;
        }
    }

    public static readonly Set MoonSet = Sets[1];
    public const string MoonRing = "moon_full_ring";

    /// <summary>
    /// The files (without .png, in the moon folder) the HUD's moon tries: the phase's (0-7, wrapping) in the chosen set at the drawn
    /// size first, then the other set, and on a full-moon day the ring (a single set: its size, then the 32x32), else none.
    /// </summary>
    public static (IReadOnlyList<string> Phase, IReadOnlyList<string> Ring) MoonFiles(int phase, bool colour, bool full, int pixels)
    {
        string code = (((phase % 8) + 8) % 8).ToString();
        string size = SizeSuffix(pixels);
        var ring = !full ? new List<string>() : size.Length > 0 ? new List<string> { MoonRing + size, MoonRing } : new List<string> { MoonRing };
        return (Candidates(MoonSet, code, colour, pixels).ToList(), ring);
    }
}
