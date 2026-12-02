using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Hearing the war chanter's songs through walls and silence, Scent in the wind, Shaken on ability checks.</summary>
public class ForkSystemsTests
{
    static Creature Put(World w, Area area, Vector3 at)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.AddToArea(c, area, at, 0, exact: true, enterEvent: false);
        return c;
    }

    static (World, Area, ResMan) Academy()
    {
        var resources = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var world = new World(resources);
        var area = new AreaLoader(world).Load("m0q1b"); world.Areas.Add(area);
        return (world, area, resources);
    }

    [DataFact]
    public void AVoiceCarriesThroughAnOpenDoorAndNeedsAGoodEarThroughAClosedOne()
    {
        var (w, area, resources) = Academy(); using var _ = resources;
        var door = area.Objects.OfType<Door>().Single(d => Vector3.Distance(d.Position, new(40, 15, 0)) < .1f);
        var singer = Put(w, area, new(45, 15, 0));
        var listener = Put(w, area, new(35, 15, 0));              // 33 feet: DC 3, +5 through a door
        door.IsOpen = true;
        Assert.True(ForkSound.Hears(w, listener, singer));
        door.IsOpen = false;
        Assert.False(LineOfSight.Between(w, listener, singer));
        var skills = w.System<SkillSystem>();
        listener.Skills[SkillIds.Listen] = 0;
        listener.Abilities[NwRules.AbilityWis] = 4;               // -3: takes 10 for 7, below 8
        Assert.Equal(-3, skills.Rank(listener, SkillIds.Listen));
        Assert.False(ForkSound.Hears(w, listener, singer));
        listener.Abilities[NwRules.AbilityWis] = 10;              // 10 is enough for a door
        Assert.True(ForkSound.Hears(w, listener, singer));
    }

    [DataFact]
    public void AWallNeedsAMuchBetterEarThanADoor()
    {
        var (w, area, resources) = Academy(); using var _ = resources;
        var singer = Put(w, area, new(45, 15, 0));
        var listener = Put(w, area, new(35, 20, 0));              // past the closed door's side: 36 feet, DC 15 + 3
        Assert.False(LineOfSight.Between(w, listener, singer));
        Assert.False(RoomVisibility.ForSound(w, area)!.AllowsPerception(area, listener.Position, singer.Position));
        listener.Skills[SkillIds.Listen] = 0;
        Assert.False(ForkSound.Hears(w, listener, singer));
        listener.Skills[SkillIds.Listen] = 8;
        Assert.True(ForkSound.Hears(w, listener, singer));
    }

    [DataFact]
    public void NoVoiceGetsIntoOutOfOrThroughAZoneOfSilence()
    {
        var (w, area, resources) = Academy(); using var _ = resources;
        var singer = Put(w, area, new(45, 15, 0));
        var listener = Put(w, area, new(45, 18, 0));
        var registry = w.System<NwnxRegistry>();
        int Call(Creature hears, Creature sings)
        {
            registry.Stack.Push(NwnxValue.Object(sings.Id));
            registry.Stack.Push(NwnxValue.Object(hears.Id));
            registry.Call("NWNX_OpenWinter", "HearsVoice");
            return (int)registry.PopAs(NwnxType.Int)!;
        }
        Assert.True(ForkSound.Hears(w, listener, singer));
        Assert.True(ForkSound.Hears(w, singer, singer));
        Assert.Equal(1, Call(listener, singer));

        var table = w.Resources.TwoDA("vfx_persistent");
        int silence = Enumerable.Range(0, table.RowCount).First(i => table.Get(i, "LABEL") == "VFX_MOB_SILENCE");
        w.System<EffectSystem>().ApplyAtLocation(new Effect { Type = EffectConstants.Of(w).AreaOfEffect, Ints = [silence] },
            EffectConstants.Of(w).Temporary, new Location(area.Id, singer.Position, 0), 60);
        Assert.False(ForkSound.Hears(w, listener, singer));       // in the zone, without a silence effect on it
        Assert.False(ForkSound.Hears(w, singer, singer));
        Assert.Equal(2, Call(listener, singer));
    }

    [DataFact]
    public void AVoiceDoesNotPassThroughAZoneBetweenTheTwo()
    {
        var (w, area, resources) = Academy(); using var _ = resources;
        area.Objects.OfType<Door>().Single(d => Vector3.Distance(d.Position, new(40, 15, 0)) < .1f).IsOpen = true;
        var singer = Put(w, area, new(45.5f, 15, 0));
        var listener = Put(w, area, new(35, 15, 0));
        Assert.True(ForkSound.Hears(w, listener, singer));
        var table = w.Resources.TwoDA("vfx_persistent");
        int silence = Enumerable.Range(0, table.RowCount).First(i => table.Get(i, "LABEL") == "VFX_MOB_SILENCE");
        w.System<EffectSystem>().ApplyAtLocation(new Effect { Type = EffectConstants.Of(w).AreaOfEffect, Ints = [silence] },
            EffectConstants.Of(w).Temporary, new Location(area.Id, new(40.2f, 15, 0), 0), 60);
        Assert.False(ForkSound.Hears(w, listener, singer));       // both are outside its 4 m
    }

    [DataFact]
    public void TheDeafAndTheSilencedHearNothing()
    {
        var (w, area, resources) = Academy(); using var _ = resources;
        var singer = Put(w, area, new(45, 15, 0));
        var listener = Put(w, area, new(45, 18, 0));
        listener.Effects.Add(new Effect { Type = PerceptionSystem.EffectDeaf });
        Assert.False(ForkSound.Hears(w, listener, singer));
        listener.Effects.Clear();
        Assert.True(ForkSound.Hears(w, listener, singer));
        singer.Effects.Add(new Effect { Type = PerceptionSystem.EffectSilence });
        Assert.False(ForkSound.Hears(w, listener, singer));
    }

    [DataFact]
    public void TheWindChangesTheRangeOfScentOutdoors()
    {
        var (w, area, resources) = Academy(); using var _ = resources;
        var bear = Put(w, area, new(45, 15, 0));
        var prey = Put(w, area, new(45, 18, 0));
        var env = AreaSettings.Of(w, area);
        env.WindScripted = true; env.WindMagnitude = 1; env.WindDirection = new(0, -1, 0);    // from the prey to the bear
        Assert.Equal(30, ForkScent.RangeFeet(w, bear, prey));     // indoors the wind doesn't count
        area.Are.SetInt("Flags", 0);
        Assert.Equal(60, ForkScent.RangeFeet(w, bear, prey));
        env.WindDirection = new(0, 1, 0);
        Assert.Equal(15, ForkScent.RangeFeet(w, bear, prey));
        env.WindDirection = new(1, 0, 0);
        Assert.Equal(30, ForkScent.RangeFeet(w, bear, prey));
        env.WindDirection = new(0, 1, 0); env.WindScripted = false;
        Assert.Equal(30, ForkScent.RangeFeet(w, bear, prey));
    }

    [DataFact]
    public void ShakenCountsOnTheStrengthSwimCheck()
    {
        var (w, area, resources) = Academy(); using var _ = resources;
        var c = Put(w, area, new(45, 15, 0));
        int before = CreatureRules.SwimBonus(w, c);
        c.Effects.Add(new Effect { Type = 1, Tag = ForkClassRules.ShakenTag });
        Assert.Equal(before - 2, CreatureRules.SwimBonus(w, c));
    }
}
