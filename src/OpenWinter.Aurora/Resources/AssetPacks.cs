namespace OpenWinter.Aurora.Resources;

/// <summary>
/// The big community content packs many modules are built on (CEP 1, 2 and 3, Project Q), and whether the game
/// would find them: a pack counts as there when one of its core haks resolves the way a module's hak does
/// (the user's hak folder or its nwn.ini alias, the game's data folders, then the Steam Workshop subscriptions).
/// A fork addition for the start-up suggestion on the main menu.
/// </summary>
public static class AssetPacks
{
    /// <summary>A pack: its id, the haks any one of which shows it is installed, and its Steam Workshop item.</summary>
    public sealed record Pack(string Id, string Name, string[] CoreHaks, string WorkshopId);

    /// <summary>
    /// Where a pack was found. <see cref="Missing"/> when none of its core haks resolves.
    /// </summary>
    public enum Where { Missing, Folder, Workshop }

    /// <summary>
    /// The packs, oldest first. CEP 1's haks come with CEP 2.71's download (the same Workshop item); the core haks
    /// are the ones every release of the pack has.
    /// </summary>
    public static readonly Pack[] All =
    {
        new("cep1", "CEP 1", ["cep2da", "cepcreature", "cepplace"], "2670483287"),
        new("cep2", "CEP 2", ["cep2_core0", "cep2_top_2_71", "cep2_core1"], "2670483287"),
        new("cep3", "CEP 3", ["cep3_core0", "cep3_2das"], "3443837707"),
        new("projectq", "Project Q", ["q_2da", "projectq_lite", "q_creatures"], "2537022106"),
    };

    /// <summary>Where the game would load <paramref name="pack"/> from, or <see cref="Where.Missing"/>.</summary>
    public static Where Find(GamePaths paths, Pack pack)
    {
        foreach (var hak in pack.CoreHaks)
        {
            var file = paths.Hak(hak);
            if (file.Length == 0 || !File.Exists(file)) continue;
            return InWorkshop(paths, file) ? Where.Workshop : Where.Folder;
        }
        return Where.Missing;
    }

    /// <summary>Every pack with where it was found, in <see cref="All"/>'s order.</summary>
    public static IReadOnlyList<(Pack Pack, Where Where)> Check(GamePaths paths) => All.Select(p => (p, Find(paths, p))).ToList();

    /// <summary>The page of a pack's Workshop item (fixed addresses, never built from data).</summary>
    public static string WorkshopPage(Pack pack) => "https://steamcommunity.com/sharedfiles/filedetails/?id=" + pack.WorkshopId;

    static bool InWorkshop(GamePaths paths, string file)
    {
        foreach (var item in paths.WorkshopItems())
            if (file.StartsWith(item + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
