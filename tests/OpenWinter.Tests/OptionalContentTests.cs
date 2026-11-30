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
}
