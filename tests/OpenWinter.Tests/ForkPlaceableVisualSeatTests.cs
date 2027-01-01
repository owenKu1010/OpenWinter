using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.WorldObjects;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Request 394: a placeable's visual transforms in the area file (GIT) and per-axis scale, seats set by OW_SIT locals,
/// and a home owner's furniture adjustments. The module is built in a temporary folder, so these run without a game
/// installation (except the OW_ON_SIT event, which needs scripts).
/// </summary>
public class ForkPlaceableVisualSeatTests : IDisposable
{
    const string Start = "vs_start";
    const string HomeArea = ForkHomes.Blueprint;
    const string Chair = "ow_furn_chair";

    readonly string _root = Path.Combine(Path.GetTempPath(), "openwinter-visseat-" + Guid.NewGuid().ToString("N"));
    readonly List<World> _worlds = new();

    public void Dispose()
    {
        foreach (var w in _worlds) w.System<PersistenceSystem>().Dispose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    sealed class NullConnection : IConnection
    {
        public int Id => 1;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    static GffStruct Plc(string tag, float x, float y) => new GffStruct()
        .SetString("Tag", tag).SetString("TemplateResRef", "plc_" + tag).SetInt("Appearance", 0).SetInt("Useable", 1)
        .SetFloat("X", x).SetFloat("Y", y).SetFloat("Z", 0).SetFloat("Bearing", 0);

    static GffStruct StartGit() => new GffStruct().SetList("Placeable List", [
        Plc("moved", 4, 4).SetFloat("OwScale", 1.5f).SetFloat("OwScaleX", 2f).SetFloat("OwRotateX", 90f).SetFloat("OwRotateY", -30f)
            .SetFloat("OwTranslateZ", 0.25f).SetFloat("OwFuture", 7f),
        Plc("plain", 8, 8),
        // NWN:EE's own fields: the list of this build's modules, and the struct of older ones.
        Plc("ee", 12, 12).SetList("VisTransformList", [new GffStruct().SetInt("Scope", 0)
            .SetStruct("ScaleX", To(1.4f)).SetStruct("ScaleY", To(1.4f)).SetStruct("ScaleZ", To(1.4f))
            .SetStruct("RotateY", To(180)).SetStruct("TranslateZ", To(2.5f)).SetStruct("TranslateX", To(0)).SetStruct("AnimationSpeed", To(0.5f))]),
        Plc("older", 14, 14).SetStruct("VisualTransform", new GffStruct().SetFloat("ScaleX", 1.1f).SetFloat("ScaleY", -1).SetFloat("ScaleZ", 1)),
    ]);

    static GffStruct To(float value) => new GffStruct().SetInt("LerpType", 0).SetInt("TimerType", 0).SetFloat("ValueTo", value);

    static GffStruct AreaGff(string tag) => new GffStruct()
        .SetString("Tileset", "tde01").SetInt("Width", 2).SetInt("Height", 2)
        .SetString("Tag", tag).SetLocString("Name", new LocString(tag))
        .SetList("Tile_List", Enumerable.Range(0, 4).Select(_ => new GffStruct().SetInt("Tile_ID", 4)).ToList());

    static GffStruct Local(string name, string value) =>
        new GffStruct().SetString("Name", name).SetInt("Type", 3).SetString("Value", value);

    World NewWorld()
    {
        Directory.CreateDirectory(Path.Combine(_root, "modules"));
        string module = Path.Combine(_root, "modules", "visseat.mod");
        var info = new GffStruct()
            .SetLocString("Mod_Name", new LocString("VisSeat"))
            .SetResRef("Mod_Entry_Area", Start)
            .SetFloat("Mod_Entry_X", 6).SetFloat("Mod_Entry_Y", 6).SetFloat("Mod_Entry_Dir_X", 1)
            .SetList("Mod_Area_list", [new GffStruct().SetResRef("Area_Name", Start)]);
        var chairItem = new GffStruct()
            .SetString("TemplateResRef", Chair).SetString("Tag", ForkHomes.FurnishTag + "chair").SetInt("BaseItem", 0)
            .SetLocString("LocalizedName", new LocString("Oak Chair"))
            .SetList("VarTable", [Local(ForkHomes.FurniturePlace, Chair)]);
        var chairPlaceable = new GffStruct()
            .SetString("TemplateResRef", Chair).SetString("Tag", ForkHomes.FurnishTag + "chair").SetInt("Appearance", 0)
            .SetLocString("LocalizedName", new LocString("Oak Chair"));
        File.WriteAllBytes(module, Erf.Write([
            new ErfEntry("module", ResType.Ifo, Gff.Write(info, "IFO ")),
            new ErfEntry(Start, ResType.Are, Gff.Write(AreaGff(Start), "ARE ")),
            new ErfEntry(Start, ResType.Git, Gff.Write(StartGit(), "GIT ")),
            new ErfEntry(HomeArea, ResType.Are, Gff.Write(AreaGff(HomeArea), "ARE ")),
            new ErfEntry(HomeArea, ResType.Git, Gff.Write(new GffStruct(), "GIT ")),
            new ErfEntry(Chair, ResType.Uti, Gff.Write(chairItem, "UTI ")),
            new ErfEntry(Chair, ResType.Utp, Gff.Write(chairPlaceable, "UTP ")),
        ], "MOD "));
        var world = new World(ResMan.ForModule(new GamePaths(_root, _root), module));
        _worlds.Add(world);
        world.LoadModule();
        world.System<PersistenceSystem>().RootOverride = Path.Combine(_root, "writes");
        return world;
    }

    Creature Player(World world, string name, float x = 6, float y = 6)
    {
        var start = world.Areas.First(a => a.ResRef.Equals(Start, StringComparison.OrdinalIgnoreCase));
        var c = new Creature
        {
            Tag = name, Name = new LocString(name),
            Player = new PlayerSession { Connection = new NullConnection(), PlayerName = name },
        };
        world.AddToArea(c, start, new Vector3(x, y, 0), 0);
        return c;
    }

    static Placeable Find(Area area, string tag) => area.Objects.OfType<Placeable>().Single(p => p.Tag == tag);

    // ---- 1: the area file ----

    [Fact]
    public void TheAreaFileGivesAPlaceableItsVisualTransforms()
    {
        var world = NewWorld();
        var area = world.Areas.First(a => a.ResRef == Start);
        var p = Find(area, "moved");
        Assert.Equal(1.5f, ForkVisualGit.Get(p, 10));
        Assert.Equal(2f, ForkVisualGit.Get(p, ForkVisualGit.ScaleX));
        Assert.Equal(1f, ForkVisualGit.Get(p, ForkVisualGit.ScaleY));     // no field: the default
        Assert.Equal(90f, ForkVisualGit.Get(p, 21));
        Assert.Equal(-30f, ForkVisualGit.Get(p, 22));
        Assert.Equal(0.25f, ForkVisualGit.Get(p, 33));
        // What the script functions read is the same table.
        Assert.Equal(1.5f, p.VisualTransforms![(0, 10)].ValueAt(world.Time));
        // A placeable of a file without the fields has no transforms at all.
        Assert.Null(Find(area, "plain").VisualTransforms);
    }

    [Fact]
    public void AModuleMadeForTheOriginalGivesItsScaleTurnAndShift()
    {
        var world = NewWorld();
        var area = world.Areas.First(a => a.ResRef == Start);
        var p = Find(area, "ee");
        Assert.Equal(1.4f, ForkVisualGit.Get(p, 10));
        Assert.Equal(180f, ForkVisualGit.Get(p, 22));
        Assert.Equal(2.5f, ForkVisualGit.Get(p, 33));
        Assert.Equal(0.5f, ForkVisualGit.Get(p, 40));
        Assert.Equal(4, p.VisualTransforms!.Count);                       // a default is not a transform
        var older = Find(area, "older");
        Assert.Equal(1.1f, ForkVisualGit.Get(older, ForkVisualGit.ScaleX));
        Assert.Equal(-1f, ForkVisualGit.Get(older, ForkVisualGit.ScaleY));   // flipped: each axis has its own
        Assert.Equal(1f, ForkVisualGit.Get(older, 10));

        // Put back by a script: written as the default, so the module's value does not return on loading.
        ForkVisualGit.Set(world, p, 10, 1f);
        var s = ObjectSerializer.PlaceableGff(world, p);
        Assert.Equal(1f, s.GetFloat("OwScale", -1));
        var back = new Placeable();
        ForkVisualGit.Load(back, s);
        Assert.Equal(1f, ForkVisualGit.Get(back, 10));
        Assert.Equal(2.5f, ForkVisualGit.Get(back, 33));
    }

    [Fact]
    public void TheTransformsAreWrittenBackAndUnknownFieldsStay()
    {
        var world = NewWorld();
        var area = world.Areas.First(a => a.ResRef == Start);
        var p = Find(area, "moved");
        var s = ObjectSerializer.PlaceableGff(world, p);
        Assert.Equal(1.5f, s.GetFloat("OwScale"));
        Assert.Equal(2f, s.GetFloat("OwScaleX"));
        Assert.Equal(90f, s.GetFloat("OwRotateX"));
        Assert.Equal(0.25f, s.GetFloat("OwTranslateZ"));
        Assert.Equal(7f, s.GetFloat("OwFuture"));       // not ours to read: kept as it came
        Assert.False(s.Has("OwScaleY"));                 // a default that was not there is not added

        // A change is written; a channel back at its default is written as it, where the file had it.
        ForkVisualGit.Set(world, p, 22, 45f);
        ForkVisualGit.Set(world, p, 10, 1f);
        ForkVisualGit.Set(world, p, ForkVisualGit.ScaleZ, 0.5f);
        s = ObjectSerializer.PlaceableGff(world, p);
        Assert.Equal(45f, s.GetFloat("OwRotateY"));
        Assert.Equal(1f, s.GetFloat("OwScale"));
        Assert.Equal(0.5f, s.GetFloat("OwScaleZ"));
    }

    [Fact]
    public void APlaceableWithoutTransformsIsWrittenWithoutTheFields()
    {
        var world = NewWorld();
        var plain = Find(world.Areas.First(a => a.ResRef == Start), "plain");
        var s = ObjectSerializer.PlaceableGff(world, plain);
        foreach (var (_, field) in ForkVisualGit.Channels) Assert.False(s.Has(field), field);
    }

    [Fact]
    public void ThePerAxisScaleChannelsDefaultToOne()
    {
        Assert.Equal(1f, VisualTransform.Default(ForkVisualGit.ScaleX));
        Assert.Equal(1f, VisualTransform.Default(ForkVisualGit.ScaleY));
        Assert.Equal(1f, VisualTransform.Default(ForkVisualGit.ScaleZ));
        Assert.Equal(1f, VisualTransform.Default(10));
        Assert.Equal(0f, VisualTransform.Default(21));
    }

    // ---- 3: seats ----

    static Placeable SeatAt(World world, Area area, float x, float y, float facing, Action<Placeable>? locals = null)
    {
        var seat = new Placeable { Useable = true, Template = new GffStruct() };
        world.Register(seat);
        world.AddToArea(seat, area, new Vector3(x, y, 0), 0);
        seat.Facing = facing;
        locals?.Invoke(seat);
        return seat;
    }

    /// <summary>Runs the creature's action queue a step at a time (no scripts here, so no world step) until <paramref name="stop"/> or it is empty.</summary>
    static void RunActions(World world, Creature c, Func<bool> stop)
    {
        for (int i = 0; i < 60 && c.Actions.Count > 0 && !stop(); i++)
            if (c.Actions[0].Step(world, c, 0.1f) != ActionStatus.InProgress) c.Actions.RemoveAt(0);
    }

    [Fact]
    public void UsingAPlaceableWithOwSitSitsTheUserDownAndUsingAgainStandsUp()
    {
        var world = NewWorld();
        var pc = Player(world, "hero", 6, 6);
        var seat = SeatAt(world, pc.Area!, 6.5f, 6, 0, p => p.Locals.Ints[ForkSeats.SitLocal] = 1);

        Assert.True(DoorService.Use(world, seat, pc));
        RunActions(world, pc, () => pc.SittingOn == seat.Id);
        Assert.Equal(seat.Id, pc.SittingOn);
        Assert.Equal(pc.Id, seat.Sitter);
        Assert.Equal(seat.Position.X, pc.Position.X, 3);
        Assert.Equal(seat.FacingDegrees + 180, pc.FacingDegrees, 2);

        // Using it again stands the sitter up, back where it sat down from.
        Assert.True(DoorService.Use(world, seat, pc));
        Assert.Equal(GameObject.InvalidId, pc.SittingOn);
        Assert.Equal(GameObject.InvalidId, seat.Sitter);
    }

    [Fact]
    public void APlaceableWithoutOwSitIsNotSatOnByUsingIt()
    {
        var world = NewWorld();
        var pc = Player(world, "hero", 6, 6);
        var plain = SeatAt(world, pc.Area!, 6.5f, 6, 0);
        Assert.True(DoorService.Use(world, plain, pc));
        RunActions(world, pc, () => false);
        Assert.Equal(GameObject.InvalidId, pc.SittingOn);
        Assert.False(ForkSeats.HasData(plain));
        // And ActionSit on it keeps its old spot and facing.
        Assert.Equal(plain.Position, ForkSeats.SeatPoint(plain));
        Assert.Equal(plain.FacingDegrees + 180, ForkSeats.FaceOf(plain));
    }

    [Fact]
    public void TheSeatOffsetTurnsWithThePlaceableAndTheFacingAndAnimationAreSet()
    {
        var world = NewWorld();
        var pc = Player(world, "hero", 6, 6);
        var seat = SeatAt(world, pc.Area!, 6, 6.5f, MathF.PI / 2, p =>
        {
            p.Locals.Ints[ForkSeats.SitLocal] = 1;
            p.Locals.Floats[ForkSeats.XLocal] = 1f;
            p.Locals.Floats[ForkSeats.ZLocal] = 0.4f;
            p.Locals.Floats[ForkSeats.FaceLocal] = 90f;
            p.Locals.Strings[ForkSeats.AnimLocal] = "Lie";
        });
        // Local +X turned by the placeable's bearing (a quarter turn) is the area's +Y.
        var at = ForkSeats.SeatPoint(seat);
        Assert.Equal(seat.Position.X, at.X, 3);
        Assert.Equal(seat.Position.Y + 1f, at.Y, 3);
        Assert.Equal(0.4f, at.Z, 3);

        pc.SatFrom = null;
        Assert.True(DoorService.Sit(world, pc, seat));
        Assert.Equal(at.Y, pc.Position.Y, 3);
        Assert.Equal(seat.FacingDegrees + 90, pc.FacingDegrees, 2);
        Assert.Equal(ForkSeats.Kind.Lie, ForkSeats.KindOf(seat));
        Assert.Equal(17, ForkSeats.AnimationOf(ForkSeats.Kind.Lie));
        Assert.Equal(7, ForkSeats.AnimationOf(ForkSeats.Kind.Ground));
        Assert.Equal(6, ForkSeats.AnimationOf(ForkSeats.Kind.Chair));

        // Standing up from a bed with no remembered spot lands a metre to the side, off the bed.
        pc.SatFrom = null;
        DoorService.StandUp(world, pc);
        Assert.Equal(1f, Vector2.Distance(new(at.X, at.Y), new(pc.Position.X, pc.Position.Y)), 2);
    }

    [Fact]
    public void AGroundSeatStandsUpAheadAndTwoSittersDoNotShareASeat()
    {
        var world = NewWorld();
        var pc = Player(world, "hero", 6, 6);
        var other = Player(world, "friend", 6.2f, 6);
        var seat = SeatAt(world, pc.Area!, 6.5f, 6, 0, p =>
        {
            p.Locals.Ints[ForkSeats.SitLocal] = 1;
            p.Locals.Strings[ForkSeats.AnimLocal] = "ground";
        });
        Assert.True(DoorService.Sit(world, pc, seat));
        Assert.False(DoorService.Sit(world, other, seat));
        ForkSeats.Use(world, seat, other);                       // taken: nothing is queued
        Assert.DoesNotContain(other.Actions, a => a is SitAction);
        pc.SatFrom = null;
        pc.Facing = 0;
        DoorService.StandUp(world, pc);
        Assert.Equal(seat.Position.X + 0.6f, pc.Position.X, 3);
    }

    [DataFact]
    public void TheSitEventRunsOnThePlaceableWithTheSitter()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        w.EnableScripts();
        var area = new Area { ResRef = "sitev", Width = 2, Height = 2 };
        w.Register(area);
        w.Areas.Add(area);
        const string Body = "void main() { object m = GetModule(); NWNXCall(\"NWNX_Events\", \"GetCurrentEvent\"); string e = NWNXPopString();"
            + " NWNXPushString(\"STATE\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); string st = NWNXPopString();"
            + " NWNXPushString(\"SITTER\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); string who = NWNXPopString();"
            + " SetLocalString(m, \"log\", GetLocalString(m, \"log\") + e + \":\" + st + \":\" + who + \":\" + ObjectToString(OBJECT_SELF) + \";\"); }";
        var code = NssCompiler.Compile(Body, "sit_log", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("sit_log", new NcsProgram("sit_log", code!));
        var reg = w.System<NwnxRegistry>();
        reg.Stack.Push(NwnxValue.String("sit_log"));
        reg.Stack.Push(NwnxValue.String("OW_ON_SIT"));
        Assert.True(reg.Call("Events", "SubscribeEvent"));

        var sitter = w.Creatures.FromTemplate(new GffStruct());
        w.Register(sitter);
        w.AddToArea(sitter, area, new Vector3(5, 4, 0), 0);
        var seat = new Placeable { Template = new GffStruct() };
        w.Register(seat);
        w.AddToArea(seat, area, new Vector3(5, 5, 0), 0);

        Assert.True(DoorService.Sit(w, sitter, seat));
        DoorService.StandUp(w, sitter);
        string log = w.Module.Locals.Strings["log"];
        string me = ObjectToHex(sitter), at = ObjectToHex(seat);
        Assert.Contains($"OW_ON_SIT:1:{me}:{at};", log);
        Assert.Contains($"OW_ON_SIT:2:{me}:{at};", log);
    }

    [DataFact]
    public void SittingFollowsThePlaceablesPwkUsePointAndRespectsOwSitFace()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        var area = new Area { ResRef = "sitface", Width = 2, Height = 2 };
        w.Register(area);
        w.Areas.Add(area);

        void AssertSitFacing(int appearance, float chairFacingDeg, float expectedDeg, Action<Placeable>? setup = null)
        {
            var seat = new Placeable { Appearance = appearance, Useable = true, Template = new GffStruct() };
            w.Register(seat);
            w.AddToArea(seat, area, new Vector3(10, 10, 0), 0);
            seat.FacingDegrees = chairFacingDeg;
            setup?.Invoke(seat);

            var sitter = w.Creatures.FromTemplate(new GffStruct());
            w.Register(sitter);
            w.AddToArea(sitter, area, new Vector3(10, 9, 0), 0);

            Assert.True(DoorService.Sit(w, sitter, seat));
            float diff = MathF.Abs(((sitter.FacingDegrees - expectedDeg + 180f) % 360f + 360f) % 360f - 180f);
            Assert.True(diff < 1f, $"appearance={appearance} chair={chairFacingDeg} expected={expectedDeg} got={sitter.FacingDegrees}");
        }

        // Regular chair (use01 at -Y): opposite the chair's facing.
        AssertSitFacing(179, 0f, 180f);
        // Chair2 (PLC_X0_CH2, use01 at +Y, e.g. Hilltop council hall): same as the chair's facing.
        AssertSitFacing(314, 0f, 0f);
        AssertSitFacing(314, 67.5f, 67.5f);
        AssertSitFacing(314, 281.3f, 281.3f);
        // ThroneWood (slightly off-axis use01): matches nwserver measurement (183°).
        AssertSitFacing(313, 0f, 183f);
        // Multi-use models: closest to origin; exact ties pick the last in file order (matching nwserver).
        AssertSitFacing(287, 0f, 178f); // BenchLarge: use02 closer (-0.022, -0.639), nwserver measured 178°
        AssertSitFacing(372, 0f, 0f);   // DwarfTable: tie 1.5 m, use02 is +Y
        AssertSitFacing(398, 0f, 180f); // TableSea: tie 1.0 m, use02 is -Y
        // OW_SIT_FACE overrides the PWK use point direction.
        AssertSitFacing(314, 90f, 180f, p => p.Locals.Floats[ForkSeats.FaceLocal] = 90f);
    }


    static string ObjectToHex(GameObject o) => o.Id.ToString("x");

    // ---- 4: furniture at home ----

    Creature Furnished(World world, out Area home, out Placeable chair)
    {
        var pc = Player(world, "hero");
        home = ForkHomes.Enter(world, pc)!;
        var item = world.Items.FromBlueprint(Chair)!;
        world.Register(item);
        Assert.True(ObjectSerializer.GiveItem(world, pc, item));
        world.Jump(pc, new Location(home.Id, new Vector3(7, 5, 0), 0));
        Assert.True(ForkHomes.Furnish(world, pc, item));
        chair = home.Objects.OfType<Placeable>().Single(p => ForkHomes.IsFurniture(p));
        return pc;
    }

    [Fact]
    public void TheOwnerTurnsScalesAndNudgesTheirFurnitureAndItComesBackWithTheHome()
    {
        var world = NewWorld();
        var pc = Furnished(world, out var home, out var chair);
        var start = chair.Position;

        var piece = ForkHomeFurniture.Piece(world, pc, chair.Id, out var why);
        Assert.Same(chair, piece);
        ForkHomeFurniture.Apply(world, chair, new ForkHomeFurniture.Change
        {
            RotateX = 190f, RotateY = 30f, RotateZ = 90f, Scale = 1.25f, ScaleX = 2f, ScaleZ = 99f,
            MoveX = 1f, MoveY = -0.5f, MoveZ = 0.1f,
        });
        Assert.Equal(-170f, ForkVisualGit.Get(chair, 21));                           // wrapped into -180..180
        Assert.Equal(30f, ForkVisualGit.Get(chair, 22));
        Assert.Equal(90f, chair.FacingDegrees, 2);
        Assert.Equal(1.25f, ForkVisualGit.Get(chair, 10));
        Assert.Equal(2f, ForkVisualGit.Get(chair, ForkVisualGit.ScaleX));
        Assert.Equal(ForkHomeFurniture.ScaleMax, ForkVisualGit.Get(chair, ForkVisualGit.ScaleZ));   // clamped
        Assert.Equal(start.X + 1f, chair.Position.X, 3);
        Assert.Equal(start.Y - 0.5f, chair.Position.Y, 3);
        Assert.Equal(0.1f, ForkVisualGit.Get(chair, 33), 3);

        ForkHomes.Save(world, pc, home);
        world.ToLimbo(pc);
        AreaInstancing.Destroy(world, home);
        var again = ForkHomes.Enter(world, pc)!;
        var back = again.Objects.OfType<Placeable>().Single(p => ForkHomes.IsFurniture(p));
        Assert.Equal(-170f, ForkVisualGit.Get(back, 21));
        Assert.Equal(1.25f, ForkVisualGit.Get(back, 10));
        Assert.Equal(2f, ForkVisualGit.Get(back, ForkVisualGit.ScaleX));
        Assert.Equal(0.1f, ForkVisualGit.Get(back, 33), 3);
        Assert.Equal(chair.Position.X, back.Position.X, 2);
        Assert.Equal(90f, back.FacingDegrees, 1);
    }

    [Fact]
    public void FurnitureNeverLeavesTheAreaAndAResetBringsTheLookBack()
    {
        var world = NewWorld();
        var pc = Furnished(world, out var home, out var chair);
        for (int i = 0; i < 30; i++)
            ForkHomeFurniture.Apply(world, chair, new ForkHomeFurniture.Change { MoveX = 100f, MoveY = -100f });
        Assert.True(chair.Position.X <= home.Width * 10f - ForkHomeFurniture.EdgeMargin + 1e-3f, $"x={chair.Position.X}");
        Assert.True(chair.Position.X >= ForkHomeFurniture.EdgeMargin - 1e-3f);
        Assert.True(chair.Position.Y >= ForkHomeFurniture.EdgeMargin - 1e-3f, $"y={chair.Position.Y}");
        for (int i = 0; i < 10; i++) ForkHomeFurniture.Apply(world, chair, new ForkHomeFurniture.Change { MoveZ = 5f });
        Assert.Equal(ForkHomeFurniture.MaxLift, ForkVisualGit.Get(chair, 33));

        ForkHomeFurniture.Apply(world, chair, new ForkHomeFurniture.Change { Scale = 2f, RotateX = 45f });
        ForkHomeFurniture.Apply(world, chair, new ForkHomeFurniture.Change { Reset = true });
        Assert.Equal(1f, ForkVisualGit.Get(chair, 10));
        Assert.Equal(0f, ForkVisualGit.Get(chair, 21));
        Assert.Equal(0f, ForkVisualGit.Get(chair, 33));
    }

    [Fact]
    public void OnlyTheOwnerInTheirOwnHomeAndOnlyFurnitureCanBeAdjusted()
    {
        var world = NewWorld();
        var pc = Furnished(world, out var home, out var chair);
        // A guest in the home.
        var guest = Player(world, "guest");
        world.Jump(guest, new Location(home.Id, new Vector3(5, 5, 0), 0));
        Assert.Null(ForkHomeFurniture.Piece(world, guest, chair.Id, out var why));
        Assert.Equal("not-home", why);
        // The owner, outside the home, and a placeable that is not furniture.
        var other = Find(world.Areas.First(a => a.ResRef == Start), "plain");
        Assert.Null(ForkHomeFurniture.Piece(world, pc, other.Id, out why));
        Assert.Equal("not-furniture", why);
        var fixture = new Placeable { Template = new GffStruct() };
        world.Register(fixture);
        world.AddToArea(fixture, home, new Vector3(4, 4, 0), 0);
        Assert.Null(ForkHomeFurniture.Piece(world, pc, fixture.Id, out why));
        Assert.Equal("not-furniture", why);
        world.Jump(pc, new Location(world.Areas.First(a => a.ResRef == Start).Id, new Vector3(6, 6, 0), 0));
        Assert.Null(ForkHomeFurniture.Piece(world, pc, chair.Id, out why));
        Assert.Equal("not-home", why);
    }

    [Fact]
    public void TheClientRequestsAdjustThePieceAndStrangersChangeNothing()
    {
        var world = NewWorld();
        var pc = Furnished(world, out var home, out var chair);
        Assert.Contains("home-furniture-adjust", ClientRequests.Kinds);
        Assert.Contains("home-furniture-select", ClientRequests.Kinds);
        Assert.Contains("home-furniture-list", ClientRequests.Kinds);
        Assert.Contains("home-furniture-confirm", ClientRequests.Kinds);

        Assert.True(ClientRequests.Handle(world, pc, "home-furniture-adjust",
            $"{{\"object\":{chair.Id},\"scale\":1.5,\"rotateX\":20,\"moveX\":0.25,\"reset\":false}}"));
        Assert.Equal(1.5f, ForkVisualGit.Get(chair, 10));
        Assert.Equal(20f, ForkVisualGit.Get(chair, 21));
        Assert.True(ClientRequests.Handle(world, pc, "home-furniture-confirm", "{}"));

        var guest = Player(world, "guest");
        world.Jump(guest, new Location(home.Id, new Vector3(5, 5, 0), 0));
        ClientRequests.Handle(world, guest, "home-furniture-adjust", $"{{\"object\":{chair.Id},\"scale\":3}}");
        Assert.Equal(1.5f, ForkVisualGit.Get(chair, 10));
    }
}
