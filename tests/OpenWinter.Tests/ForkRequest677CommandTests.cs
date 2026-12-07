using OpenWinter.Game;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 677 F: a command is readable on its subject, runs out, and a geas punishes a day without obeying.</summary>
public class ForkRequest677CommandTests
{
    [DataFact]
    public void ASuggestionIsOnTheCreatureUntilItEnds()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var c = session.Creature!;
        Assert.True(ForkCommands.Give(w, null, c, "Guard the door", ForkCommands.Suggestion, 1));
        Assert.Equal("Guard the door", c.Locals.Strings[ForkCommands.TextLocal]);
        Assert.True(ForkCommands.End(w, c));
        Assert.False(c.Locals.Strings.ContainsKey(ForkCommands.TextLocal));
        Assert.False(ForkCommands.End(w, c));
    }

    [DataFact]
    public void ALesserGeasWeakensTheDisobedientAndLetsTheObedientRecover()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var c = session.Creature!;
        int str = CreatureRules.AbilityScore(w, c, 0);
        Assert.True(ForkCommands.Give(w, null, c, "Bring me the ring", ForkCommands.LesserGeas, 72));
        var system = w.System<ForkCommands>();
        ForkCommands.Defy(w, c);
        system.Daily(c);
        Assert.Equal(str - 2, CreatureRules.AbilityScore(w, c, 0));
        system.Daily(c);                                        // it tried to obey this day
        Assert.Equal(str, CreatureRules.AbilityScore(w, c, 0));
    }
}
