using System.Text.RegularExpressions;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Nwnx.Plugins;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>OpenWinter's own script interface: asking for it, its script include and its register (docs/FORK_API.md).</summary>
[Collection("Static rule toggles")]
public class ForkApiTests
{
    internal static string RootPath => Root();
    static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        return dir!.FullName;
    }

    static string Doc => File.ReadAllText(Path.Combine(Root(), "docs", "FORK_API.md"));

    /// <summary>The names in backticks under each heading of the register.</summary>
    static Dictionary<string, HashSet<string>> Register()
    {
        var map = new Dictionary<string, HashSet<string>>();
        foreach (var section in Regex.Split(Doc, "^## ", RegexOptions.Multiline).Skip(1))
        {
            var lines = section.Split('\n');
            string title = lines[0].Trim();
            if (title is not ("函数" or "变量：公开" or "变量：内部" or "资料表" or "保留")) continue;
            var names = map[title] = new();
            foreach (var line in lines.Skip(1))
            {
                // a row's notes may name something of another section: only the cell that registers counts
                string own = !line.StartsWith('|') ? line : line.Split('|')[title == "保留" ? 2 : 1];
                foreach (Match m in Regex.Matches(own, @"`(OpenWinter\.\w+|OW_\w+|fork_\w+)`")) names.Add(m.Groups[1].Value);
            }
        }
        Assert.Equal(5, map.Count);
        return map;
    }

    /// <summary>Every OW_* and fork_* name in the sources' string literals (a name built at run time counts up to its first hole).</summary>
    static Dictionary<string, string> NamesInSources()
    {
        var names = new Dictionary<string, string>();
        string src = Path.Combine(Root(), "src");
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            string path = Path.GetRelativePath(src, file).Replace('\\', '/');
            if (path.Contains("/obj/") || path.Contains("/bin/") || path.StartsWith("OpenWinter.Aurora/Shaders/")) continue;
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"""(OW_\w+|fork_\w+)")) names.TryAdd(m.Groups[1].Value, path);
        }
        return names;
    }

    [Fact]
    public void EveryVariableAndTableOfTheSourcesIsRegistered()
    {
        var known = Register().Values.SelectMany(s => s).ToHashSet();
        var sources = NamesInSources();
        Assert.Contains("OW_RULES_CLASSIC", sources.Keys);
        Assert.Contains("fork_metamagic", sources.Keys);
        var missing = sources.Where(n => !known.Contains(n.Key)).Select(n => $"{n.Key} ({n.Value})").Order().ToList();
        Assert.True(missing.Count == 0, "Add to docs/FORK_API.md: " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryFunctionIsRegisteredAndNamedSafely()
    {
        var register = Register();
        var known = register["函数"].Concat(register["保留"]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var functions = NwnxRegistry.Functions("OpenWinter").ToList();
        Assert.Contains("supports", functions);
        foreach (var f in functions)
        {
            Assert.True(known.Contains("OpenWinter." + f), "Add to docs/FORK_API.md: OpenWinter." + f);
            // an older engine would store SetX's value and answer GetX with it
            Assert.False(f.StartsWith("set") || f.StartsWith("get"), f);
        }
        foreach (var f in register["函数"])
            Assert.Contains(f["OpenWinter.".Length..].ToLowerInvariant(), functions);
    }

    [Fact]
    public void NoNameIsRegisteredTwice()
    {
        var twice = Register().SelectMany(s => s.Value).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key);
        Assert.Empty(twice);
    }

    [Fact]
    public void TheRegisterListsTheCurrentLevel() => Assert.Contains($"| {OpenWinterPlugin.ApiLevel} |", Doc);

    [Fact]
    public void EveryNameTheQuestionsAnswerIsInTheRegister()
    {
        string functions = Regex.Split(Doc, "^## ", RegexOptions.Multiline).Single(s => s.StartsWith("函数"));
        Assert.Contains("BaseWill", OpenWinterPlugin.CreatureInfoNames);
        foreach (var name in OpenWinterPlugin.CreatureInfoNames.Concat(OpenWinterPlugin.RuleNames).Concat(OpenWinterPlugin.CastInfoNames).Concat(OpenWinterPlugin.ItemSpellInfoNames))
            Assert.Matches($"(?<![A-Za-z]){name}(?![A-Za-z])", functions);
    }

    /// <summary>接口 304: ow_inc reads the wind a script set on an area.</summary>
    [DataFact]
    public void TheIncludeReadsAnAreasWind()
    {
        var w = Scripted(); using var _ = w.Resources;
        var area = new Game.Areas.Area();
        w.Register(area);
        w.Areas.Clear();
        w.Areas.Add(area);
        Run(w, """
            object o = GetModule();
            object a = GetFirstArea();
            vector v = OW_AreaWind(a);
            SetLocalFloat(o, "none", VectorMagnitude(v));
            SetAreaWind(a, Vector(2.0, 0.0, 0.0), 3.0, 0.0, 0.0);
            v = OW_AreaWind(a);
            SetLocalFloat(o, "x", v.x);
            SetLocalFloat(o, "y", v.y);
            """);
        Assert.Equal(0f, w.Module.Locals.Floats.GetValueOrDefault("none"));
        Assert.Equal(3f, w.Module.Locals.Floats["x"], 3);
        Assert.Equal(0f, w.Module.Locals.Floats.GetValueOrDefault("y"), 3);
    }

    /// <summary>需求 523: a curse-marked paralysis is still a paralysis, and counts as a curse to Remove Curse.</summary>
    [DataFact]
    public void ACurseMarkedParalysisIsBothAParalysisAndACurse()
    {
        var w = Scripted(); using var _ = w.Resources;
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.Register(c);
        w.Module.Locals.Objects["c"] = c.Id;
        Run(w, """
            object o = GetModule(); object c = GetLocalObject(o, "c");
            effect e = OW_EffectCurse(SupernaturalEffect(EffectParalyze()));
            SetLocalInt(o, "plainCurse", OW_GetIsCurseEffect(EffectParalyze()));
            SetLocalInt(o, "markedCurse", OW_GetIsCurseEffect(e));
            SetLocalInt(o, "ownCurse", OW_GetIsCurseEffect(EffectCurse()));
            SetLocalInt(o, "type", GetEffectType(e) == EFFECT_TYPE_PARALYZE);
            SetLocalInt(o, "sub", GetEffectSubType(e));
            ApplyEffectToObject(DURATION_TYPE_PERMANENT, e, c);
            effect f = GetFirstEffect(c);
            SetLocalString(o, "tag", GetEffectTag(f));
            SetLocalInt(o, "stored", GetEffectType(f) == EFFECT_TYPE_PARALYZE);
            """);
        var i = w.Module.Locals.Ints;
        Assert.Equal((0, 1, 1), (i["plainCurse"], i["markedCurse"], i["ownCurse"]));
        Assert.Equal(1, i["type"]);
        Assert.Equal(1, i["stored"]);
        Assert.Equal("OW_CURSE", w.Module.Locals.Strings["tag"]);
    }

    /// <summary>需求 537: OW_SizeChange pushes in the order the engine pops (creature, step, seconds, caster, level).</summary>
    [DataFact]
    public void TheIncludeChangesSizeForTheTargetFromACaster()
    {
        var w = Scripted(); using var _ = w.Resources;
        var c = new Creature { Size = 3, RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        var caster = new Creature { Size = 3, RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.Register(c);
        w.Register(caster);
        w.Module.Locals.Objects["c"] = c.Id;
        w.Module.Locals.Objects["k"] = caster.Id;
        Run(w, """
            object o = GetModule(); object c = GetLocalObject(o, "c"); object k = GetLocalObject(o, "k");
            SetLocalInt(o, "big", OW_SizeChange(c, 1, 60.0, k, 7));
            SetLocalInt(o, "size", GetCreatureSize(c));
            SetLocalInt(o, "back", OW_SizeChange(c, -1, 60.0));
            SetLocalInt(o, "none", OW_SizeChange(OBJECT_INVALID, 1, 60.0));
            """);
        var i = w.Module.Locals.Ints;
        Assert.Equal((OW_SIZE_DONE, 4, OW_SIZE_CANCELLED, OW_SIZE_NOT_APPLICABLE), (i["big"], i["size"], i["back"], i["none"]));
        Assert.Equal(3, c.Size);
    }

    /// <summary>Request 764: the include's two calls; with no AI DM there is no ruling to be had.</summary>
    [DataFact]
    public void TheIncludeAsksTheAiDmForARuling()
    {
        var w = Scripted(); using var _ = w.Resources;
        Run(w, """
            object o = GetModule();
            SetLocalInt(o, "ready", OW_AiDmReady());
            SetLocalInt(o, "ask", OW_AiDmAsk(OBJECT_INVALID, "Wish", "x", 17, ""));
            """);
        Assert.Equal(0, w.Module.Locals.Ints.GetValueOrDefault("ready"));
        Assert.Equal(3, w.Module.Locals.Ints["ask"]);
    }

    /// <summary>Request 766: the include's work calls, and the script told how the job ended.</summary>
    [DataFact]
    public void TheIncludeGivesALongJobAndTheScriptHearsOfIt()
    {
        var w = Scripted(); using var _ = w.Resources;
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.Register(c);
        w.Module.Locals.Objects["c"] = c.Id;
        var heard = NssCompiler.Compile("void main(){SetLocalInt(GetModule(),\"heard\",1+GetLocalInt(OBJECT_SELF,\"OW_WORK_RESULT\"));}", "ow_done", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(heard != null, error);
        w.Scripts.Register("ow_done", new NcsProgram("ow_done", heard!));
        Run(w, """
            object o = GetModule(); object c = GetLocalObject(o, "c");
            SetLocalInt(o, "begin", OW_WorkBegin(c, "x", 600.0, "ow_done"));
            SetLocalInt(o, "left", OW_WorkLeft(c));
            SetLocalInt(o, "skip", OW_WorkSkip(c, TRUE));
            SetLocalInt(o, "stop", OW_WorkStop(c));
            """);
        var i = w.Module.Locals.Ints;
        Assert.Equal((1, 600, 1, 0), (i["begin"], i["left"], i["skip"], i["stop"]));
        w.Step(0.1f);
        Assert.Equal(2, i["heard"]);
    }

    /// <summary>Request 768 (1): damage of the cast that took the points passes that much energy resistance, later damage too.</summary>
    [DataFact]
    public void ACastCarriesWhatItPassesOfEnergyResistance()
    {
        var w = Scripted(); using var _ = w.Resources;
        var caster = new Creature { RulesInitialised = true, CurrentHitPoints = 50, MaxHitPoints = 50 };
        var target = new Creature { RulesInitialised = true, CurrentHitPoints = 50, MaxHitPoints = 50 };
        w.Register(caster);
        w.Register(target);
        w.Module.Locals.Objects["t"] = target.Id;
        Run(w, """
            object t = GetLocalObject(GetModule(), "t");
            ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectDamageResistance(DAMAGE_TYPE_FIRE, 10), t);
            """);
        var spells = w.System<OpenWinter.Game.Spells.SpellSystem>();
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        int Hurt(int spell)
        {
            int before = target.CurrentHitPoints;
            var e = new Effect { Type = k.Damage, Creator = caster.Id, SpellId = spell };
            e.Ints[0] = 15;
            e.Ints[1] = OpenWinter.Game.Combat.CombatK.DamageFire;
            w.System<OpenWinter.Game.Rules.EffectSystem>().Apply(e, k.Instant, target, 0);
            return before - target.CurrentHitPoints;
        }
        Assert.Equal(5, Hurt(58));
        spells.PushContext(caster.Id, 58, false, ignoreResist: 10);
        Assert.Equal(15, Hurt(58));
        Assert.Equal(5, Hurt(59));
        Assert.Equal(0, spells.ResistPassing);
    }

    const int OW_SIZE_DONE = 1, OW_SIZE_NOT_APPLICABLE = 2, OW_SIZE_CANCELLED = 3;

    static World Scripted()
    {
        var world = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        world.Register(world.Module);
        world.EnableScripts();
        return world;
    }

    static void Run(World w, string body)
    {
        string include = File.ReadAllText(Path.Combine(Root(), "tools", "nwscript", "ow_inc.nss"));
        var code = NssCompiler.Compile("#include \"ow_inc\"\nvoid main(){" + body + "}", "ow_test", w.Scripts!.Definitions,
            n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("ow_test", new NcsProgram("ow_test", code!));
        w.Scripts.Run("ow_test", w.Module.Id);
    }

    [DataFact]
    public void TheIncludeAsksForTheLevelAndFunctions()
    {
        var w = Scripted(); using var _ = w.Resources;
        Run(w, """
            object o = GetModule();
            SetLocalInt(o, "level", OW_ApiLevel());
            SetLocalInt(o, "own", OW_Supports("hearsvoice"));
            SetLocalInt(o, "none", OW_Supports("NoSuchThing"));
            SetLocalInt(o, "empty", OW_Supports(""));
            SetLocalInt(o, "other", OW_Supports("NWNX_Creature.SetBaseAC"));
            SetLocalInt(o, "bare", OW_Supports("Creature.SetBaseAC"));
            SetLocalInt(o, "nofunc", OW_Supports("NWNX_Creature.NoSuchThing"));
            SetLocalInt(o, "placeholder", OW_Supports("NWNX_Player.GetTURD"));
            SetLocalInt(o, "service", OW_Supports("NWNX_Profiler.PushPerfScope"));
            SetLocalInt(o, "classic", OW_IsClassic() + 10);
            """);
        var ints = w.Module.Locals.Ints;
        Assert.Equal(OpenWinterPlugin.ApiLevel, ints["level"]);
        Assert.Equal(1, ints["own"]);
        Assert.Equal(2, ints["none"]);
        Assert.Equal(2, ints["empty"]);
        Assert.Equal(1, ints["other"]);
        Assert.Equal(1, ints["bare"]);
        Assert.Equal(2, ints["nofunc"]);
        Assert.Equal(2, ints["placeholder"]);
        Assert.Equal(2, ints["service"]);
        Assert.Equal(10, ints["classic"]);
        ints["OW_RULES_CLASSIC"] = 1;
        Run(w, "SetLocalInt(GetModule(), \"classic\", OW_IsClassic());");
        Assert.Equal(1, ints["classic"]);
    }

    [DataFact]
    public void TheIncludeCallsTheOldFunctionsWithTheirArgumentsInOrder()
    {
        var w = Scripted(); using var _ = w.Resources;
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.AddToArea(c, area, new(45, 15, 0), 0, exact: true, enterEvent: false);
        w.Module.Locals.Objects["c"] = c.Id;
        Run(w, """
            object o = GetModule(); object c = GetLocalObject(o, "c");
            SetLocalInt(o, "hears", OW_HearsVoice(c, c));
            SetLocalInt(o, "deaf", OW_HearsVoice(c, o));
            SetLocalFloat(o, "jump", OW_JumpArc(c, Location(GetArea(c), GetPosition(c) + Vector(0.0, 4.0, 0.0), 0.0)));
            SetLocalFloat(o, "refused", OW_JumpArc(o, GetLocation(c)) + 5.0);
            """);
        Assert.Equal(1, w.Module.Locals.Ints["hears"]);
        Assert.Equal(2, w.Module.Locals.Ints["deaf"]);
        Assert.InRange(w.Module.Locals.Floats["jump"], 0.5f, 1.2f);
        Assert.Equal(5f, w.Module.Locals.Floats["refused"]);
    }

    [DataFact]
    public void AnEngineWithoutAFunctionAnswersZero()
    {
        var w = Scripted(); using var _ = w.Resources;
        // what the include's functions do, under a name no engine has: the argument must not come back as the answer
        Run(w, """
            NWNXPushInt(7); NWNXPushInt(8);
            NWNXCall("NWNX_OpenWinter", "NotThere");
            SetLocalInt(GetModule(), "old", NWNXPopInt() + 10);
            """);
        Assert.Equal(10, w.Module.Locals.Ints["old"]);
    }

    [DataFact]
    public void CreatureInfoAnswersByName()
    {
        var w = Scripted(); using var _ = w.Resources;
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
        c.Classes.Add(new CreatureClass { Class = 4, Level = 4 });   // a fighter: 4 / 1 / 1
        c.Locals.Ints["OW_SPEED"] = 40;
        c.Locals.Ints["OW_SWIM"] = 25;
        c.Locals.Ints["OW_DARKVISION"] = 90;
        c.Locals.Ints["OW_CLIMB"] = 1;
        c.Locals.Ints["OW_NONLETHAL"] = 3;
        w.Register(c);
        w.Module.Locals.Objects["c"] = c.Id;
        const string ask = """
            object o = GetModule(); object c = GetLocalObject(o, "c");
            SetLocalInt(o, "fort", OW_CreatureInfo(c, "BaseFortitude", -9));
            SetLocalInt(o, "will", OW_CreatureInfo(c, "basewill", -9));
            SetLocalInt(o, "land", OW_CreatureInfo(c, "LandSpeed", -9));
            SetLocalInt(o, "swim", OW_CreatureInfo(c, "SwimSpeed", -9));
            SetLocalInt(o, "burrow", OW_CreatureInfo(c, "BurrowSpeed", -9));
            SetLocalInt(o, "dark", OW_CreatureInfo(c, "Darkvision", -9));
            SetLocalInt(o, "climb", OW_CreatureInfo(c, "SpiderClimb", -9));
            SetLocalInt(o, "under", OW_CreatureInfo(c, "Burrowing", -9));
            SetLocalInt(o, "fly", OW_CreatureInfo(c, "FlyHeight", -9));
            SetLocalInt(o, "hurt", OW_CreatureInfo(c, "Nonlethal", -9));
            SetLocalInt(o, "unknown", OW_CreatureInfo(c, "NoSuchName", -9));
            SetLocalInt(o, "module", OW_CreatureInfo(o, "BaseWill", -9));
            SetLocalInt(o, "invalid", OW_CreatureInfo(OBJECT_INVALID, "BaseWill", -9));
            """;
        Run(w, ask);
        var ints = w.Module.Locals.Ints;
        Assert.Equal((4, 1), (ints["fort"], ints["will"]));
        Assert.Equal((40, 25, 0, 90), (ints["land"], ints["swim"], ints["burrow"], ints["dark"]));
        Assert.Equal((1, 0, 0, 3), (ints["climb"], ints["under"], ints["fly"], ints["hurt"]));
        Assert.Equal((-9, -9, -9), (ints["unknown"], ints["module"], ints["invalid"]));
        ints["OW_RULES_CLASSIC"] = 1;
        Run(w, ask);
        Assert.Equal((30, -1), (ints["land"], ints["dark"]));
    }

    [DataFact]
    public void RuleAnswersByName()
    {
        var w = Scripted(); using var _ = w.Resources;
        bool turns = OpenWinter.Game.Combat.RulesToggles.PnpTurnRules;
        try
        {
            OpenWinter.Game.Combat.RulesToggles.PnpTurnRules = true;
            const string ask = """
                object o = GetModule();
                SetLocalInt(o, "classic", OW_Rule("Classic", -9));
                SetLocalInt(o, "turns", OW_Rule("turnactions", -9));
                SetLocalInt(o, "unknown", OW_Rule("NoSuchRule", -9));
                SetLocalInt(o, "r30", OW_Rule("Rules30", -9));
                SetLocalInt(o, "psi", OW_SystemOn("psionics"));
                SetLocalInt(o, "incarnum", OW_SystemOn("INCARNUM"));
                """;
            Run(w, ask);
            var ints = w.Module.Locals.Ints;
            Assert.Equal((0, 1, -9), (ints["classic"], ints["turns"], ints["unknown"]));
            Assert.Equal(0, ints["r30"]);                             // 3.5 unless asked
            Assert.Equal((1, 0), (ints["psi"], ints["incarnum"]));    // request 285: each system's default
            ints["OW_RULES_30"] = 1;
            Run(w, ask);
            Assert.Equal(1, ints["r30"]);
            OpenWinter.Game.Combat.RulesToggles.PnpTurnRules = false;
            ints["OW_RULES_CLASSIC"] = 1;
            Run(w, ask);
            Assert.Equal((1, 0), (ints["classic"], ints["turns"]));
            Assert.Equal(0, ints["r30"]);                             // the classic rules have no edition
            Assert.Equal(0, ints["psi"]);                             // and play PRC8's systems
        }
        finally { OpenWinter.Game.Combat.RulesToggles.PnpTurnRules = turns; }
    }
}
