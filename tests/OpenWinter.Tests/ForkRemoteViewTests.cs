using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 196: viewing from elsewhere (ForkRemoteView) and the creatures a character knows of (ForkKnownCreatures).</summary>
public class ForkRemoteViewTests
{
    const int Psion = 4, MageArmor = 102, Shield = 107;

    sealed class NullConnection : IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    static (World W, OpenWinter.Game.Areas.Area Area, Creature Pc) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("remote view");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_psionics", $" Class Book Powers Ability\n0 {Psion} t_book t_powers INT\n");
        Table("t_book", " PowersKnown MaxPowerLevel PowerPoints\n0 3 1 2\n1 5 1 6\n2 7 2 11\n3 9 2 17\n4 11 3 25\n5 13 3 35\n");
        Table("t_powers", $" Label Level FeatID RealSpellID\n0 armor 1 100 {MageArmor}\n1 shield 1 101 {Shield}\n");
        Table("fork_powers", $" Spell Script Augment Remote\n0 {MageArmor} a 0 1\n1 {Shield} b 0 ****\n");
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var pc = Person(w, area, "Seer", 30);
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        pc.Player.Creature = pc;
        pc.Abilities[NwRules.AbilityInt] = 18;
        var cls = new CreatureClass { Class = Psion, Level = 5 };
        cls.KnownSpells[1].AddRange(new[] { MageArmor, Shield });
        pc.Classes.Add(cls);
        return (w, area, pc);
    }

    static Creature Person(World w, OpenWinter.Game.Areas.Area area, string name, float x, string tag = "")
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6, Name = new LocString(name), Tag = tag };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 14;
        w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    [DataFact]
    public void ASightAndHearingOnlyViewGetsNothingFromBlindsense()
    {
        var (w, area, pc) = Make();
        var view = ForkRemoteView.Of(w);
        Assert.False(view.SightHearingOnly(pc));                                  // no view yet
        var sensor = view.Start(pc, null, new Location(area.Id, new(60, 20, 0), 0), 0)!;
        var near = Person(w, area, "Near", 30);
        w.Jump(near, new Location(area.Id, sensor.Position + new System.Numerics.Vector3(12, 0, 0), 0));
        sensor.Locals.Ints[PerceptionSystem.BlindsenseLocal] = 100;               // what the body's senses would give it
        sensor.Effects.Add(new Effect { Type = PerceptionSystem.EffectBlindness });   // sight alone sees nothing
        var perception = w.System<PerceptionSystem>();
        Assert.Contains(sensor.Effects, e => e.Type == PerceptionSystem.EffectBlindness);
        Assert.True(System.Numerics.Vector3.Distance(sensor.Position, near.Position) > 6);
        perception.Update(sensor);
        Assert.Contains(near.Id, sensor.Society.Heard);                           // pinpointed by blindsense
        Assert.False(ForkRemoteView.SightOnly(w, sensor));

        Assert.True(view.SightHearingOnly(sensor));
        Assert.True(ForkRemoteView.SightOnly(w, sensor));
        perception.Update(sensor);
        Assert.DoesNotContain(near.Id, sensor.Society.Heard);                     // no longer through the sensor
        Assert.True(view.SightHearingOnly(pc, false));
        perception.Update(sensor);
        Assert.Contains(near.Id, sensor.Society.Heard);
    }

    [DataFact]
    public void ASensorStandsFacingTheWayTheBodyLooksAtAnyHeading()
    {
        var (w, area, pc) = Make();
        var view = ForkRemoteView.Of(w);
        pc.Facing = MathF.PI / 2;                                                  // radians: north
        var sensor = view.Start(pc, null, new Location(area.Id, new(60, 20, 0), 90), 0)!;
        Assert.Equal(90f, sensor.FacingDegrees, 1);
    }

    [DataFact]
    public void ASensorTakesTheViewAndManifestsTheRemotePowersOutOfTheBodysPoints()
    {
        var (w, area, pc) = Make();
        var session = pc.Player!;
        var view = ForkRemoteView.Of(w);
        var sensor = view.Start(pc, null, new Location(area.Id, new(60, 20, 0), 0), 6)!;
        Assert.NotNull(sensor);
        Assert.Same(sensor, session.Creature);                                   // the player sees from it
        Assert.Same(pc, session.FamiliarMaster);
        Assert.False(pc.IsPC);
        var marker = Person(w, area, "Marker", 30);                              // where a jump to that spot lands on the walkmesh
        w.Jump(marker, new Location(area.Id, new(60, 20, 0), 0));
        Assert.True(System.Numerics.Vector3.Distance(sensor.Position, marker.Position) < 6);       // each kept out of the other's way
        Assert.True(System.Numerics.Vector3.Distance(sensor.Position, pc.Position) > 20);
        Assert.Same(pc, ForkRemoteView.BodyOf(sensor));
        Assert.Same(sensor, view.SensorOf(pc));
        Assert.Contains(sensor.Effects, e => e.Type == OpenWinter.Game.Combat.CombatK.EffectEthereal);

        Assert.Contains(MageArmor, sensor.Classes[0].KnownSpells[1]);            // Remote = 1 only
        Assert.DoesNotContain(Shield, sensor.Classes[0].KnownSpells[1]);
        Assert.NotNull(ForkPsionics.FindPowerOf(w, sensor, Psion, MageArmor));
        Assert.Equal(ForkPsionics.ManifesterLevel(w, pc, Psion), ForkPsionics.ManifesterLevel(w, sensor, Psion));
        int left = ForkPsionics.PointsLeft(w, pc);
        Assert.True(ForkPsionics.Spend(w, sensor, 3));
        Assert.Equal(left - 3, ForkPsionics.PointsLeft(w, pc));
        Assert.Equal(left - 3, ForkPsionics.PointsLeft(w, sensor));
        ForkPsionics.GiveBack(sensor, 3);
        Assert.Equal(left, ForkPsionics.PointsLeft(w, pc));

        w.SkipTime(7);                                                           // the time runs out
        view.Step(0.1f);
        Assert.Same(pc, session.Creature);
        Assert.True(pc.IsPC);
        Assert.True(sensor.IsDestroyed || sensor.Destroying);
        Assert.Null(view.SensorOf(pc));
        Assert.Null(ForkRemoteView.BodyOf(sensor));
    }

    [DataFact]
    public void OnePowerThroughTheViewpoint()                                                // 接口 313
    {
        var (w, area, pc) = Make();
        var session = pc.Player!;
        var view = ForkRemoteView.Of(w);
        Assert.False(view.AllowManifest(pc));                                    // no view
        foreach (bool makes in new[] { true, false })
        {
            var sensor = view.Start(pc, null, pc.Location, 0)!;
            Assert.Null(ForkPsionics.FindPowerOf(w, sensor, Psion, Shield));
            Assert.True(view.AllowManifest(pc, makes ? -100 : 100, 2));
            var power = ForkPsionics.FindPowerOf(w, sensor, Psion, Shield)!;      // any power the body knows, at twice the points
            Assert.Equal(2, power.Points);
            Assert.Equal(1, ForkPsionics.FindPowerOf(w, pc, Psion, Shield)!.Points);
            Assert.Equal(makes, ForkRemoteView.Manifests(w, sensor, power));
            Assert.Null(ForkPsionics.FindPowerOf(w, sensor, Psion, MageArmor));   // one only
            Assert.Same(sensor, view.SensorOf(pc));                               // the view lasts until the script has run
            w.Step(0.5f);
            Assert.Null(view.SensorOf(pc));
            Assert.Same(pc, session.Creature);
            Assert.False(sensor.IsDestroyed || sensor.Destroying);                // it lingers for what the script delays
            Assert.Same(pc, ForkRemoteView.BodyOf(sensor));
            for (int i = 0; i <= ForkRemoteView.LingerSeconds; i++) w.Step(1f);
            Assert.True(sensor.IsDestroyed || sensor.Destroying);
        }
    }

    [DataFact]
    public void ASensorOnACreatureKeepsToItAndEndsWhenItIsGone()
    {
        var (w, area, pc) = Make();
        var view = ForkRemoteView.Of(w);
        var npc = Person(w, area, "Mark", 50, "MARK");
        var sensor = view.Start(pc, npc, Location.Invalid, 0)!;
        Assert.True(System.Numerics.Vector3.Distance(sensor.Position, npc.Position) < 3);
        w.Jump(npc, new Location(area.Id, new(70, 25, 0), 0));
        view.Step(0.1f);
        Assert.True(System.Numerics.Vector3.Distance(sensor.Position, npc.Position) < 3);

        Assert.Null(view.Start(npc, pc, Location.Invalid, 0));                   // not a player's character

        w.Destroy(npc);
        view.Step(0.1f);
        Assert.Same(pc, pc.Player?.Creature);
        Assert.Null(view.SensorOf(pc));

        sensor = view.Start(pc, null, pc.Location, 0)!;                          // the player lets go
        new OpenWinter.Game.Players.FamiliarPossession(w).Release(pc.FamiliarController!);
        view.Step(0.1f);
        Assert.Null(view.SensorOf(pc));
        Assert.True(sensor.IsDestroyed || sensor.Destroying);
    }

    [DataFact]
    public void ACharacterKnowsTheCreaturesItSees()
    {
        var (w, area, pc) = Make();
        var a = Person(w, area, "Alpha", 40, "ALPHA");
        var b = Person(w, area, "Beta", 41, "BETA");
        Assert.Empty(ForkKnownCreatures.List(pc));
        ForkKnownCreatures.Saw(w, pc, a);
        ForkKnownCreatures.Saw(w, pc, b);
        ForkKnownCreatures.Saw(w, pc, a);                                        // once only
        Assert.Equal(new[] { "Alpha", "Beta" }, ForkKnownCreatures.List(pc).Select(k => k.Name));
        Assert.Same(b, ForkKnownCreatures.Find(w, ForkKnownCreatures.List(pc)[1]));

        Assert.Equal(-1, ForkKnownCreatures.Picked(pc));
        Assert.True(ForkKnownCreatures.Pick(pc, 1));
        Assert.Equal(1, ForkKnownCreatures.Picked(pc));
        Assert.True(ForkKnownCreatures.Remove(pc, 0));                           // the pick moves with its entry
        Assert.Equal(0, ForkKnownCreatures.Picked(pc));
        Assert.Equal("Beta", ForkKnownCreatures.List(pc)[0].Name);

        var gone = ForkKnownCreatures.List(pc)[0];                               // a new object of the same tag and name stands in
        w.Destroy(b);
        Assert.Null(ForkKnownCreatures.Find(w, gone));
        var again = Person(w, area, "Beta", 42, "BETA");
        Assert.Same(again, ForkKnownCreatures.Find(w, gone));

        var sensor = ForkRemoteView.Of(w).Start(pc, null, pc.Location, 0)!;     // what the sensor sees goes to the body
        var c = Person(w, area, "Gamma", 43, "GAMMA");
        ForkKnownCreatures.Saw(w, sensor, c);
        Assert.Contains(ForkKnownCreatures.List(pc), k => k.Name == "Gamma");
        Assert.Empty(ForkKnownCreatures.List(sensor));
        ForkKnownCreatures.Saw(w, a, c);                                         // not a player's character
        Assert.Empty(ForkKnownCreatures.List(a));

        for (int i = 0; i < ForkKnownCreatures.Most + 5; i++) ForkKnownCreatures.Add(w, pc, Person(w, area, "N" + i, 20, "N" + i));
        Assert.Equal(ForkKnownCreatures.Most, ForkKnownCreatures.List(pc).Count);
        Assert.Equal("N" + (ForkKnownCreatures.Most + 4), ForkKnownCreatures.List(pc)[^1].Name);
    }
}
