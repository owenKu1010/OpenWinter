using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>ResMan.ForModule over any source, Replace / Invalidate / Changed, SetTalk.</summary>
public class ResManReplaceTests
{
    static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);
    static byte[] Table(string value) => Bytes("2DA V2.0\n\nValue\n0 " + value + "\n");

    static byte[] Ifo(params string[] haks)
    {
        var ifo = new GffStruct();
        ifo.Fields.Add(new GffField("Mod_HakList", GffType.List,
            haks.Select(h => { var s = new GffStruct(8); s.Fields.Add(new GffField("Mod_Hak", GffType.ExoString, h)); return s; }).ToList()));
        return Gff.Write(ifo, "IFO ");
    }

    sealed class Closing(IResourceSource inner) : IResourceSource, IDisposable
    {
        public bool Closed;
        public string Description => inner.Description;
        public bool Contains(ResKey key) => inner.Contains(key);
        public byte[]? Read(ResKey key) => inner.Read(key);
        public IEnumerable<ResKey> Keys => inner.Keys;
        public void Dispose() => Closed = true;
    }

    static ResMan Plain()
    {
        var rm = new ResMan(TestData.Paths);
        var source = new MemorySource("fixture");
        source.Set(ResKey.Of("ow_t", ResType.TwoDA), Table("old"));
        rm.Add(source);
        return rm;
    }

    [DataFact]
    public void AModuleHeldInMemoryOpensLikeTheSameModuleInAFolder()
    {
        var memory = new MemorySource("module in memory");
        memory.Set(ResKey.Of("module", ResType.Ifo), Ifo("ow_no_such_hak_1", "ow_no_such_hak_2"));
        memory.Set(ResKey.Of("ow_t", ResType.TwoDA), Table("mine"));
        var folder = Path.Combine(Path.GetTempPath(), "openwinter-tests-formodule-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var key in memory.Keys) File.WriteAllBytes(Path.Combine(folder, key.ToString()), memory.Read(key)!);
            using var a = ResMan.ForModule(TestData.Paths, memory);
            using var b = ResMan.ForModule(TestData.Paths, folder);
            Assert.Same(memory, a.ModuleSource);
            Assert.Equal("mine", a.TwoDA("ow_t").Get(0, "Value"));
            Assert.Equal("mine", b.TwoDA("ow_t").Get(0, "Value"));
            Assert.Equal(new[] { "ow_no_such_hak_1", "ow_no_such_hak_2" }, a.MissingHaks);
            Assert.Equal(b.MissingHaks, a.MissingHaks);
            // The same sources in the same order, the module itself apart.
            Assert.Equal(b.Sources.Select(s => s == b.ModuleSource ? "module" : s.GetType().Name + " " + s.Description),
                         a.Sources.Select(s => s == a.ModuleSource ? "module" : s.GetType().Name + " " + s.Description));
            Assert.True(a.Contains("classes", ResType.TwoDA));
        }
        finally { Directory.Delete(folder, true); }
    }

    [DataFact]
    public void ASourceWithoutAModuleIsClosedAndThrows()
    {
        var closing = new Closing(new MemorySource("nothing in it"));
        var e = Assert.Throws<FileNotFoundException>(() => ResMan.ForModule(TestData.Paths, closing));
        Assert.Equal("nothing in it", e.FileName);
        Assert.True(closing.Closed);

        var kept = new Closing(Filled());
        var rm = ResMan.ForModule(TestData.Paths, kept);
        Assert.False(kept.Closed);
        rm.Dispose();
        Assert.True(kept.Closed);

        static MemorySource Filled() { var m = new MemorySource("ok"); m.Set(ResKey.Of("module", ResType.Ifo), Ifo()); return m; }
    }

    [DataFact]
    public void AReplacedTableIsReadAnewAndPutBack()
    {
        using var rm = Plain();
        var seen = new List<ResKey>();
        rm.Changed += seen.Add;
        Assert.Equal("old", rm.TwoDA("ow_t").Get(0, "Value"));

        rm.Replace("OW_T", ResType.TwoDA, Table("new"));
        Assert.Equal("new", rm.TwoDA("ow_t").Get(0, "Value"));
        Assert.Equal(Table("new"), rm.Read("ow_t", ResType.TwoDA));
        Assert.Equal(new[] { ResKey.Of("ow_t", ResType.TwoDA) }, seen);
        Assert.Equal(new[] { ResKey.Of("ow_t", ResType.TwoDA) }, rm.Replaced);

        // A replacement comes before a source added first, the engine's TEMP: templates among them.
        var temp = new MemorySource("TEMP:");
        temp.Set(ResKey.Of("ow_t", ResType.TwoDA), Table("temp"));
        rm.AddFirst(temp);
        rm.ClearCaches();
        Assert.Equal("new", rm.TwoDA("ow_t").Get(0, "Value"));
        rm.Remove(temp);

        rm.Replace("ow_t", ResType.TwoDA, null);
        Assert.Equal("old", rm.TwoDA("ow_t").Get(0, "Value"));
        Assert.Equal(2, seen.Count);
        Assert.Empty(rm.Replaced);

        // Taking away what was never replaced, and an empty name, do nothing.
        rm.Replace("ow_t", ResType.TwoDA, null);
        rm.Replace("", ResType.TwoDA, Table("x"));
        Assert.Equal(2, seen.Count);
    }

    [DataFact]
    public void AReplacementCanBeANewNameAndIsListed()
    {
        using var rm = Plain();
        Assert.False(rm.Contains("ow_new", ResType.Dlg));
        rm.Replace("ow_new", ResType.Dlg, new byte[] { 1, 2, 3 });
        Assert.True(rm.Contains("ow_new", ResType.Dlg));
        Assert.Equal(new byte[] { 1, 2, 3 }, rm.Read("ow_new", ResType.Dlg));
        Assert.Contains(ResKey.Of("ow_new", ResType.Dlg), rm.All(ResType.Dlg));
        Assert.Single(rm.All(ResType.TwoDA), ResKey.Of("ow_t", ResType.TwoDA));
        rm.Replace("ow_t", ResType.TwoDA, Table("new"));
        Assert.Single(rm.All(ResType.TwoDA), ResKey.Of("ow_t", ResType.TwoDA));
    }

    [DataFact]
    public void InvalidateDropsTheCachedTableOfASourceThatChangedItself()
    {
        using var rm = new ResMan(TestData.Paths);
        var source = new MemorySource("fixture");
        source.Set(ResKey.Of("ow_t", ResType.TwoDA), Table("old"));
        rm.Add(source);
        Assert.Equal("old", rm.TwoDA("ow_t").Get(0, "Value"));
        source.Set(ResKey.Of("ow_t", ResType.TwoDA), Table("new"));
        Assert.Equal("old", rm.TwoDA("ow_t").Get(0, "Value"));
        int raised = 0;
        rm.Changed += _ => raised++;
        rm.Invalidate(ResKey.Of("ow_t", ResType.TwoDA));
        Assert.Equal("new", rm.TwoDA("ow_t").Get(0, "Value"));
        Assert.Equal(1, raised);
    }

    [DataFact]
    public void SetTalkPutsAnotherCustomTableInAndKeepsOverrides()
    {
        using var rm = Plain();
        string stock = rm.TlkString(1);
        rm.Talk.SetOverride(7 | TalkTable.CustomFlag, "overridden");
        rm.SetTalk(TalkTable.Write([new("zero"), new("自定义")]));
        Assert.Equal("自定义", rm.TlkString(1 | TalkTable.CustomFlag));
        Assert.Equal(stock, rm.TlkString(1));
        Assert.Equal("overridden", rm.TlkString(7 | TalkTable.CustomFlag));
        rm.SetTalk(null);
        Assert.Equal("", rm.TlkString(1 | TalkTable.CustomFlag));
        Assert.Equal("overridden", rm.TlkString(7 | TalkTable.CustomFlag));
    }

    [DataFact]
    public void AReplacedScriptRunsTheNextTimeItIsCalled()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var world = new World(rm);
        world.Register(world.Module);
        world.EnableScripts();
        byte[] Code(int value)
        {
            var code = NssCompiler.Compile("void main(){ SetLocalInt(GetModule(), \"ow_v\", " + value + "); }", "ow_s", world.Scripts!.Definitions, _ => null, out var error);
            Assert.True(code != null, error);
            return code!;
        }
        rm.Replace("ow_s", ResType.Ncs, Code(1));
        world.Scripts!.Run("ow_s", world.Module.Id);
        Assert.Equal(1, world.Module.Locals.Ints["ow_v"]);
        rm.Replace("ow_s", ResType.Ncs, Code(2));
        world.Scripts.Run("ow_s", world.Module.Id);
        Assert.Equal(2, world.Module.Locals.Ints["ow_v"]);
        rm.Dispose();
    }

    [Fact]
    public void ALongTableNameIsAlsoFoundCutToSixteenAsAV10HakKeepsIt()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var source = new MemorySource("hak10");
        source.Set(ResKey.Of("fork_weaponabili", ResType.TwoDA), Table("cut"));
        source.Set(ResKey.Of("fork_whole_name_kept", ResType.TwoDA), Table("whole"));
        source.Set(ResKey.Of("fork_whole_name_", ResType.TwoDA), Table("cut"));
        rm.AddFirst(source);
        Assert.Equal("cut", rm.TwoDA("fork_weaponability").Get(0, "Value"));
        Assert.Equal("whole", rm.TwoDA("fork_whole_name_kept").Get(0, "Value"));   // the whole name first
        Assert.Equal(0, rm.TwoDA("fork_nothing_by_that").RowCount);
    }
}
