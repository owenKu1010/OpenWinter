using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Examining your own summon, companion or familiar shows its stats (a player: right-click → Examine on a summon
/// showed only the description).
/// </summary>
public class ExamineAssociateTests
{
    [Fact]
    public void OwnAssociatesAndTheirSummonsAreOwnButOthersAreNot()
    {
        var w = VitalRecoveryTests.World();
        var pc = new Creature { Race = 6, RulesInitialised = true };
        var companion = new Creature { Race = 6, RulesInitialised = true };
        var summon = new Creature { Race = 6, RulesInitialised = true };
        var stranger = new Creature { Race = 6, RulesInitialised = true };
        var other = new Creature { Race = 6, RulesInitialised = true };
        foreach (var c in new[] { pc, companion, summon, stranger, other }) w.Register(c);
        companion.Master = pc.Id;
        summon.Master = companion.Id;
        other.Master = stranger.Id;

        Assert.True(Examine.OwnAssociate(w, pc, companion));
        Assert.True(Examine.OwnAssociate(w, pc, summon));
        Assert.False(Examine.OwnAssociate(w, pc, other));
        Assert.False(Examine.OwnAssociate(w, pc, stranger));
        Assert.False(Examine.OwnAssociate(w, pc, pc));

        // A master loop ends instead of spinning.
        stranger.Master = other.Id;
        Assert.False(Examine.OwnAssociate(w, pc, other));
    }
}
