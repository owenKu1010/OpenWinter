using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// F8 (2026-12-06): PRC8's module switches set in the options. The host's values are written to the module as it loads;
/// the module's own file and OW_PRCSWITCH_KEEP_ win; the host's value stands over fork_prcsw_pnp's book value; a value
/// taken off goes back to its default; PRC's epic spell defaults don't overwrite a chosen one.
/// </summary>
public class PrcSwitchChoiceTests
{
    static World Load(string root, string name, Dictionary<string, int> choices, params (string Name, object Value)[] moduleVars)
    {
        var ifo = new GffStruct().SetLocString("Mod_Name", new LocString(name)).SetResRef("Mod_Entry_Area", "a").SetList("Mod_Area_list", []);
        if (moduleVars.Length > 0)
            ifo.SetList("VarTable", moduleVars.Select(v => v.Value is string s
                ? new GffStruct().SetString("Name", v.Name).SetDWord("Type", 3u).SetString("Value", s)
                : new GffStruct().SetString("Name", v.Name).SetDWord("Type", 1u).SetInt("Value", (int)v.Value)).ToList());
        var path = Path.Combine(root, "modules", name + ".mod");
        File.WriteAllBytes(path, Erf.Write([new ErfEntry("module", ResType.Ifo, Gff.Write(ifo, "IFO "))], "MOD "));
        var world = new World(ResMan.ForModule(new GamePaths(TestData.Paths.GameRoot, root), path));
        foreach (var (k, v) in choices) world.PrcSwitchChoices[k] = v;
        world.LoadModule();
        return world;
    }

    static void InTemp(Action<string> test)
    {
        var root = Path.Combine(Path.GetTempPath(), "openwinter-prcsw-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "modules"));
        try { test(root); } finally { Directory.Delete(root, recursive: true); }
    }

    [DataFact]
    public void TheHostsValuesAreWrittenAndTheModulesOwnWin()
    {
        InTemp(root =>
        {
            var w = Load(root, "m", new() { ["PRC_PNP_TRUESEEING"] = 1, ["PRC_MULTISUMMON"] = 1, ["PRC_TIMESTOP_LOCAL"] = 1, ["PRC_SLEEP_NO_HD_CAP"] = 1 },
                ("PRC_TIMESTOP_LOCAL", 2), (ForkPrcSwitches.KeepPrefix + "PRC_SLEEP_NO_HD_CAP", 1));
            var i = w.Module.Locals.Ints;
            Assert.Equal(1, i["PRC_PNP_TRUESEEING"]);
            Assert.Equal(1, i["PRC_MULTISUMMON"]);
            Assert.Equal(2, i["PRC_TIMESTOP_LOCAL"]);                    // the module's file set it
            Assert.False(i.ContainsKey("PRC_SLEEP_NO_HD_CAP"));          // the module keeps its own (none)
            Assert.True(w.PrcSwitchFixedByModule("PRC_TIMESTOP_LOCAL"));
            Assert.True(w.PrcSwitchByHost("PRC_MULTISUMMON"));
            Assert.False(w.PrcSwitchByHost("PRC_TIMESTOP_LOCAL"));
            Assert.Equal("PRC_TIMESTOP_LOCAL", w.Module.Locals.Strings[World.PrcSwitchFixedVariable]);

            // taken off during the game: back to the default; the module's own stays
            w.ChoosePrcSwitches(new Dictionary<string, int> { ["PRC_PNP_TRUESEEING"] = 1 });
            Assert.False(i.ContainsKey("PRC_MULTISUMMON"));
            Assert.Equal(1, i["PRC_PNP_TRUESEEING"]);
            Assert.Equal(2, i["PRC_TIMESTOP_LOCAL"]);
            w.Resources.Dispose();
        });
    }

    [DataFact]
    public void ASavedGameKnowsWhatTheModuleHadSet()
    {
        InTemp(root =>
        {
            // as a saved game has it: the host had written PRC_MULTISUMMON, a script PRC_PNP_TRUESEEING, the module's file nothing
            var w = Load(root, "save", new() { ["PRC_PNP_TRUESEEING"] = 0 + 1 },
                ("PRC_MULTISUMMON", 1), ("PRC_PNP_TRUESEEING", 0 + 1), (World.PrcSwitchHostVariable, "PRC_MULTISUMMON"), (World.PrcSwitchFixedVariable, ""));
            Assert.False(w.PrcSwitchFixedByModule("PRC_PNP_TRUESEEING"));    // not fixed: the marker says the module set nothing
            Assert.False(w.Module.Locals.Ints.ContainsKey("PRC_MULTISUMMON")); // no longer chosen: its default (0)
            Assert.True(w.PrcSwitchByHost("PRC_PNP_TRUESEEING"));
            w.Resources.Dispose();
        });
    }

    [DataFact]
    public void AChosenEpicSwitchIsNotOverwrittenByPrcsLoadDefaults()
    {
        InTemp(root =>
        {
            var w = Load(root, "epic", new() { ["PRC_EPIC_XP_COSTS"] = 0, ["PRC_EPIC_GOLD_MULTIPLIER"] = 500 });
            var i = w.Module.Locals.Ints;
            Assert.Equal(1, i[PrcSwitchCatalog.EpicIgnoreDefaults]);   // DoEpicSpellDefaults won't run
            Assert.False(i.ContainsKey("PRC_EPIC_XP_COSTS"));          // the host's 0
            Assert.Equal(500, i["PRC_EPIC_GOLD_MULTIPLIER"]);
            Assert.Equal(25, i["PRC_EPIC_XP_FRACTION"]);               // the others at PRC's own defaults
            Assert.Equal(1, i["PRC_EPIC_BACKLASH_DAMAGE"]);
            w.ChoosePrcSwitches(new Dictionary<string, int>());
            Assert.False(i.ContainsKey(PrcSwitchCatalog.EpicIgnoreDefaults));
            Assert.Equal(1, i["PRC_EPIC_XP_COSTS"]);                   // back to PRC's default
            Assert.Equal(9000, i["PRC_EPIC_GOLD_MULTIPLIER"]);
            w.Resources.Dispose();
        });
    }

    [DataFact]
    public void TheHostsValueStandsOverTheBooksAndScriptsReadIt()
    {
        using var f = new ModuleTransitionTests.Fixture(); f.Join("Alice");
        var w = f.Server.World;
        var source = new MemorySource(ForkPrcSwitches.Table);
        source.Set(ResKey.Of(ForkPrcSwitches.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Switch PnP Rules30\r\n0 PRC_BIOWARE_HEAL 0 ****\r\n1 PRC_PNP_MINDBLANK 1 ****\r\n"));
        w.Resources.AddFirst(source);
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("void main(){object m=GetModule();"
            + "SetLocalInt(m,\"a\",GetLocalInt(m,\"PRC_BIOWARE_HEAL\")+10); SetLocalInt(m,\"b\",GetLocalInt(m,\"PRC_PNP_MINDBLANK\")+10);}",
            "sw_host", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("sw_host", new OpenWinter.Game.Scripting.NcsProgram("sw_host", code!));
        (int, int) Read() { w.Scripts.Run("sw_host", w.Module.Id); var i = w.Module.Locals.Ints; return (i["a"] - 10, i["b"] - 10); }
        Assert.Equal((0, 1), Read());                                      // the book's values
        w.ChoosePrcSwitches(new Dictionary<string, int> { ["PRC_BIOWARE_HEAL"] = 1 });
        Assert.Equal((1, 1), Read());                                      // the host's stands over the book's
        w.ChoosePrcSwitches(new Dictionary<string, int>());
        Assert.Equal((0, 1), Read());
    }

    [DataFact]
    public void TheNextModuleOfACampaignGetsTheHostsValues()
    {
        using var f = new ModuleTransitionTests.Fixture();
        f.Join("Host");
        f.Server.World.ChoosePrcSwitches(new Dictionary<string, int> { ["PRC_MULTISUMMON"] = 1 });
        f.Request("destination"); f.Server.Tick(.01f);
        Assert.Equal(1, f.Server.World.Module.Locals.Ints.GetValueOrDefault("PRC_MULTISUMMON"));
    }

    [Fact]
    public void TheCatalogNamesEverySwitchOnceAndShownOnesHaveText()
    {
        Assert.Equal(PrcSwitchCatalog.All.Count, PrcSwitchCatalog.All.Select(e => e.Name).Distinct().Count());
        foreach (var e in PrcSwitchCatalog.All.Where(e => e.Shown))
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Title), e.Name);
            Assert.False(string.IsNullOrWhiteSpace(e.Text), e.Name);
            Assert.InRange(e.Default, e.Min, e.Max);
            Assert.Contains(e.Group, PrcSwitchCatalog.Groups);
        }
        foreach (var e in PrcSwitchCatalog.All.Where(e => !e.Shown)) Assert.False(string.IsNullOrWhiteSpace(e.Why), e.Name);
        // the switches the engine's own systems replaced are never offered
        foreach (var name in new[] { "PRC_PNP_RACIAL_SPEED", "PRC_PNP_ARMOR_SPEED", "PRC_XP_USE_SIMPLE_RACIAL_HD", "PRC_POWER_ATTACK" })
            Assert.False(PrcSwitchCatalog.Find(name)!.Shown, name);
        Assert.Equal(new Dictionary<string, int> { ["PRC_MULTISUMMON"] = 1 }, PrcSwitchCatalog.Parse("PRC_MULTISUMMON=1;PRC_POWER_ATTACK=1;NOPE=3;PRC_PNP_TRUESEEING=0"));
        // the book's value: the tabletop rules start there, and a choice of the old default against it is kept
        var summon = PrcSwitchCatalog.Find("PRC_MULTISUMMON")!;
        Assert.Equal((1, 0), (summon.Start(tabletop: true), summon.Start(tabletop: false)));
        Assert.Equal(new Dictionary<string, int> { ["PRC_MULTISUMMON"] = 0 }, PrcSwitchCatalog.Parse("PRC_MULTISUMMON=0"));
        // numbers read as what they are
        var xp = PrcSwitchCatalog.Find("PRC_XP_SLIDER_x100")!;
        Assert.Equal(("Default (×1)", "×1.5"), (xp.Show(0), xp.Show(150)));
        Assert.Equal("None", PrcSwitchCatalog.Find("PRC_SOUL_EATER_MAX_SLAVES")!.Show(-1));
        Assert.Equal("Every 16 hours", PrcSwitchCatalog.Find("PRC_PNP_REST_LIMIT")!.Values!.Single(v => v.Value == -2).Name);
        // a builder's NPC value is not a setting
        Assert.False(PrcSwitchCatalog.Find("PRC_NPC_XP")!.Shown);
        // every shown heading is one the options page has, and the sub-rules page's headings come first
        Assert.Equal(["Characters and growth", "Combat", "Magic", "Movement", "Senses and surroundings", "Survival and time", "Planes", "Item creation"], PrcSwitchCatalog.Groups.Take(8));
    }
}

/// <summary>F8 (2026-12-06): forced racial Hit Dice (Monster Manual, "Monsters as Races").</summary>
public class ForcedRacialHitDiceTests
{
    const int Fighter = 4, Aberration = 11;

    static void Ecl(World w, int race, int cls, int dice)
    {
        var s = new MemorySource("ecl");
        s.Set(ResKey.Of("ecl", ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n   Name LA RaceClassName RaceClass RaceHD\r\n{race} Test 2 Aberration {cls} {dice}\r\n"));
        w.Resources.AddFirst(s);
        w.Resources.ClearCaches();
    }

    static bool Blocks(World w, Creature c, int cls, string code) => ProgressionRules.Prerequisites(w, c, cls).Any(p => p.Type == code && p.Blocks);
    static bool Open(World w, Creature c, int cls) => !ProgressionRules.Prerequisites(w, c, cls).Any(p => p.Blocks);

    [DataFact]
    public void TheRacesHitDiceComeFirstAndTheirExperienceIsGiven()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Host");
        var w = f.Server.World;
        var pc = session.Creature!;
        Ecl(w, pc.Race, Aberration, 3);
        Assert.False(w.RacialHitDiceForced);
        Assert.Null(ForkRacialHitDice.Refusal(w, pc, Fighter));        // off: nothing changes
        w.ChooseRacialHitDice(1);
        Assert.True(w.RacialHitDiceForced);
        int had = CreatureRules.ClassLevel(pc, Aberration);
        Assert.Equal((Aberration, 3 - had), ForkRacialHitDice.Owed(w, pc));
        Assert.True(Blocks(w, pc, Fighter, "RACIALHD"));               // another class waits
        Assert.False(Blocks(w, pc, Aberration, "PLAYERCLASS"));        // the racial class is open, though no player class
        Assert.Empty(ProgressionRules.Prerequisites(w, pc, Aberration).Where(p => p.Blocks).Select(p => p.Type + ":" + p.Row));
        // the experience for them all, once
        int level = pc.TotalLevel;
        ForkRacialHitDice.Grant(w, pc);
        Assert.Equal(CreatureRules.XPForLevel(w, level + 3 - had), pc.Experience);
        CreatureRules.SetXP(w, pc, 0);
        ForkRacialHitDice.Grant(w, pc);
        Assert.Equal(0, pc.Experience);
        w.ChooseRacialHitDice(0);
        Assert.Null(ForkRacialHitDice.Refusal(w, pc, Fighter));
        // the new game's default: forced while the tabletop rules are played, not under the classic ones
        w.ChooseRacialHitDice(ForkRacialHitDice.TabletopOnly);
        const string classic = OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable;
        bool was = w.Module.Locals.Ints.ContainsKey(classic);
        w.Module.Locals.Ints.Remove(classic);
        Assert.True(w.RacialHitDiceForced);
        w.Module.Locals.Ints[classic] = 1;
        Assert.False(w.RacialHitDiceForced);
        Assert.Null(ForkRacialHitDice.Refusal(w, pc, Fighter));
        if (!was) w.Module.Locals.Ints.Remove(classic);
    }
}
