using OpenWinter.Client.Gameplay;

namespace OpenWinter.Tests;

/// <summary>
/// The shipped table (localization/cn.tsv) as the class reasons' wording, as the client sets it when it loads the table.
/// Every test class that reads the reasons in Chinese installs it, so none depends on another having run first.
/// </summary>
static class ClassReasonTable
{
    static readonly Lazy<Func<string, string>> Table = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "localization", "cn.tsv"))) dir = dir.Parent;
        var table = OpenWinter.Content.UiStrings.Parse(File.ReadLines(Path.Combine(dir!.FullName, "localization", "cn.tsv")));
        return key => table.TryGetValue(key, out var t) ? t : key;
    });

    public static void Install() => ClassReasonText.Lookup = Table.Value;
}
