using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 147 and 148: the script functions about planes ask whatever plane system the world has.</summary>
public class PlaneApiTests
{
    sealed class Planes(World w) : IPlaneRules, IWorldSystem
    {
        public (Creature Leader, string Plane, GameObject? Entry, int Flags, float Radius)? Went;
        public GameObject? Door;
        public void Step(float dt) { }
        public string Of(Area area) => ForkPlaneRules.Bare.Of(area);
        public string HomeOf(Creature c) => ForkPlaneRules.Bare.HomeOf(c);
        public void SetHome(Creature c, string plane) => ForkPlaneRules.Bare.SetHome(c, plane);
        public bool IsExtraplanar(Creature c) => ForkPlaneRules.Bare.IsExtraplanar(c);
        public int? Trait(string plane, int trait) => plane == "fire" && trait == 3 ? 7 : null;
        public IReadOnlyList<GameObject> Entries(string plane) => plane == "fire" && Door != null ? [Door] : [];
        public int Travel(Creature leader, string plane, GameObject? entry, int flags, float radius)
        {
            if (plane != "fire") return ForkPlaneRules.NoSuchPlane;
            Went = (leader, plane, entry, flags, radius); _ = w; return ForkPlaneRules.Done;
        }
        public IReadOnlyList<PlaneDestination> Destinations(Creature c) => [new("fire", null, "City of Brass"), new("fire", Door, "The Door")];
    }

    static void Run(World w, uint self, string body)
    {
        string include = File.ReadAllText(Path.Combine(ForkApiTests.RootPath, "tools", "nwscript", "ow_inc.nss"));
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("#include \"ow_inc\"\nvoid main(){" + body + "}",
            "pl_probe", w.Scripts!.Definitions, name => name == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("pl_probe", new OpenWinter.Game.Scripting.NcsProgram("pl_probe", code!));
        w.Scripts.Run("pl_probe", self);
    }

    [DataFact]
    public void ScriptsAskThePlaneSystemAndFallBackToTheVariables()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var pc = s.Creature!; var area = pc.Area!;
        var m = w.Module.Locals;
        w.Systems.RemoveAll(x => x is IPlaneRules);   // the real one (ForkPlaneSystem) is made with the world; this asks the bare answers first
        const string ask = """
            object m = GetModule(); object a = GetArea(OBJECT_SELF);
            SetLocalString(m, "plane", OW_AreaPlane(OBJECT_SELF)); SetLocalString(m, "home", OW_HomePlane(OBJECT_SELF));
            SetLocalInt(m, "extra", OW_IsExtraplanar(OBJECT_SELF)); SetLocalInt(m, "trait", OW_PlaneTrait(a, 3, -9));
            SetLocalInt(m, "entries", OW_PlaneEntryCount("fire") + 100); SetLocalInt(m, "first", GetIsObjectValid(OW_PlaneEntry("fire", 0)) + 10);
            SetLocalInt(m, "go", OW_PlaneTravel(OBJECT_SELF, "fire", OBJECT_INVALID, OW_PLANE_WITH_PLAYERS, 6.0));
            SetLocalInt(m, "lines", OW_PlaneDestinationCount(OBJECT_SELF) + 100);
            SetLocalString(m, "pick", OW_PlaneDestination(OBJECT_SELF, 1) + "/" + OW_PlaneDestinationName() + "/" + IntToString(GetIsObjectValid(OW_PlaneDestinationEntry())));
            SetLocalString(m, "past", OW_PlaneDestination(OBJECT_SELF, 5) + "/" + OW_PlaneDestinationName());
            """;

        // No plane system: the variables answer, nothing has traits or entries and no one travels.
        Run(w, pc.Id, ask);
        Assert.Equal(("material", "material", 2, -9), (m.Strings["plane"], m.Strings["home"], m.Ints["extra"], m.Ints["trait"]));
        Assert.Equal((100, 10, ForkPlaneRules.NoSuchPlane, 100, "//0"), (m.Ints["entries"], m.Ints["first"], m.Ints["go"], m.Ints["lines"], m.Strings["pick"]));

        area.Locals.Strings[ForkPlaneRules.AreaVariable] = "Fire";
        var planes = new Planes(w) { Door = pc }; w.Systems.Add(planes);
        Run(w, pc.Id, ask);
        Assert.Equal(("fire", "material", 1, 7), (m.Strings["plane"], m.Strings["home"], m.Ints["extra"], m.Ints["trait"]));
        Assert.Equal((101, 11, 1, 102), (m.Ints["entries"], m.Ints["first"], m.Ints["go"], m.Ints["lines"]));
        Assert.Equal(("fire/The Door/1", "/"), (m.Strings["pick"], m.Strings["past"]));
        Assert.Equal((pc, "fire", null, ForkPlaneRules.WithPlayers, 6f), planes.Went!.Value);

        // A native of the plane isn't extraplanar there; the transitive planes make no one so.
        Run(w, pc.Id, "SetLocalInt(GetModule(), \"made\", OW_MakeHomePlane(OBJECT_SELF, \"Fire\")); SetLocalInt(GetModule(), \"extra\", OW_IsExtraplanar(OBJECT_SELF));");
        Assert.Equal((1, 2, "fire"), (m.Ints["made"], m.Ints["extra"], pc.Locals.Strings[ForkPlaneRules.HomeVariable]));
        area.Locals.Strings[ForkPlaneRules.AreaVariable] = "astral";
        Run(w, pc.Id, "SetLocalInt(GetModule(), \"extra\", OW_IsExtraplanar(OBJECT_SELF));");
        Assert.Equal(2, m.Ints["extra"]);
    }

    [DataFact]
    public void ScriptsReadWhatAClassAsksOfTheCreature()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var pc = s.Creature!; var m = w.Module.Locals;
        int shadowdancer = 27;
        var rows = OpenWinter.Game.Progression.ProgressionRules.Prerequisites(w, pc, shadowdancer);
        Assert.NotEmpty(rows);
        Run(w, pc.Id, "object m = GetModule(); SetLocalInt(m, \"n\", OW_ClassPrereqCount(OBJECT_SELF, 27)); SetLocalString(m, \"type\", OW_ClassPrereqField(OBJECT_SELF, 27, 0, \"type\")); SetLocalString(m, \"met\", OW_ClassPrereqField(OBJECT_SELF, 27, 0, \"MET\")); SetLocalString(m, \"past\", OW_ClassPrereqField(OBJECT_SELF, 27, 999, \"TYPE\") + OW_ClassPrereqField(OBJECT_SELF, 27, 0, \"nope\"));");
        Assert.Equal(rows.Count, m.Ints["n"]);
        Assert.Equal(rows[0].Type, m.Strings["type"]);
        Assert.Equal(rows[0].Met ? "1" : "0", m.Strings["met"]);
        Assert.Equal("", m.Strings["past"]);
    }

    [DataFact]
    public void ATravelThatWentRunsTheModulesArrivalScript()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var pc = s.Creature!; var m = w.Module.Locals;
        w.Systems.RemoveAll(x => x is IPlaneRules);
        w.Systems.Add(new Planes(w) { Door = pc });
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("void main(){object m=GetModule();SetLocalInt(m,\"arrived\",GetLocalInt(m,\"arrived\")+1);SetLocalString(m,\"where\",GetLocalString(OBJECT_SELF,\"OW_PLANE_ARRIVED\"));}",
            "pl_arrive", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("pl_arrive", new OpenWinter.Game.Scripting.NcsProgram("pl_arrive", code!));
        m.Strings[ForkPlaneRules.ArriveScript] = "pl_arrive";
        Run(w, pc.Id, "OW_PlaneTravel(OBJECT_SELF, \"astral\", OBJECT_INVALID, 0, 1.0);");   // no such plane: nothing runs
        Assert.False(m.Ints.ContainsKey("arrived"));
        Run(w, pc.Id, "OW_PlaneTravel(OBJECT_SELF, \"fire\", OBJECT_INVALID, 0, 1.0);");
        Assert.Equal((1, "fire"), (m.Ints["arrived"], m.Strings["where"]));
    }
}
