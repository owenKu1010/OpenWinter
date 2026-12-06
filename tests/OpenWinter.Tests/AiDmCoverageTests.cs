using OpenWinter.Game;
using OpenWinter.Game.Capabilities;
using Xunit;
using Xunit.Abstractions;

namespace OpenWinter.Tests;

/// <summary>
/// Request 495: every world system and every <c>Rules/Fork*</c> class is either covered by a capability card (<see cref="IAiDmCapability.Covers"/>)
/// or listed with a reason in <c>AiDmExempt.tsv</c> (Type, Reason; a Type ending in * is a prefix). For now this only reports who is missing;
/// set <see cref="Strict"/> to make it fail. Mistakes in the exemption file and in the cards fail at once.
/// </summary>
public sealed class AiDmCoverageTests(ITestOutputHelper output)
{
    /// <summary>Report only until the AI dungeon master's cards are written (request 495: "first only warn"); the AI line says when to turn it on.</summary>
    public const bool Strict = false;

    static string ExemptPath => Path.Combine(ForkApiTests.RootPath, "tests", "OpenWinter.Tests", "AiDmExempt.tsv");

    static IReadOnlyList<(string Type, string Reason)> Exempt()
    {
        var rows = new List<(string, string)>();
        foreach (var raw in File.ReadAllLines(ExemptPath))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var cells = line.Split('\t');
            rows.Add((cells[0].Trim(), cells.Length > 1 ? cells[1].Trim() : ""));
        }
        return rows;
    }

    /// <summary>The classes that need a card: the world systems, and the public <c>Fork*</c> classes of the rules namespace.</summary>
    static IReadOnlyList<Type> Subjects() => typeof(World).Assembly.GetTypes()
        .Where(t => !t.IsAbstract || t.IsSealed)   // static classes are abstract and sealed
        .Where(t => !t.IsNested && !t.IsGenericTypeDefinition && t.GetCustomAttributes(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false).Length == 0)
        .Where(t => typeof(IWorldSystem).IsAssignableFrom(t) && !t.IsInterface
            || t.IsPublic && t.Namespace == "OpenWinter.Game.Rules" && t.Name.StartsWith("Fork", StringComparison.Ordinal))
        .OrderBy(t => t.FullName, StringComparer.Ordinal).ToList();

    static bool Matches(string pattern, Type t) =>
        pattern.EndsWith('*') ? t.Name.StartsWith(pattern[..^1], StringComparison.Ordinal) : t.Name == pattern || t.FullName == pattern;

    [Fact]
    public void TheExemptionFileIsWellFormed()
    {
        var all = typeof(World).Assembly.GetTypes();
        foreach (var (type, reason) in Exempt())
        {
            Assert.False(reason.Length == 0, $"AiDmExempt.tsv: '{type}' has no reason");
            Assert.True(all.Any(t => Matches(type, t)), $"AiDmExempt.tsv: '{type}' matches no class (renamed or removed?)");
        }
        var names = Exempt().Select(e => e.Type).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public void EveryCardInTheGameIsWellFormedAndCoversClassesThatExist()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(new OpenWinter.Aurora.Resources.GamePaths("", "")));
        Assert.Empty(AiDmCapabilities.Problems(w.AiCapabilities.Cards));
    }

    [Fact]
    public void SystemsWithoutACardOrAnExemptionAreReported()
    {
        var w = new World(new OpenWinter.Aurora.Resources.ResMan(new OpenWinter.Aurora.Resources.GamePaths("", "")));
        var covered = w.AiCapabilities.Cards.SelectMany(c => c.Covers).ToHashSet();
        var exempt = Exempt();
        var subjects = Subjects();
        var missing = subjects.Where(t => !covered.Contains(t) && !exempt.Any(e => Matches(e.Type, t))).ToList();
        int byCard = subjects.Count(covered.Contains);
        int byExemption = subjects.Count(t => !covered.Contains(t) && exempt.Any(e => Matches(e.Type, t)));
        output.WriteLine($"AI dungeon master coverage: {subjects.Count} classes need a card or a reason; {byCard} have a card, {byExemption} are exempt, {missing.Count} are missing.");
        foreach (var t in missing) output.WriteLine("  missing: " + t.FullName);
        if (Strict) Assert.True(missing.Count == 0, $"{missing.Count} classes have neither a capability card nor an exemption (see the test output).");
    }
}
