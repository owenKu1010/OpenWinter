using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The host's choice between the tabletop (PnP) and classic rules, made before entering the game.</summary>
public class RulesChoiceTests
{
    const string Variable = "OW_RULES_CLASSIC";

    [DataFact]
    public void TheHostChoosesAndTheChoiceStaysInTheNextModule()
    {
        using var f = new ModuleTransitionTests.Fixture();
        f.Join("Host");
        Assert.True(ForkClassRules.Pnp(f.Server.World));              // the default
        Assert.False(f.Server.World.RulesFixedByModule);
        f.Server.World.ChooseRules(classic: true);
        Assert.True(f.Server.World.ClassicRules);
        Assert.False(ForkClassRules.Pnp(f.Server.World));
        f.Request("destination"); f.Server.Tick(.01f);
        Assert.False(ForkClassRules.Pnp(f.Server.World));             // the next chapter keeps it
        f.Server.World.ChooseRules(classic: false);
        f.Request("source"); f.Server.Tick(.01f);
        Assert.True(ForkClassRules.Pnp(f.Server.World));
    }

    [DataFact]
    public void AChoiceMadeBeforeLoadingIsThereForTheModulesOwnScriptsAndAModuleThatDecidesWins()
    {
        var root = Path.Combine(Path.GetTempPath(), "openwinter-rules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "modules"));
        try
        {
            World Load(string name, bool moduleDecides, bool? choice)
            {
                var ifo = new GffStruct().SetLocString("Mod_Name", new LocString(name)).SetResRef("Mod_Entry_Area", "a")
                    .SetList("Mod_Area_list", []);
                if (moduleDecides)
                    ifo.SetList("VarTable", [new GffStruct().SetString("Name", Variable).SetDWord("Type", 1u).SetInt("Value", 0)]);
                var path = Path.Combine(root, "modules", name + ".mod");
                File.WriteAllBytes(path, Erf.Write([new ErfEntry("module", ResType.Ifo, Gff.Write(ifo, "IFO "))], "MOD "));
                var world = new World(ResMan.ForModule(new GamePaths(TestData.Paths.GameRoot, root), path)) { ClassicChoice = choice };
                world.LoadModule();
                return world;
            }
            var chosen = Load("free", moduleDecides: false, choice: true);
            Assert.True(chosen.ClassicRules);
            chosen.Resources.Dispose();
            var fixedPnp = Load("fixed", moduleDecides: true, choice: true);
            Assert.True(fixedPnp.RulesFixedByModule);
            Assert.False(fixedPnp.ClassicRules);                       // the module says PnP
            fixedPnp.ChooseRules(classic: true);
            Assert.False(fixedPnp.ClassicRules);
            fixedPnp.Resources.Dispose();
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
