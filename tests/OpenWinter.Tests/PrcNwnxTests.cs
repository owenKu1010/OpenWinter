using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// PRC8's module-load script turns PRC's NWNX mode on when NWNX answers; that mode hands permanent changes to the
/// prcx_* scripts, which come in a hak of their own.
/// </summary>
public sealed class PrcNwnxTests : IDisposable
{
    readonly World _world;

    public PrcNwnxTests()
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame(includeUserOverride: false);
        _world = new World(resources);
        _world.Register(_world.Module);
        _world.EnableScripts();
    }

    public void Dispose()
    {
        _world.System<PersistenceSystem>().Dispose();
        foreach (var source in _world.Resources.Sources.OfType<IDisposable>().Distinct()) source.Dispose();
    }

    void Script(string name, string body)
    {
        var code = NssCompiler.Compile("void main(){" + body + "}", name, _world.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        _world.Scripts.Register(name, new NcsProgram(name, code!));
    }

    int Enabled => _world.Module.Locals.Ints.GetValueOrDefault(PrcNwnx.Switch);

    void Load(string name = PrcNwnx.LoadScript)
    {
        Script(name, $"if (NWNXGetIsAvailable()) SetLocalInt(GetModule(), \"{PrcNwnx.Switch}\", 1);");
        _world.Scripts!.Run(name, _world.Module.Id);
    }

    [DataFact]
    public void PrcStaysOffNwnxWithoutItsShims()
    {
        Load();
        Assert.Equal(0, Enabled);
    }

    [DataFact]
    public void PrcUsesNwnxWithItsShims()
    {
        Script(PrcNwnx.Shim, "");
        Load();
        Assert.Equal(1, Enabled);
    }

    [DataFact]
    public void OtherScriptsStillFindNwnx()
    {
        Load("other_load");
        Assert.Equal(1, Enabled);
    }

    [DataFact]
    public void AGameSavedInNwnxModeLeavesItOnlyWithoutTheShims()
    {
        Script(PrcNwnx.LoadScript, "");
        _world.Module.Locals.Ints[PrcNwnx.Switch] = 1;
        PrcNwnx.AfterLoad(_world);
        Assert.Equal(0, Enabled);

        Script(PrcNwnx.Shim, "");
        _world.Module.Locals.Ints[PrcNwnx.Switch] = 1;
        PrcNwnx.AfterLoad(_world);
        Assert.Equal(1, Enabled);
    }
}
