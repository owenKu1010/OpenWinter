using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// A dead or respawned player is nobody's attack target. Swordflight Ch 1's stock AI kept a monster fighting the
/// player through the death panel and the respawn jump to the Elemental Plane of Air, so it followed her there;
/// killing her (or pressing Respawn) cancels every attack aimed at her, pursuit included.
/// </summary>
public sealed class RespawnCombatTests
{
    static World BareWorld()
    {
        var world = new World(new ResMan(new GamePaths("", "")));
        world.Register(world.Module);
        return world;
    }

    [Fact]
    public void KillingAPlayerCancelsTheAttackAndPursuitAimedAtHer()
    {
        var world = BareWorld();
        var pc = new Creature { Tag = "pc" };
        var monster = new Creature { Tag = "monster" };
        world.Register(pc);
        world.Register(monster);
        var combat = world.System<CombatSystem>();
        combat.State(monster).Target = pc.Id;
        monster.InCombat = true;
        var attack = new AttackAction { Target = pc.Id };
        monster.Actions.Add(attack);

        combat.StopAttacksOn(pc);

        Assert.Empty(monster.Actions);
        Assert.False(monster.InCombat);
        Assert.Equal(GameObject.InvalidId, combat.TargetOf(monster));
        Assert.Equal(GameObject.InvalidId, combat.SwingTargetOf(monster));
    }

    [Fact]
    public void AttacksOnSomeoneElseAreLeftAlone()
    {
        var world = BareWorld();
        var pc = new Creature { Tag = "pc" };
        var other = new Creature { Tag = "other" };
        var monster = new Creature { Tag = "monster" };
        foreach (var c in new[] { pc, other, monster }) world.Register(c);
        var combat = world.System<CombatSystem>();
        combat.State(monster).Target = other.Id;
        monster.InCombat = true;
        var attack = new AttackAction { Target = other.Id };
        monster.Actions.Add(attack);

        combat.StopAttacksOn(pc);

        Assert.Same(attack, Assert.Single(monster.Actions));
        Assert.True(monster.InCombat);
        Assert.Equal(other.Id, combat.TargetOf(monster));
    }
}
