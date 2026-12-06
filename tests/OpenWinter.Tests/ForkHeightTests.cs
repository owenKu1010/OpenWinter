using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Society;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 146: raised and lowered ground feeds line of sight and cover.</summary>
public class ForkHeightTests
{
    static (World W, Area Area) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "height", Tag = "height", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        float s = 4 * Area.TileSize;
        area.Walkmesh.Add(new(0, 0, 0), new(s, 0, 0), new(s, s, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(s, s, 0), new(0, s, 0), 4, true);
        return (w, area);
    }

    static Creature Spawn(World w, Area area, float x, float y)
    {
        var c = new Creature();
        w.Register(c);
        w.AddToArea(c, area, new Vector3(x, y, 0), 0);
        return c;
    }

    [DataFact]
    public void PatchesAreKeptInTheAreaAndTheLastOneLaidWins()
    {
        var (w, a) = Make();
        Vector3 at = new(20, 20, 0);
        Assert.Equal(0f, ForkHeight.Offset(w, a, at));
        int hill = ForkHeight.Add(a, new Vector2(20, 20), 4f, 2f);
        Assert.Equal(1, hill);
        Assert.Equal(2f, ForkHeight.Offset(w, a, at));
        int trench = ForkHeight.Add(a, new Vector2(22, 22), new Vector2(18, 18), -1.5f);
        Assert.Equal(2, trench);
        Assert.Equal(-1.5f, ForkHeight.Offset(w, a, at));
        Assert.Equal(2f, ForkHeight.Offset(w, a, new(20, 23.5f, 0)));
        Assert.Equal(0, ForkHeight.Add(a, new Vector2(1, 1), 0f, 1f));
        Assert.Equal(0, ForkHeight.Add(a, new Vector2(1, 1), 2f, 0f));
        var copy = new Area();                                      // a save keeps the text alone
        copy.Locals.Strings[ForkHeight.PatchLocal] = a.Locals.Strings[ForkHeight.PatchLocal] + ";nonsense;9,c,x,1,1,1";
        Assert.Equal(2, ForkHeight.Patches(copy).Length);
        Assert.Equal(-1.5f, ForkHeight.Offset(w, copy, at));
        // a trigger marks it too, below a patch
        var t = new Trigger { Geometry = [new(1, 1, 0), new(5, 1, 0), new(5, 5, 0), new(1, 5, 0)] };
        t.Locals.Floats[ForkHeight.TriggerLocal] = 3f;
        a.Objects.Add(t);
        a.TriggerCache = null;
        Assert.Equal(3f, ForkHeight.Offset(w, a, new(3, 3, 0)));
        Assert.Equal(1, ForkHeight.Remove(a, trench));
        Assert.Equal(2f, ForkHeight.Offset(w, a, at));
        Assert.Equal(1, ForkHeight.Remove(a, 0));
        Assert.False(a.Locals.Strings.ContainsKey(ForkHeight.PatchLocal));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0f, ForkHeight.Offset(w, a, new(3, 3, 0)));
        Assert.Equal(1, ForkHeight.Add(a, new Vector2(20, 20), 4f, 2f));
        Assert.Equal(0f, ForkHeight.Offset(w, a, at));
    }

    [DataFact]
    public void AMoundAboveTheLineBlocksSightAndALowOneGivesCover()
    {
        var (w, a) = Make();
        var me = Spawn(w, a, 10, 20);
        var foe = Spawn(w, a, 30, 20);
        Assert.True(LineOfSight.Between(w, me, foe));
        Assert.Equal(ForkCover.Degree.None, ForkShooting.CoverOf(w, me, foe));

        int low = ForkHeight.Add(a, new Vector2(18, 15), new Vector2(22, 25), 1.0f);   // knee-high wall of earth: under the eyes
        Assert.True(LineOfSight.Between(w, me, foe));
        Assert.Equal(ForkCover.Degree.Cover, ForkShooting.CoverOf(w, me, foe));
        ForkHeight.Remove(a, low);

        ForkHeight.Add(a, new Vector2(18, 15), new Vector2(22, 25), 2.5f);             // taller than anyone's eyes
        Assert.False(LineOfSight.Between(w, me, foe));
        Assert.Equal(ForkCover.Degree.Total, ForkShooting.CoverOf(w, me, foe));
        Assert.True(LineOfSight.Between(w, me, Spawn(w, a, 10, 30)));                   // round it, nothing in the way

        // standing on the mound, the eyes are above it again
        var onTop = Spawn(w, a, 20, 20);
        Assert.True(LineOfSight.Between(w, onTop, foe));

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(LineOfSight.Between(w, me, foe));
    }

    [DataFact]
    public void ADugInTargetHasCoverFromSomeoneOnLevelGround()
    {
        var (w, a) = Make();
        var me = Spawn(w, a, 10, 20);
        var foe = Spawn(w, a, 30, 20);
        ForkHeight.Add(a, new Vector2(30, 20), 2f, -1.2f);
        Assert.Equal(ForkCover.Degree.Cover, ForkShooting.CoverOf(w, me, foe));
        Assert.Equal(ForkCover.Degree.None, ForkShooting.CoverOf(w, foe, me));          // shooting out of the pit is open
        var mate = Spawn(w, a, 30.5f, 20);
        Assert.Equal(ForkCover.Degree.None, ForkShooting.CoverOf(w, mate, foe));        // both in it
        ForkHeight.Remove(a, 0);
        ForkHeight.Add(a, new Vector2(30, 20), 2f, -0.3f);                              // a scrape is not a trench
        Assert.Equal(ForkCover.Degree.None, ForkShooting.CoverOf(w, me, foe));
    }
    [DataFact]
    public void GroundThatReallyMovedTheWalkmeshBlocksSightAndGivesCoverToo()
    {
        // Request 146 / ApiLevel 236: a mound or trench made with OW_RaiseGround (which lifts creatures' z) does what the marked ground does.
        var (w, a) = Make();
        var me = Spawn(w, a, 10, 20);
        var foe = Spawn(w, a, 30, 20);
        int low = ForkTerrain.RaiseGround(a, new Vector2(18, 15), new Vector2(22, 25), 1.0f);       // knee-high wall of earth
        Assert.True(LineOfSight.Between(w, me, foe));
        Assert.Equal(ForkCover.Degree.Cover, ForkShooting.CoverOf(w, me, foe));
        ForkTerrain.LevelGround(a, low);
        Assert.Equal(ForkCover.Degree.None, ForkShooting.CoverOf(w, me, foe));

        ForkTerrain.RaiseGround(a, new Vector2(18, 15), new Vector2(22, 25), 2.5f);                  // taller than anyone's eyes
        Assert.False(LineOfSight.Between(w, me, foe));
        Assert.Equal(ForkCover.Degree.Total, ForkShooting.CoverOf(w, me, foe));
        Assert.True(LineOfSight.Between(w, me, Spawn(w, a, 10, 30)));                                 // round it
        var onTop = Spawn(w, a, 20, 20);
        onTop.Position = new Vector3(20, 20, 2.5f);                                                    // standing on it: the ground put it there
        Assert.True(LineOfSight.Between(w, onTop, foe));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(LineOfSight.Between(w, me, foe));
    }

    [DataFact]
    public void ATargetInATrenchDugWithRaiseGroundHasCoverFromLevelGroundOnly()
    {
        var (w, a) = Make();
        var me = Spawn(w, a, 10, 20);
        var foe = Spawn(w, a, 30, 20);
        ForkTerrain.RaiseGround(a, new Vector2(30, 20), 2f, -1.2f);
        foe.Position = new Vector3(30, 20, -1.2f);                                                     // down in it
        Assert.Equal(ForkCover.Degree.Cover, ForkShooting.CoverOf(w, me, foe));
        Assert.Equal(ForkCover.Degree.None, ForkShooting.CoverOf(w, foe, me));
        var mate = Spawn(w, a, 30.5f, 20);
        mate.Position = new Vector3(30.5f, 20, -1.2f);
        Assert.Equal(ForkCover.Degree.None, ForkShooting.CoverOf(w, mate, foe));
        ForkTerrain.LevelGround(a, 0);
        foe.Position = new Vector3(30, 20, 0);
        Assert.Equal(ForkCover.Degree.None, ForkShooting.CoverOf(w, me, foe));
    }

    sealed class Notes : IWorldOutput
    {
        public readonly List<(string Kind, uint? To, string Json)> Sent = new();
        public void Speak(GameObject speaker, string text, int volume) { }
        public void PlayAnimation(GameObject o, int animation, float speed, float duration) { }
        public void SendMessage(Creature pc, string text) { }
        public void FloatingText(Creature over, string text, bool toFaction) { }
        public void Notify(string kind, GameObject? subject, object data, Creature? player = null) =>
            Sent.Add((kind, player?.Id, System.Text.Json.JsonSerializer.Serialize(data)));
    }

    [DataFact]
    public void TheGroundHeightsGoToTheClientOnArrivalAndWhenTheyChange()
    {
        var (w, a) = Make();
        var log = new Notes();
        w.Output = log;
        var pc = Spawn(w, a, 5, 5);
        ForkHeight.SendTo(w, pc, a);
        Assert.Empty(log.Sent);                                                   // nothing to draw, nothing sent
        ForkHeight.Announce(w, a);
        Assert.Equal("{\"patches\":[],\"triggers\":[],\"ground\":[]}", log.Sent[^1].Json);
        log.Sent.Clear();

        ForkHeight.Add(a, new Vector2(20, 20), 4f, 2f);
        ForkHeight.Announce(w, a);
        var (kind, to, json) = Assert.Single(log.Sent);
        Assert.Equal("ground-heights", kind);
        Assert.Null(to);
        Assert.Contains("\"patches\":[{\"id\":1,\"round\":true,\"x0\":20,\"y0\":20,\"x1\":4,\"y1\":0,\"rise\":2}]", json);

        var t = new Trigger { Geometry = [new(1, 1, 0), new(5, 1, 0), new(5, 5, 0)] };
        w.AddToArea(t, a, new Vector3(3, 3, 0), 0);
        a.TriggerCache = null;
        log.Sent.Clear();
        t.Locals.Floats[ForkHeight.TriggerLocal] = -1.5f;
        ForkHeight.LocalChanged(w, t, ForkHeight.TriggerLocal);                    // what SetLocalFloat does
        Assert.Contains("\"triggers\":[{\"id\":" + t.Id + ",\"rise\":-1.5,\"points\":[[1,1,0],[5,1,0],[5,5,0]]}]", Assert.Single(log.Sent).Json);
        ForkHeight.LocalChanged(w, t, "SOMETHING_ELSE");
        Assert.Single(log.Sent);

        log.Sent.Clear();
        ForkHeight.SendTo(w, pc, a);
        Assert.Equal(pc.Id, Assert.Single(log.Sent).To);                           // on arrival to that player alone

        ForkTerrain.RaiseGround(a, new Vector2(10, 10), 2f, 1f);                   // the walkmesh heights ride along
        log.Sent.Clear();
        ForkHeight.Announce(w, a);
        Assert.Contains("\"ground\":[{\"id\":1,\"round\":true,\"x0\":10,\"y0\":10,\"x1\":2,\"y1\":0,\"rise\":1}]", log.Sent[0].Json);

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;                              // classic: nothing at all
        log.Sent.Clear();
        ForkHeight.Announce(w, a);
        ForkHeight.SendTo(w, pc, a);
        Assert.Empty(log.Sent);
    }
}
