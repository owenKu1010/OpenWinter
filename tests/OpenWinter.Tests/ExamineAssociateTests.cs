using OpenWinter.Game;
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

    [Fact]
    public void WhileDrivingACompanionThePlayersOwnCharacterAndOtherAssociatesAreOwn()
    {
        var w = VitalRecoveryTests.World();
        var pc = new Creature { Race = 6, RulesInitialised = true };
        var driven = new Creature { Race = 6, RulesInitialised = true };
        var familiar = new Creature { Race = 6, RulesInitialised = true };
        var summon = new Creature { Race = 6, RulesInitialised = true };
        var stranger = new Creature { Race = 6, RulesInitialised = true };
        foreach (var c in new[] { pc, driven, familiar, summon, stranger }) w.Register(c);
        driven.Master = pc.Id;
        familiar.Master = pc.Id;
        summon.Master = familiar.Id;
        driven.Player = new PlayerSession { Connection = null!, PlayerName = "pc", Creature = driven, FamiliarMaster = pc, PartyControl = true };

        Assert.True(Examine.OwnAssociate(w, driven, pc));
        Assert.True(Examine.OwnAssociate(w, driven, familiar));
        Assert.True(Examine.OwnAssociate(w, driven, summon));
        Assert.False(Examine.OwnAssociate(w, driven, driven));
        Assert.False(Examine.OwnAssociate(w, driven, stranger));

        // Without party control a companion sees only its own associates.
        driven.Player = null;
        Assert.False(Examine.OwnAssociate(w, driven, pc));
        Assert.False(Examine.OwnAssociate(w, driven, familiar));
    }
}
