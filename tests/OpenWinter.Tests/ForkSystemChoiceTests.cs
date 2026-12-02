using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Request 285: PRC8's or the new version of each replaced system, chosen by itself under the tabletop rules. The tables
/// here are made up: a system of their own on the stock fighter.
/// </summary>
public class ForkSystemChoiceTests
{
    const int Fighter = 4, Cleric = 2, Human = 6, Toughness = 40, Dodge = 10;
    const string Sys = "TESTSYS", Var = "OW_SYS_TESTSYS", Record = "OW_SYSVER_TESTSYS", Hidden = "Not in the version of its system this game plays.";

    /// <summary>The stock table with more columns, filled in the rows named.</summary>
    static byte[] Widened(World w, string table, string[] columns, Func<int, string[]?> cells)
    {
        var lines = Encoding.Latin1.GetString(w.Resources.Read(table, ResType.TwoDA)!).Replace("\r", "").Split('\n').ToList();
        int header = -1;
        for (int i = 1; i < lines.Count; i++)
        {
            if (lines[i].Trim().Length == 0 || lines[i].StartsWith("DEFAULT", StringComparison.OrdinalIgnoreCase)) continue;
            if (header < 0) { header = i; lines[i] = lines[i].TrimEnd() + " " + string.Join(" ", columns); continue; }
            int row = int.Parse(lines[i].TrimStart().Split([' ', '\t'], 2)[0]);
            lines[i] = lines[i].TrimEnd() + " " + string.Join(" ", cells(row) ?? columns.Select(_ => "****").ToArray());
        }
        return Encoding.Latin1.GetBytes(string.Join("\r\n", lines));
    }

    static void Tables(World w, int fallback = 1)
    {
        var s = new MemorySource("fork systems");
        s.Set(ResKey.Of(ForkSystems.Table, ResType.TwoDA), Encoding.UTF8.GetBytes($"2DA V2.0\n\n   Code    Name        Desc Default\n0  {Sys} Test_system **** {fallback}\n"));
        // the fighter belongs to the system and is offered by its new version only
        s.Set(ResKey.Of("classes", ResType.TwoDA), Widened(w, "classes", [ForkSystems.ClassColumn, ForkSystems.OnlyColumn],
            row => row == Fighter ? [Sys, Sys] : null));
        s.Set(ResKey.Of("feat", ResType.TwoDA), Widened(w, "feat", [ForkSystems.OnlyColumn],
            row => row == Toughness ? ["!" + Sys] : null));
        w.Resources.AddFirst(s);
        w.Resources.ClearCaches();
    }

    static ModuleTransitionTests.Fixture Joined(out World w, out Creature pc)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Host");
        w = f.Server.World;
        pc = session.Creature!;
        return f;
    }

    [DataFact]
    public void PsionicsAndIncarnumAreSeparateChoicesAndTheClassicRulesPlayPrc8s()
    {
        using var f = Joined(out var w, out _);
        Assert.True(ForkPsionics.On(w));                                  // psionics: the new one by default
        Assert.False(ForkIncarnum.Enabled(w));                            // incarnum: PRC8's by default
        w.Module.Locals.Ints["OW_SYS_PSIONICS"] = ForkSystems.Prc;
        w.Module.Locals.Ints["OW_INCARNUM"] = ForkSystems.New;
        Assert.False(ForkPsionics.On(w));
        Assert.True(ForkIncarnum.Enabled(w));
        Assert.True(ForkClassRules.Pnp(w));                               // the rest stays PnP
        w.Module.Locals.Ints["OW_SYS_PSIONICS"] = ForkSystems.New;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkPsionics.On(w));
        Assert.False(ForkIncarnum.Enabled(w));
    }

    [DataFact]
    public void TheHostChoosesBeforeACharacterEntersAndTheChoiceIsKept()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        Assert.False(w.SystemsLocked);
        w.ChooseSystem(ForkSystems.Psionics, false);
        Assert.False(ForkPsionics.On(w));
        f.Join("Host");
        Assert.True(w.SystemsLocked);
        w.ChooseSystem(ForkSystems.Psionics, true);                       // too late
        Assert.False(ForkPsionics.On(w));
        Assert.Equal(ForkSystems.Prc, w.Module.Locals.Ints["OW_INCARNUM"]);   // the default, written down with the rest
        f.Request("destination"); f.Server.Tick(.01f);
        Assert.False(ForkPsionics.On(f.Server.World));                    // the next chapter keeps it
    }

    [DataFact]
    public void ADataSystemHasItsOwnDefaultAndShowsItsRowsUnderOneVersion()
    {
        using var f = Joined(out var w, out var pc);
        Tables(w, fallback: 0);
        var s = ForkSystems.Find(w, Sys)!;
        Assert.Equal(("Test system", false), (s.Name, s.DefaultNew));
        Assert.Equal(Sys, ForkSystems.OfClass(w, Fighter));
        Assert.Null(ForkSystems.OfClass(w, Cleric));

        Assert.False(ForkSystems.Offers(w, "classes", Fighter));
        Assert.True(ForkSystems.Offers(w, "feat", Toughness));
        Assert.Contains(ProgressionRules.ClassErrors(w, pc, Fighter, player: false), e => e.Message == Hidden);
        Assert.DoesNotContain(ProgressionRules.ClassErrors(w, pc, Cleric, player: false), e => e.Message == Hidden);

        w.Module.Locals.Ints[Var] = ForkSystems.New;
        Assert.True(ForkSystems.Offers(w, "classes", Fighter));
        Assert.False(ForkSystems.Offers(w, "feat", Toughness));
        Assert.True(ForkSystems.Offers(w, "feat", Dodge));
        Assert.DoesNotContain(ProgressionRules.ClassErrors(w, pc, Fighter, player: false), e => e.Message == Hidden);
        Assert.Contains(ProgressionRules.FeatPrerequisiteErrors(w, pc, Toughness, new List<int>()), e => e.Message.Contains("version of its system"));
    }

    [DataFact]
    public void ACharacterKeepsTheVersionItsLevelsWereTakenUnder()
    {
        using var f = Joined(out var w, out var pc);
        Tables(w);
        pc.Classes.Clear();
        ForkSystems.Remember(w, pc, Fighter);                             // as the first level is added
        pc.Classes.Add(new CreatureClass { Class = Fighter, Level = 1 });
        Assert.Equal(ForkSystems.New, pc.Locals.Ints[Record]);
        Assert.Null(ForkSystems.Refusal(w, pc, Fighter));

        w.Module.Locals.Ints[Var] = ForkSystems.Prc;                      // brought into a game with PRC8's
        Assert.Contains("the new version of Test system", ForkSystems.Refusal(w, pc, Fighter));
        Assert.Contains(ProgressionRules.ClassErrors(w, pc, Fighter, player: false), e => e.Message.Contains("the new version of Test system"));
        Assert.Null(ForkSystems.Refusal(w, pc, Cleric));
        ForkSystems.Remember(w, pc, Fighter);
        Assert.Equal(ForkSystems.New, pc.Locals.Ints[Record]);            // not moved while the levels are there

        pc.Classes.Clear();                                               // all of them lost: free again
        Assert.Null(ForkSystems.Refusal(w, pc, Fighter));
        ForkSystems.Remember(w, pc, Fighter);
        Assert.Equal(ForkSystems.Prc, pc.Locals.Ints[Record]);
    }

    [DataFact]
    public void ACharacterOfTheOtherVersionIsStillLegal()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        using var _ = rm;
        var w = new World(rm);
        Tables(w);
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Equal(ForkSystems.New, w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC "))).Locals.Ints.GetValueOrDefault(Record));
        var before = LegalCharacterCheck.Check(w, Gff.Read(Gff.Write(result.Bic!, "BIC "))).Select(e => e.Message).ToList();
        w.Module.Locals.Ints[Var] = ForkSystems.Prc;
        var after = LegalCharacterCheck.Check(w, Gff.Read(Gff.Write(result.Bic!, "BIC "))).Select(e => e.Message).ToList();
        Assert.Equal(before, after);
        Assert.False(ForkSystems.On(w, Sys));                             // the stand-in is gone afterwards
    }
}
