using System.Text.RegularExpressions;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Conversion;

/// <summary>One module of a pack edition: where it is read from and where the copy goes.</summary>
public sealed record EditionMember(string Source, string Target);

/// <summary>The modules that are copied to play something with the class and race expansion pack.</summary>
/// <param name="Folder">The folder of the copies, under modules/owpack.</param>
/// <param name="Entry">The member that stands for the module the player chose.</param>
public sealed record EditionPlan(string Folder, IReadOnlyList<EditionMember> Members, EditionMember Entry);

/// <summary>What making a pack edition came to.</summary>
/// <param name="Play">The module to start; null when <paramref name="Problem"/> says why there is none.</param>
/// <param name="Written">How many copies were made now (0: they were there already, or none are needed).</param>
/// <param name="Warnings">What the player should know about the copies made now.</param>
public sealed record EditionResult(string? Play, int Written, IReadOnlyList<string> Warnings, string? Problem);

/// <summary>
/// "Play with the class and race expansion pack": copies of a module, or of every chapter of its
/// campaign, converted and put in modules/owpack/&lt;name&gt;/ under their own file names, so that a
/// chapter's StartNewModule finds the next copy. The originals are only read. A module without PRC8
/// that came with the game is taken from its PRC8 edition (a "... PRC8 CN" module) when there is one.
/// </summary>
public static partial class PackEdition
{
    /// <summary>The folder under "modules" the copies go in; the game's GamePaths.PackEditionFolder is the same.</summary>
    public const string FolderName = "owpack";

    /// <param name="userModules">The player's modules folder.</param>
    /// <param name="gameRoot">The game's install folder.</param>
    public static EditionPlan Plan(string userModules, string gameRoot, string module, InstalledFiles files)
    {
        module = Path.GetFullPath(module);
        // A config may write its folders with either separator; folders are compared as text below.
        if (gameRoot.Length > 0) gameRoot = Path.GetFullPath(gameRoot);
        string root = Path.Combine(userModules, FolderName);
        if (Inside(module, root))
        {
            var itself = new EditionMember(module, module);
            return new EditionPlan(Path.GetDirectoryName(module)!, [itself], itself);
        }

        string directory = Path.GetDirectoryName(module)!, name = Path.GetFileNameWithoutExtension(module);
        string? set = null;
        List<string> sources = [];
        if (Same(directory, Path.Combine(gameRoot, "data", "nwm")) && CampaignOf(name) is { } campaign)
        {
            set = campaign;
            sources = Directory.EnumerateFiles(directory, "*.nwm")
                .Where(f => CampaignOf(Path.GetFileNameWithoutExtension(f)) == campaign)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }
        else
        {
            if (Inside(module, gameRoot) && KindOf(module, files) == ModuleKind.Plain && Prc8Edition(userModules, gameRoot, module) is { } edition)
            {
                module = edition;
                directory = Path.GetDirectoryName(module)!;
                name = Path.GetFileNameWithoutExtension(module);
            }
            if (Series(name) is { } series)
            {
                set = series.Name;
                sources = Directory.EnumerateFiles(directory, "*" + Path.GetExtension(module))
                    .Where(f => Series(Path.GetFileNameWithoutExtension(f)) is { } other && Same(other.Name, series.Name) && Same(other.Tags, series.Tags))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }
        if (!sources.Any(s => Same(s, module))) sources = [module];
        set ??= name;

        string folder = Path.Combine(root, set.TrimEnd(' ', '.'));
        // .mod, as the list of the player's modules shows them; a chapter is asked for by name alone.
        var members = sources.Select(s => new EditionMember(s, Path.Combine(folder, Path.GetFileNameWithoutExtension(s) + ".mod"))).ToList();
        return new EditionPlan(folder, members, members.First(m => Same(m.Source, module)));
    }

    /// <summary>
    /// Makes the copies that are missing or older than what they are made from. All or nothing: when
    /// one module cannot be converted no copy is changed.
    /// </summary>
    /// <param name="userFolder">The player's folder of that name ("tlk", "hak"), for the files a conversion makes.</param>
    public static EditionResult Build(Func<string, string> userFolder, EditionPlan plan, InstalledFiles files, Action<string>? progress = null)
    {
        // Already a copy, or every module has the pack as it is: nothing to make.
        if (plan.Members.All(m => Same(m.Source, m.Target)) || plan.Members.All(m => KindOf(m.Source, files) == ModuleKind.Pack))
            return new EditionResult(plan.Entry.Source, 0, [], null);

        var stale = plan.Members.Where(m => !UpToDate(m, files)).ToList();
        var warnings = new List<string>();
        var made = new List<(string Temp, string Target)>();
        try
        {
            foreach (var member in stale)
            {
                string name = Path.GetFileNameWithoutExtension(member.Source);
                progress?.Invoke($"（{made.Count + 1}/{stale.Count}）{name}");
                using var module = ModuleFile.Open(member.Source);
                var outcome = ModuleConversion.Run(module, prc8: true, pack: true, force: false, files);
                if (outcome.StoppedAt is { } at)
                {
                    var why = outcome.Notes.Where(n => n.Finding.Blocks).Select(ConversionText.Line).Distinct();
                    return new EditionResult(null, 0, [], $"{name}：不能{ConversionText.Step(at)}。\n" + string.Join("\n", why));
                }
                // What a table merge had to leave out shows in play, so the player is told.
                warnings.AddRange(outcome.Notes.Where(n => n.Finding.LostRows > 0).Select(n => $"{name}：{ConversionText.Line(n)}"));
                Directory.CreateDirectory(plan.Folder);
                ModuleConversion.WriteFiles(outcome, userFolder);
                string temp = member.Target + ".new";
                made.Add((temp, member.Target));
                module.SaveCopy(temp);
            }
            foreach (var (temp, target) in made) File.Move(temp, target, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
                                  or ErfFormatException or GffFormatException or SaveException or ArgumentException)
        {
            return new EditionResult(null, 0, [], "没有生成拓展包版：" + e.Message);
        }
        finally
        {
            foreach (var (temp, _) in made)
                if (File.Exists(temp)) File.Delete(temp);
        }
        return new EditionResult(plan.Entry.Target, made.Count, warnings, null);
    }

    static ModuleKind? KindOf(string path, InstalledFiles files)
    {
        try
        {
            using var module = ModuleFile.Open(path);
            return Prc8Install.Inspect(module, files.Hak, files.Tlk, files.Erf).Kind;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
                                  or ErfFormatException or GffFormatException or ArgumentException)
        {
            return null; // Build says what is wrong with it.
        }
    }

    /// <summary>The copy is newer than its source and the pack, and the files the converter made for it are there.</summary>
    static bool UpToDate(EditionMember member, InstalledFiles files)
    {
        if (!File.Exists(member.Target)) return false;
        var made = File.GetLastWriteTimeUtc(member.Target);
        var from = new[] { member.Source, files.Hak(PackSwap.PackHak), files.Tlk(PackSwap.PackTlk) };
        if (from.OfType<string>().Any(f => File.GetLastWriteTimeUtc(f) > made)) return false;
        try
        {
            using var module = ModuleFile.Open(member.Target);
            var check = Prc8Install.Inspect(module, files.Hak, files.Tlk, files.Erf);
            return check.Kind == ModuleKind.Pack
                && check.Haks.Where(CepMerge.IsMergedHak).All(h => files.Hak(h) != null)
                && (check.Tlk.Length == 0 || files.Tlk(check.Tlk) != null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
                                  or ErfFormatException or GffFormatException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>The original campaign and the two expansions, whose chapters lead into each other.</summary>
    static string? CampaignOf(string name) =>
        OriginalChapter().IsMatch(name) ? "oc"
        : name.StartsWith("XP1-", StringComparison.OrdinalIgnoreCase) ? "xp1"
        : name.StartsWith("XP2_", StringComparison.OrdinalIgnoreCase) ? "xp2"
        : null;

    /// <summary>
    /// "Name 2 - Title", "Name - CH2 - Title" and "Name Act II - Title" are chapters of the series
    /// "Name"; the bracketed tags tell one edition of a series from another.
    /// </summary>
    static (string Name, string Tags)? Series(string file) =>
        Chapter().Match(file) is { Success: true } m
            ? (m.Groups["name"].Value, string.Concat(Tag().Matches(file).Select(t => t.Value)))
            : null;

    /// <summary>The PRC8 edition of a module that came with the game, a Chinese one first.</summary>
    static string? Prc8Edition(string userModules, string gameRoot, string module)
    {
        string key = Key(Path.GetFileNameWithoutExtension(module));
        return new[] { Path.Combine(gameRoot, "data", "mod"), userModules }
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.mod"))
            .Where(f => Path.GetFileName(f).Contains("PRC8", StringComparison.OrdinalIgnoreCase) && Key(Path.GetFileNameWithoutExtension(f)) == key)
            .OrderByDescending(f => Chinese().IsMatch(Path.GetFileNameWithoutExtension(f)))
            .ThenByDescending(f => Inside(f, gameRoot))
            .ThenBy(f => Path.GetFileName(f).Length)
            .FirstOrDefault();
    }

    /// <summary>A module's name without what tells its editions apart.</summary>
    static string Key(string name)
    {
        name = Tag().Replace(name, "");
        name = EditionWord().Replace(name, "");
        if (name.StartsWith("Neverwinter Nights - ", StringComparison.OrdinalIgnoreCase)) name = name["Neverwinter Nights - ".Length..];
        return new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    }

    static bool Inside(string path, string folder) =>
        folder.Length > 0 && Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^(Prelude|Chapter\d+E?)$", RegexOptions.IgnoreCase)]
    private static partial Regex OriginalChapter();

    [GeneratedRegex(@"^(?<name>.+?)(?: - CH ?\d+ - | Act [IVX]+ - | \d+ - )", RegexOptions.IgnoreCase)]
    private static partial Regex Chapter();

    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\b(PRC8|CN)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EditionWord();

    [GeneratedRegex(@"\bCN\b|\[CN\]", RegexOptions.IgnoreCase)]
    private static partial Regex Chinese();
}
