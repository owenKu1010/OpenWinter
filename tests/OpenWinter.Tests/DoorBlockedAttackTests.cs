using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Attacks at a target across a wall or a shut door. Measured on nwserver (parity suite door_melee): an
/// attacker ordered ActionAttack on a creature behind a shut door stands still, makes no swing, reports no
/// GetAttackTarget and leaves combat within a round; the pair fighting in the open stop swinging the tick
/// a door shuts on them and swing on when it opens; an invisible target in the open is still attacked.
/// </summary>
public sealed class DoorBlockedAttackTests
{
    sealed class Rig
    {
        public readonly World World;
        public readonly Area Area;
        public readonly CombatSystem Combat;
        public readonly Creature Attacker;
        public readonly Creature Target;
        public readonly Door Door;
        public int Swings;

        public Rig(float attackerX, float attackerY, float targetX, float targetY)
        {
            var resources = new ResMan(TestData.Paths);
            resources.AddBaseGame(includeUserOverride: false);
            World = new World(resources);
            World.Register(World.Module);
            Area = new Area { ResRef = "door_attack", Width = 4, Height = 4 };
            Area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 3, true);
            Area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 3, true);
            World.Register(Area); World.Areas.Add(Area);
            World.Factions.SetFactionReputation(FactionTable.Hostile, FactionTable.Defender, 0);
            World.Factions.SetFactionReputation(FactionTable.Defender, FactionTable.Hostile, 0);
            Combat = World.System<CombatSystem>();
            // A shut door across the line at x=10, from y=8 to y=12; its slab blocks sight.
            Door = new Door { Tag = "DOOR", Position = new(10, 10, 0) };
            World.AddToArea(Door, Area, Door.Position, 0, exact: true);
            Door.WalkmeshOwner = (int)Door.Id;
            Area.Walkmesh.SetClosedDoorOwner(Door.WalkmeshOwner);
            // A shut door in a wall: a 0.6 m thick slab across the whole map, so the attacker cannot walk round
            // it (and hugging the near face, within the sight line's 0.3 m end margin, still leaves the far face
            // blocking the line). Only the door opening or shutting changes whether the way is clear.
            Area.Walkmesh.Add(new(9.7f, 0, 0), new(9.7f, 40, 0), new(9.7f, 40, 3), 7, false, Door.WalkmeshOwner);
            Area.Walkmesh.Add(new(9.7f, 0, 0), new(9.7f, 40, 3), new(9.7f, 0, 3), 7, false, Door.WalkmeshOwner);
            Area.Walkmesh.Add(new(10.3f, 0, 0), new(10.3f, 0, 3), new(10.3f, 40, 3), 7, false, Door.WalkmeshOwner);
            Area.Walkmesh.Add(new(10.3f, 0, 0), new(10.3f, 40, 3), new(10.3f, 40, 0), 7, false, Door.WalkmeshOwner);
            Attacker = Make(attackerX, attackerY, FactionTable.Hostile);
            Target = Make(targetX, targetY, FactionTable.Defender);
            // Every attack roll a natural 20, every damage roll full: swings and damage are deterministic.
            Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(20, 400).ToArray());
        }

        Creature Make(float x, float y, int faction)
        {
            var c = World.Creatures.FromTemplate(new GffStruct());
            c.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
            c.Race = 6; c.AppearanceType = 6;
            for (int i = 0; i < c.Abilities.Length; i++) c.Abilities[i] = 10;
            c.MaxHitPoints = c.CurrentHitPoints = 1000;
            c.Faction = faction;
            c.Size = 3;
            World.Register(c);
            CreatureRules.EnsureInit(World, c);
            World.AddToArea(c, Area, new(x, y, 0), 0, exact: true);
            return c;
        }

        public void Run(float seconds)
        {
            for (int i = 0; i < seconds * 30; i++) World.Step(1f / 30);
        }
    }

    [DataFact]
    public void AttackOrderAtATargetBehindAShutDoorMakesNoSwingUntilItOpens()
    {
        var r = new Rig(8.5f, 10, 11.5f, 10);
        Assert.False(LineOfSightShut(r));
        r.Attacker.Actions.Add(new AttackAction { Target = r.Target.Id });
        int hp = r.Target.CurrentHitPoints;
        r.Run(3f);
        Assert.Equal(hp, r.Target.CurrentHitPoints);
        Assert.Equal(GameObject.InvalidId, r.Combat.ReportedTarget(r.Attacker));
        Assert.False(r.Attacker.InCombat);
        // The order stays in the queue, the current action still the attack (nwserver: ACTION_ATTACKOBJECT).
        Assert.Equal(3, r.Attacker.Actions[0].ActionType);
        // Opening the door lets the order through: it closes in and swings.
        DoorService.Open(r.World, r.Door, r.Attacker);
        r.Run(8f);
        Assert.True(r.Target.CurrentHitPoints < hp);
        Assert.True(r.Combat.ReportedTarget(r.Attacker) != GameObject.InvalidId);
    }

    [DataFact]
    public void ShuttingTheDoorMidFightStopsTheSwingsUntilItOpensAgain()
    {
        // 1.6 m apart, one on each side of the door, as the parity suite's case B.
        var r = new Rig(9.2f, 10, 10.8f, 10);
        DoorService.Open(r.World, r.Door, r.Attacker);
        r.Attacker.Actions.Add(new AttackAction { Target = r.Target.Id });
        r.Run(4f);
        int hits = r.Target.CurrentHitPoints;
        Assert.True(hits < 1000, "the fight should have started while the door was open");
        DoorService.Close(r.World, r.Door, r.Attacker);
        r.Run(1f);                                            // a swing in flight when the door shut still lands (0.55 s impact delay)
        hits = r.Target.CurrentHitPoints;
        r.Run(7f);
        Assert.Equal(hits, r.Target.CurrentHitPoints);       // nothing lands while the way is blocked
        Assert.Equal(GameObject.InvalidId, r.Combat.ReportedTarget(r.Attacker));
        // The order stays queued and the fight resumes once the door is open again.
        DoorService.Open(r.World, r.Door, r.Attacker);
        r.Run(8f);
        Assert.True(r.Target.CurrentHitPoints < hits);
    }

    [DataFact]
    public void AnInvisibleTargetInTheOpenIsStillAttacked()
    {
        var r = new Rig(8.5f, 10, 11.5f, 10);
        DoorService.Open(r.World, r.Door, r.Attacker);
        r.Target.Effects.Add(new Effect { Type = CombatK.EffectInvisibility, DurationType = 2 });
        r.Attacker.Actions.Add(new AttackAction { Target = r.Target.Id });
        r.Run(8f);
        Assert.True(r.Target.CurrentHitPoints < 1000);
    }

    static bool LineOfSightShut(Rig r) => OpenWinter.Game.Society.LineOfSight.Between(r.World, r.Attacker, r.Target);

    [DataFact]
    public void APnpLivingArrowFliesThroughAWallThatStopsAnOrdinaryShot()
    {
        // Tabletop rules: request 574 says a shot blocked by a wall doesn't happen; request 781 lets a living
        // arrow ignore walls. The two meet here: same archer, same shut door, only OW_LIVING_ARROW differs.
        var r = new Rig(8.5f, 10, 11.5f, 10);
        r.World.Module.Locals.Ints.Clear();                  // tabletop rules (PnpRules)
        var bow = new Item { BaseItem = 8, StackSize = 1, ResRef = "test_bow", Tag = "test_bow" };
        r.World.Register(bow);
        bow.Possessor = r.Attacker.Id;
        r.Attacker.Equipment[EquipSlot.RightHand] = bow;
        var arrows = new Item { BaseItem = 20, StackSize = 99, ResRef = "test_arrows", Tag = "test_arrows" };
        r.World.Register(arrows);
        arrows.Possessor = r.Attacker.Id;
        r.Attacker.Equipment[EquipSlot.Arrows] = arrows;
        // The door is shut on the archer: an ordinary tabletop shot is blocked and the shooter is told so.
        r.Attacker.Actions.Add(new AttackAction { Target = r.Target.Id });
        int hp = r.Target.CurrentHitPoints;
        r.Run(8f);
        Assert.Equal(hp, r.Target.CurrentHitPoints);
        // A living arrow ignores walls: it flies through the shut door and lands.
        r.Attacker.Locals.Ints[CombatSystem.LivingArrowLocal] = 1;
        r.Run(8f);
        Assert.True(r.Target.CurrentHitPoints < hp);
    }
}
