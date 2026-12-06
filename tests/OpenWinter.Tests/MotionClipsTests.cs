using System.Text;
using OpenWinter.Aurora.Models;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>A flying (swimming, climbing, grappled) creature keeps its skeleton and borrows clips: the server's say and the clip list.</summary>
public class MotionClipsTests
{
    static byte[] Model(string name, string super, float scale, params string[] clips)
    {
        var s = new StringBuilder();
        s.Append($"newmodel {name}\nsetsupermodel {name} {super}\nsetanimationscale {scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}\n");
        s.Append($"beginmodelgeom {name}\nnode dummy rootdummy\n  parent NULL\nendnode\nendmodelgeom {name}\n");
        foreach (var clip in clips)
            s.Append($"newanim {clip} {name}\n  length 1\n  node dummy rootdummy\n    parent NULL\n    positionkey 1\n      0 0 0 1\n  endnode\ndoneanim {clip} {name}\n");
        s.Append($"donemodel {name}\n");
        return Encoding.ASCII.GetBytes(s.ToString());
    }

    static ResMan Resources(MemorySource source)
    {
        var rm = new ResMan(TestData.Paths);
        rm.Add(source);
        return rm;
    }

    static MemorySource Skeletons()
    {
        var source = new MemorySource("fixture");
        source.Set(ResKey.Of("ow_ba", ResType.Mdl), Model("ow_ba", "NULL", 1f, "pause1", "walk", "sitdown"));
        source.Set(ResKey.Of("ow_mid", ResType.Mdl), Model("ow_mid", "ow_ba", 0.5f, "taunt"));
        source.Set(ResKey.Of("ow_dwarf", ResType.Mdl), Model("ow_dwarf", "ow_mid", 0.8f));
        source.Set(ResKey.Of("ow_fly", ResType.Mdl), Model("ow_fly", "NULL", 1f, "pause1", "walk", "glide"));
        return source;
    }

    [DataFact]
    public void BorrowedClipsReplaceTheSameNamesAndTakeTheWholeScaleOfTheSkeleton()
    {
        using var rm = Resources(Skeletons());
        var models = new ModelCache(rm);
        var dwarf = models.Get("ow_dwarf")!;
        var fly = models.Get("ow_fly")!;

        var plain = MotionClips.Clips(models, dwarf, null);
        Assert.Equal(models.AllAnimations(dwarf).Select(a => (a.Name, a.Animation, a.Inherited)), plain.Select(c => (c.Name, c.Animation, c.Inherited)));
        Assert.All(plain, c => { Assert.False(c.Borrowed); Assert.Equal(models.AnimationScale(dwarf, c.Name), c.Scale); });

        var flying = MotionClips.Clips(models, dwarf, fly).ToDictionary(c => c.Name);
        // The same names as before: a clip only the flying model has (glide) is not added.
        Assert.Equal(plain.Select(c => c.Name).Order(), flying.Keys.Order());
        Assert.Same(fly.Animations["pause1"], flying["pause1"].Animation);
        Assert.Same(fly.Animations["walk"], flying["walk"].Animation);
        Assert.True(flying["walk"].Borrowed);
        // The dwarf to the root of its chain: 0.8 x 0.5, what its own root clips are scaled by.
        Assert.Equal(0.4f, flying["walk"].Scale, 5);
        Assert.Equal(models.AnimationScale(dwarf, "sitdown"), flying["walk"].Scale, 5);
        // What the flying model lacks stays the skeleton's own, scaled as ever.
        Assert.Same(models.Get("ow_ba")!.Animations["sitdown"], flying["sitdown"].Animation);
        Assert.False(flying["sitdown"].Borrowed);
        Assert.Equal(0.4f, flying["sitdown"].Scale, 5);
        Assert.Equal(0.8f, flying["taunt"].Scale, 5);
        // The root skeleton itself borrows at 1.
        Assert.Equal(1f, MotionClips.Clips(models, models.Get("ow_ba")!, fly).Single(c => c.Name == "walk").Scale);
    }

    [DataFact]
    public void AnAppearanceOwnRowComesFirstAndClipsNamedOwAreBroughtIn()
    {
        var source = Skeletons();
        source.Set(ResKey.Of("ow_dragon", ResType.Mdl), Model("ow_dragon", "NULL", 1f, "pause1", "walk"));
        source.Set(ResKey.Of("ow_dflight", ResType.Mdl), Model("ow_dflight", "NULL", 1f, "pause1", "ow_takeoff", "ow_land", "glide"));
        source.Set(ResKey.Of("fork_motion", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n  Label Model1 Model2 Model3 Model4\n0 None **** **** **** ****\n1 Flying ow_fly **** **** ****\n"));
        source.Set(ResKey.Of("fork_motion_app", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n  Appearance Motion Model1 Model2 Model3 Model4\n0 1584 1 ow_absent ow_dflight **** ****\n1 1585 2 ow_fly **** **** ****\n"));
        using var rm = Resources(source);
        var models = new ModelCache(rm);
        Assert.Equal(new[] { "ow_absent", "ow_dflight" }, MotionClips.Candidates(rm, Appearance.MotionFlying, 1584));
        Assert.Equal(new[] { "ow_fly" }, MotionClips.Candidates(rm, Appearance.MotionFlying, 1700));   // not listed: fork_motion
        Assert.Empty(MotionClips.ForAppearance(rm, 1700, Appearance.MotionFlying));
        Assert.Empty(MotionClips.ForAppearance(rm, 1584, Appearance.MotionSwimming));
        var chosen = MotionClips.Source(models, rm, Appearance.MotionFlying, 1584)!;
        Assert.Same(models.Get("ow_dflight"), chosen);

        var dragon = models.Get("ow_dragon")!;
        var clips = MotionClips.Clips(models, dragon, chosen).ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        Assert.Same(chosen.Animations["pause1"], clips["pause1"].Animation);
        Assert.False(clips.ContainsKey("glide"));                               // not named ow_: left behind, as before
        Assert.Same(chosen.Animations["ow_takeoff"], clips["ow_takeoff"].Animation);
        Assert.True(clips["ow_land"].Borrowed);
        Assert.Equal(1f, clips["ow_land"].Scale, 5);
        Assert.Equal(new[] { "ow_land", "ow_takeoff", "pause1", "walk" }, clips.Keys.Order(StringComparer.OrdinalIgnoreCase));
    }

    [DataFact]
    public void ABorrowedModelFitsOnlyWhenItMovesTheNodesOfTheSkeleton()
    {
        var source = Skeletons();
        source.Set(ResKey.Of("ow_alien", ResType.Mdl), Encoding.ASCII.GetBytes(
            "newmodel ow_alien\nsetsupermodel ow_alien NULL\nbeginmodelgeom ow_alien\nnode dummy rootdummy\n  parent NULL\nendnode\nendmodelgeom ow_alien\n"
            + "newanim walk ow_alien\n  length 1\n  node dummy tentacle\n    parent NULL\n    positionkey 1\n      0 0 0 1\n  endnode\ndoneanim walk ow_alien\ndonemodel ow_alien\n"));
        source.Set(ResKey.Of("ow_still", ResType.Mdl), Model("ow_still", "NULL", 1f));
        using var rm = Resources(source);
        var models = new ModelCache(rm);
        var ba = models.Get("ow_ba")!;
        Assert.True(MotionClips.Fits(models, ba, models.Get("ow_fly")!));           // moves rootdummy, which ow_ba has
        Assert.False(MotionClips.Fits(models, ba, models.Get("ow_alien")!));        // moves a node ow_ba lacks
        Assert.False(MotionClips.Fits(models, ba, models.Get("ow_still")!));        // no clips at all
    }

    [DataFact]
    public void TheFirstInstalledModelOfTheListIsUsed()
    {
        var source = Skeletons();
        using (var rm = Resources(source))
        {
            // No table: flying looks for the two packs, the rest for nothing; neither pack is here.
            Assert.Equal(new[] { "a_flying", "wg_succubus2" }, MotionClips.Candidates(rm, Appearance.MotionFlying));
            Assert.Empty(MotionClips.Candidates(rm, Appearance.MotionSwimming));
            Assert.Empty(MotionClips.Candidates(rm, Appearance.MotionNone));
            Assert.Null(MotionClips.Source(new ModelCache(rm), rm, Appearance.MotionSwimming));
        }
        source.Set(ResKey.Of("fork_motion", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n  Label Model1 Model2 Model3 Model4\n0 None **** **** **** ****\n1 Flying ow_absent OW_FLY ow_ba ****\n2 Swimming ow_dwarf **** **** ****\n"));
        using (var rm = Resources(source))
        {
            var models = new ModelCache(rm);
            Assert.Equal(new[] { "ow_absent", "ow_fly", "ow_ba" }, MotionClips.Candidates(rm, Appearance.MotionFlying));
            Assert.Same(models.Get("ow_fly"), MotionClips.Source(models, rm, Appearance.MotionFlying));
            // A model with no clips of its own still counts through its supermodels.
            Assert.Same(models.Get("ow_dwarf"), MotionClips.Source(models, rm, Appearance.MotionSwimming));
            Assert.Null(MotionClips.Source(models, rm, Appearance.MotionClimbing));
        }
    }

    [DataFact]
    public void TheServerSaysTheMotionWithTheLookAndNeverKeepsIt()
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame(includeUserOverride: false);
        var world = new World(resources);
        world.Register(world.Module);
        var area = new Area { ResRef = "motionpub", Width = 4, Height = 4 };
        world.Register(area); world.Areas.Add(area);
        var server = new GameServer(world, new ServerOptions { StartArea = area.ResRef, DefaultAppearance = 1, Vault = VaultMode.Local });
        var pair = LoopbackConnection.CreatePair(); server.Accept(pair.Server);
        pair.Client.Send(new HelloMessage { PlayerName = "Motion tester" }.Write());
        void Tick(int count) { for (int i = 0; i < count; i++) server.Tick(1f / 30); }
        Tick(1);
        var pc = server.Sessions.Single().Creature!;
        byte? Last()
        {
            byte? last = null;
            while (pair.Client.TryReceive(out var bytes))
            {
                var reader = new MessageReader(bytes);
                if (reader.Type != MessageType.Appearance) continue;
                var message = AppearanceMessage.Read(reader);
                if (message.ObjectId == pc.Id) last = message.Appearance.Motion;
            }
            return last;
        }
        Tick(40); Last();
        byte phenotype = pc.Phenotype;
        Assert.Equal(Appearance.MotionNone, CreatureRules.Motion(world, pc));

        pc.Locals.Ints[CreatureRules.FlyLocal] = 20;
        Assert.Equal(Appearance.MotionFlying, CreatureRules.Motion(world, pc));
        world.MarkChanged(pc); Tick(80);
        Assert.Equal(Appearance.MotionFlying, Last());
        Assert.Equal(phenotype, pc.Phenotype);

        pc.Locals.Ints.Remove(CreatureRules.FlyLocal);
        world.MarkChanged(pc); Tick(80);
        Assert.Equal(Appearance.MotionNone, Last());

        // A script's say comes before what the creature does; -1 shows none.
        pc.Locals.Ints[CreatureRules.MotionLocal] = Appearance.MotionSwimming;
        Assert.Equal(Appearance.MotionSwimming, CreatureRules.Motion(world, pc));
        pc.Locals.Ints[CreatureRules.FlyLocal] = 20;
        pc.Locals.Ints[CreatureRules.MotionLocal] = -1;
        Assert.Equal(Appearance.MotionNone, CreatureRules.Motion(world, pc));
        pc.Locals.Ints[CreatureRules.MotionLocal] = 9;
        Assert.Equal(Appearance.MotionNone, CreatureRules.Motion(world, pc));
        pc.Locals.Ints.Remove(CreatureRules.MotionLocal);

        // Scorn Earth's foot of hover is a stand.
        pc.Locals.Ints.Remove(CreatureRules.FlyLocal);
        pc.Feats.Add(CreatureRules.FeatScornEarth);
        Assert.True(CreatureRules.IsFlying(pc));
        Assert.Equal(Appearance.MotionNone, CreatureRules.Motion(world, pc));
        resources.Dispose();
    }

    [Fact]
    public void TheMotionTravelsWithTheLook()
    {
        var w = new MessageWriter(MessageType.Appearance);
        new AppearanceMessage { ObjectId = 7, Appearance = new Appearance { Type = 6, Motion = Appearance.MotionGrappled, Equipment = { new ItemVisual { Slot = 0x10, BaseItem = 22 } } } }.Write();
        new Appearance { Type = 6, Motion = Appearance.MotionGrappled, MonkeyGrip = true }.Write(w);
        var read = Appearance.Read(new MessageReader(w.ToArray()));
        Assert.Equal(Appearance.MotionGrappled, read.Motion);
        Assert.True(read.MonkeyGrip);
        Assert.Equal(6, read.Type);
    }
}
