using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Progression;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What the player is told in a module without the class and race expansion pack. The tables are made up.</summary>
public class ForkPackNoticeTests
{
    const int Fighter = 4, NoSuchClass = 4000, NoSuchRace = 4000;
    const string Psionics = "New psionics (PRC8's psionics are played instead)",
        Classes = "The pack's new classes and races, and the redone abilities of old classes";

    static void Table(MemorySource s, string name, string text) =>
        s.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));

    static void Add(World w, params string[] tables)
    {
        var source = new MemorySource("pack tables");
        foreach (var name in tables) Table(source, name, "  Class Book Powers Ability\n0 4 t_book t_powers INT\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
    }

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var pc = session.Creature!;
        pc.Race = 6;
        pc.Classes.Clear();
        var cls = new CreatureClass { Class = Fighter, Level = 3 };
        cls.KnownSpells[1].Add(1);
        pc.Classes.Add(cls);
        return (f, f.Server.World, pc);
    }

    [DataFact]
    public void AModuleWithoutThePackLacksItsSystemsAndHidesStoredPowers()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.Contains(Classes, ForkPackNotice.Missing(w));
        Assert.Contains(Psionics, ForkPackNotice.Missing(w));
        var lost = ForkPackNotice.Lost(w, pc);
        Assert.Single(lost.HiddenPowers);
        Assert.Equal(0, lost.UnknownLevels);
        Assert.False(lost.UnknownRace);
        Add(w, "fork_psionics");
        Assert.DoesNotContain(Psionics, ForkPackNotice.Missing(w));
        Assert.Empty(ForkPackNotice.Lost(w, pc).HiddenPowers);   // a manifester again: its powers show
    }

    [DataFact]
    public void TheClassicRulesOnlyMissWhatTheyWouldPlay()
    {
        var (f, w, _) = Setup(); using var __ = f;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var missing = ForkPackNotice.Missing(w);
        Assert.Contains(Classes, missing);
        Assert.DoesNotContain(Psionics, missing);
        Add(w, "fork_classfeat", "fork_dragon");
        Assert.Empty(ForkPackNotice.Missing(w));
    }

    [DataFact]
    public void LevelsAndARaceTheModuleLacksAreCounted()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        pc.Classes.Add(new CreatureClass { Class = NoSuchClass, Level = 5 });
        pc.Race = NoSuchRace;
        var lost = ForkPackNotice.Lost(w, pc);
        Assert.Equal(5, lost.UnknownLevels);
        Assert.True(lost.UnknownRace);
    }
}
