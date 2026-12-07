using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Message spell's whisper link (request 457).</summary>
public class ForkMessageLinkTests
{
    [DataFact]
    public void ALinkHoldsOneCreaturePerCasterLevelAndRunsOut()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s1, _) = f.Join("Caster");
        var (s2, _) = f.Join("Friend");
        var (s3, _) = f.Join("Third");
        var w = f.Server.World;
        var a = s1.Creature!; var b = s2.Creature!; var c = s3.Creature!;
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 0;

        Assert.Equal(ForkMessageLink.Added, ForkMessageLink.Link(w, a, b, 600, 1));
        Assert.Equal(ForkMessageLink.Full, ForkMessageLink.Link(w, a, c, 600, 1));         // one creature to a caster level
        Assert.Equal(ForkMessageLink.Renewed, ForkMessageLink.Link(w, a, b, 600, 1));      // again: the time starts over
        Assert.Equal(ForkMessageLink.Bad, ForkMessageLink.Link(w, a, a, 600, 1));
        Assert.Equal([b], ForkMessageLink.Linked(w, a));
        Assert.Equal([a], ForkMessageLink.Linked(w, b));                                  // both ways

        Assert.True(ForkMessageLink.Relay(w, a, "hi"));                                    // the line stays inside the link
        Assert.True(ForkMessageLink.Relay(w, b, "hi back"));
        Assert.False(ForkMessageLink.Relay(w, c, "anyone"));                               // an outsider whispers as usual
        Assert.True(ForkMessageLink.Carries(w, a, b, 110));                              // request 734: in range, in sight
        var near = b.Position;
        b.Position = a.Position + new System.Numerics.Vector3(40, 0, 0);
        Assert.False(ForkMessageLink.Carries(w, a, b, 110));                             // past medium range (33.5 m)
        b.Position = near;

        Assert.Equal(ForkMessageLink.Added, ForkMessageLink.Link(w, a, c, 600, 2));        // a second level, a second creature
        w.Step(700);                                                                        // ten minutes and more
        Assert.Empty(ForkMessageLink.Linked(w, a));
        Assert.False(ForkMessageLink.Relay(w, a, "gone"));

        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(ForkMessageLink.NotApplicable, ForkMessageLink.Link(w, a, b, 600, 1));
    }
}
