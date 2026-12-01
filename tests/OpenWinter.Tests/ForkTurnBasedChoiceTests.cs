using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The host's switch for turn-based combat in the game options: off by default, the module's own setting wins, nothing under the classic rules, kept in the next module.</summary>
public class ForkTurnBasedChoiceTests
{
    [DataFact]
    public void OffByDefaultTheHostTurnsItOnAndTheNextModuleKeepsIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        f.Join("Host");
        var w = f.Server.World;
        Assert.False(w.TurnBasedWanted);
        Assert.False(ForkTurnBased.Enabled(w));
        Assert.False(w.TurnBasedFixedByModule);
        w.ChooseTurnBased(true);
        Assert.True(ForkTurnBased.Enabled(w));
        f.Request("destination"); f.Server.Tick(.01f);
        Assert.True(ForkTurnBased.Enabled(f.Server.World));            // the next chapter keeps it
        f.Server.World.ChooseTurnBased(false);
        f.Request("source"); f.Server.Tick(.01f);
        Assert.False(f.Server.World.TurnBasedWanted);
    }

    [DataFact]
    public void TheClassicRulesHaveNone()
    {
        using var f = new ModuleTransitionTests.Fixture();
        f.Join("Host");
        var w = f.Server.World;
        w.ChooseTurnBased(true);
        w.ChooseRules(classic: true);
        Assert.True(w.TurnBasedWanted);
        Assert.False(ForkTurnBased.Enabled(w));
        w.ChooseRules(classic: false);
        Assert.True(ForkTurnBased.Enabled(w));
    }

    [DataFact]
    public void AChoiceMadeBeforeLoadingAppliesAndAModuleThatDecidesWins()
    {
        var root = Path.Combine(Path.GetTempPath(), "openwinter-turns-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "modules"));
        try
        {
            World Load(string name, int? moduleSays, bool? choice)
            {
                var ifo = new GffStruct().SetLocString("Mod_Name", new LocString(name)).SetResRef("Mod_Entry_Area", "a")
                    .SetList("Mod_Area_list", []);
                if (moduleSays is { } v)
                    ifo.SetList("VarTable", [new GffStruct().SetString("Name", ForkTurnBased.Switch).SetDWord("Type", 1u).SetInt("Value", v)]);
                var path = Path.Combine(root, "modules", name + ".mod");
                File.WriteAllBytes(path, Erf.Write([new ErfEntry("module", ResType.Ifo, Gff.Write(ifo, "IFO "))], "MOD "));
                var world = new World(ResMan.ForModule(new GamePaths(TestData.Paths.GameRoot, root), path)) { TurnBasedChoice = choice };
                world.LoadModule();
                return world;
            }
            var chosen = Load("free", null, true);
            Assert.True(ForkTurnBased.Enabled(chosen));
            chosen.Resources.Dispose();
            var untouched = Load("plain", null, null);
            Assert.False(untouched.TurnBasedWanted);
            untouched.Resources.Dispose();
            var fixedOff = Load("fixedoff", 0, true);
            Assert.True(fixedOff.TurnBasedFixedByModule);
            Assert.False(fixedOff.TurnBasedWanted);                      // the module says no
            fixedOff.ChooseTurnBased(true);
            Assert.False(fixedOff.TurnBasedWanted);
            fixedOff.Resources.Dispose();
            var fixedOn = Load("fixedon", 1, false);
            Assert.True(ForkTurnBased.Enabled(fixedOn));                 // the module says yes
            fixedOn.Resources.Dispose();
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
