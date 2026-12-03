using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Optional content: another pack's rows and models when the player has it, nothing when they don't.</summary>
public class OptionalContentTests
{
    static TwoDA Table(string body) => TwoDA.Parse(Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   LABEL RACE NAME\r\n" + body));

    [Fact]
    public void OnlyBlankRowsInTheRangeAreFilled()
    {
        var ours = Table("0 Human c_human 1\r\n1 **** **** ****\r\n2 Mine c_mine 2\r\n");
        var theirs = Table("0 Other c_other 9\r\n1 \"Dragon Chr: Red\" c_drgred05 3\r\n2 Theirs c_theirs 4\r\n3 NotAsked c_x 5\r\n4 Late c_late 6\r\n");
        var merged = TwoDA.Parse(TwoDA.Graft(ours, theirs, 1, 2));
        Assert.Equal("Human", merged.Get(0, "LABEL"));                       // outside the range
        Assert.Equal("Dragon Chr: Red", merged.Get(1, "LABEL"));             // a blank row takes theirs, spaces and all
        Assert.Equal("c_drgred05", merged.Get(1, "RACE"));
        Assert.Equal("c_mine", merged.Get(2, "RACE"));                       // a row in use is never replaced
        Assert.Equal(3, merged.RowCount);                                    // nothing past the range
        Assert.Equal(5, TwoDA.Parse(TwoDA.Graft(ours, theirs, 3, 4)).RowCount);
    }

    [Fact]
    public void RowsMayLandOnOtherNumbersWithTheirReferencesRewrittenAndAFallbackCopiesOneOfOurs()
    {
        var ours = Table("0 Human c_human 1\r\n1 **** **** ****\r\n2 **** **** ****\r\n3 Mine c_mine 2\r\n");
        var theirs = Table("0 A c_a 7\r\n1 B c_b 8\r\n");
        var taken = new List<(int From, int To)>();
        var map = new Dictionary<string, Func<string, string>> { ["NAME"] = v => "n" + v };
        var merged = TwoDA.Parse(TwoDA.Graft(ours, theirs, 0, 1, toRow: 1, map: map, taken: taken));
        Assert.Equal("A", merged.Get(1, "LABEL"));
        Assert.Equal("n8", merged.Get(2, "NAME"));
        Assert.Equal("Human", merged.Get(0, "LABEL"));
        Assert.Equal(new[] { (0, 1), (1, 2) }, taken);
        var onto = TwoDA.Parse(TwoDA.Graft(ours, theirs, 0, 1, toRow: 2));
        Assert.Equal("A", onto.Get(2, "LABEL"));
        Assert.Equal("Mine", onto.Get(3, "LABEL"));

        var filled = TwoDA.Parse(TwoDA.Fill(ours, 1, 3, 0));
        Assert.Equal("c_human", filled.Get(1, "RACE"));
        Assert.Equal("c_human", filled.Get(2, "RACE"));
        Assert.Equal("c_mine", filled.Get(3, "RACE"));
        Assert.Equal(2, ours.FreeRow(new HashSet<int> { 1 }));
        Assert.Equal(4, ours.FreeRow(new HashSet<int> { 1, 2 }));
    }

    [DataFact]
    public void WithoutThePackTheModuleKeepsItsOwnTables()
    {
        var rm = new ResMan(TestData.Paths);
        var source = new MemorySource("fork optional");
        source.Set(ResKey.Of("fork_optional", ResType.TwoDA), Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   ModelHak TableHak Table From To\r\n0  zz_no_such_pack zz_no_such_table appearance 1584 1703\r\n"));
        rm.Add(source);
        rm.AddBaseGame();
        var before = rm.TwoDA("appearance").RowCount;
        rm.AddOptionalContent();
        Assert.Equal(before, rm.TwoDA("appearance").RowCount);
        Assert.Equal("", rm.TwoDA("appearance").Get(1668, "LABEL"));
        Assert.Equal("zz_no_such_pack", Assert.Single(rm.MissingOptional));
    }

    /// <summary>A minimal V1.0 hak with the given files.</summary>
    static void WriteHak(string path, params (string Name, ushort Type, string Text)[] files)
    {
        var data = files.Select(f => Encoding.Latin1.GetBytes(f.Text)).ToList();
        int keys = 160, resources = keys + files.Length * 24, at = resources + files.Length * 8;
        using var w = new BinaryWriter(File.Create(path));
        var header = new byte[160];
        Encoding.ASCII.GetBytes("HAK V1.0").CopyTo(header, 0);
        BitConverter.GetBytes(files.Length).CopyTo(header, 16);
        BitConverter.GetBytes(keys).CopyTo(header, 24);
        BitConverter.GetBytes(resources).CopyTo(header, 28);
        w.Write(header);
        for (int i = 0; i < files.Length; i++)
        {
            var name = new byte[16];
            Encoding.ASCII.GetBytes(files[i].Name).CopyTo(name, 0);
            w.Write(name); w.Write(i); w.Write(files[i].Type); w.Write((ushort)0);
        }
        foreach (var d in data) { w.Write(at); w.Write(d.Length); at += d.Length; }
        foreach (var d in data) w.Write(d);
    }

    /// <summary>A manager with only a fork_optional list and an appearance table, and a user hak folder to fill.</summary>
    static ResMan WithList(string list, string appearance, Action<string> haks)
    {
        var folder = Directory.CreateTempSubdirectory("optional").FullName;
        haks(Directory.CreateDirectory(Path.Combine(folder, "user", "hak")).FullName);
        var rm = new ResMan(new GamePaths(Path.Combine(folder, "game"), Path.Combine(folder, "user")));
        var source = new MemorySource("fork optional");
        source.Set(ResKey.Of("fork_optional", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + list));
        source.Set(ResKey.Of("appearance", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + appearance));
        rm.Add(source);
        return rm;
    }

    static string? Text(ResMan rm, string name, ushort type) => rm.Read(name, type) is { } b ? Encoding.Latin1.GetString(b) : null;

    [Fact]
    public void APacksPartLetterCanBeMovedAndAHakAddedWithoutATable()
    {
        var rm = WithList(
            "   ModelHak TableHak Table From To PartRename\r\n0 zz_gith **** **** **** **** y:q\r\n1 zz_plain **** **** **** **** ****\r\n",
            "   LABEL\r\n0 a\r\n",
            haks =>
            {
                WriteHak(Path.Combine(haks, "zz_gith.hak"),
                    ("pmy0", ResType.Mdl, "newmodel pmy0\0PMY0_chest001 xpmy0 pmy_ pfy2_head001"),
                    ("pmy0_chest001", ResType.Plt, "pixels pmy0"),
                    ("pmy0_chest001", ResType.Mtr, "texture0 pmy0_chest001"),
                    ("gith_skin", ResType.Tga, "skin"));
                WriteHak(Path.Combine(haks, "zz_plain.hak"), ("pma0_head158", ResType.Mdl, "newmodel pma0_head158"));
            });
        rm.AddOptionalContent();
        Assert.Empty(rm.MissingOptional);
        Assert.Equal("newmodel pmq0\0PMQ0_chest001 xpmy0 pmy_ pfq2_head001", Text(rm, "pmq0", ResType.Mdl));
        Assert.Equal("pixels pmy0", Text(rm, "pmq0_chest001", ResType.Plt));             // pictures are not rewritten
        Assert.Equal("texture0 pmq0_chest001", Text(rm, "pmq0_chest001", ResType.Mtr));
        Assert.Null(rm.Read("pmy0", ResType.Mdl));                                        // moved, not copied
        Assert.Equal("skin", Text(rm, "gith_skin", ResType.Tga));
        Assert.Equal("newmodel pma0_head158", Text(rm, "pma0_head158", ResType.Mdl));     // only added
        Assert.Contains(ResKey.Of("pmq0", ResType.Mdl), rm.All(ResType.Mdl));
    }

    [Fact]
    public void APacksPartNumbersCanBeMoved()
    {
        var rm = WithList(
            "   ModelHak TableHak Table From To PartRename\n0 zz_bird **** **** **** **** \"e:?+200;footl017>footl300\"\n",
            "   LABEL\n0 a\n",
            haks => WriteHak(Path.Combine(haks, "zz_bird.hak"),
                ("pme0", ResType.Mdl, "newmodel pme0"),
                ("pme0_footl016", ResType.Mdl, "newmodel pme0_footl016\0bitmap PME0_footl016 pmh0_footl016 pme0_footl0160"),
                ("pme0_footl017", ResType.Mdl, "newmodel pme0_footl017"),
                ("pme0_footl016", ResType.Plt, "pixels"),
                ("pme0_cloak_001", ResType.Mdl, "newmodel pme0_cloak_001"),
                ("pme0_head999", ResType.Mdl, "newmodel pme0_head999")));
        rm.AddOptionalContent();
        Assert.Equal("newmodel pme0_footl216\0bitmap PME0_footl216 pmh0_footl016 pme0_footl0160", Text(rm, "pme0_footl216", ResType.Mdl));
        Assert.Equal("pixels", Text(rm, "pme0_footl216", ResType.Plt));
        Assert.Null(rm.Read("pme0_footl016", ResType.Mdl));                                      // moved
        Assert.Equal("newmodel pme0_footl300", Text(rm, "pme0_footl300", ResType.Mdl));          // a single part wins over the offset
        Assert.Equal("newmodel pme0_cloak_201", Text(rm, "pme0_cloak_201", ResType.Mdl));
        Assert.Equal("newmodel pme0_head999", Text(rm, "pme0_head999", ResType.Mdl));            // past 999: stays
        Assert.Equal("newmodel pme0", Text(rm, "pme0", ResType.Mdl));                            // the skeleton has no number
    }

    [Fact]
    public void ARowTakesSeveralHaksAndRowsOfOneTableAreMergedTogether()
    {
        var rm = WithList(
            "   ModelHak TableHak Table From To\r\n0 \"zz_a;zz_b\" zz_top appearance 1 1\r\n1 zz_b zz_top appearance 2 2\r\n2 \"zz_a;zz_gone\" zz_top appearance 3 3\r\n",
            "   LABEL\r\n0 ours\r\n1 ****\r\n2 ****\r\n3 ****\r\n",
            haks =>
            {
                WriteHak(Path.Combine(haks, "zz_top.hak"), ("appearance", ResType.TwoDA, "2DA V2.0\r\n\r\n   LABEL\r\n0 x\r\n1 one\r\n2 two\r\n3 three\r\n"));
                WriteHak(Path.Combine(haks, "zz_a.hak"), ("c_a", ResType.Mdl, "a"));
                WriteHak(Path.Combine(haks, "zz_b.hak"), ("c_b", ResType.Mdl, "b"));
            });
        rm.AddOptionalContent();
        var t = rm.TwoDA("appearance");
        Assert.Equal(new[] { "ours", "one", "two", "" }, Enumerable.Range(0, 4).Select(r => t.Get(r, "LABEL")));
        Assert.Equal("a", Text(rm, "c_a", ResType.Mdl));
        Assert.Equal("b", Text(rm, "c_b", ResType.Mdl));
        Assert.Equal("zz_a;zz_gone", Assert.Single(rm.MissingOptional));          // one hak short: the whole row is left out
    }
}
