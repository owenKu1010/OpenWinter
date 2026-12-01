using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Players;
using Xunit;

namespace OpenWinter.Tests.Formats;

public class TalkTableTests
{
    static byte[] Table(params (uint Flags, string Text)[] entries)
    {
        int stringsAt = 20 + entries.Length * 40;
        var t = new byte[stringsAt + entries.Sum(e => e.Text.Length)];
        Encoding.ASCII.GetBytes("TLK V3.0").CopyTo(t, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(12), (uint)entries.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(16), (uint)stringsAt);
        int offset = 0;
        for (int i = 0; i < entries.Length; i++)
        {
            var e = t.AsSpan(20 + i * 40);
            BinaryPrimitives.WriteUInt32LittleEndian(e, entries[i].Flags);
            BinaryPrimitives.WriteUInt32LittleEndian(e[28..], (uint)offset);
            BinaryPrimitives.WriteUInt32LittleEndian(e[32..], (uint)entries[i].Text.Length);
            Encoding.ASCII.GetBytes(entries[i].Text).CopyTo(t, stringsAt + offset);
            offset += entries[i].Text.Length;
        }
        return t;
    }

    /// <summary>Published PRC talk tables leave the "text present" flag clear on entries that have text.</summary>
    [Fact]
    public void AnEntryWithTextReadsWhateverItsFlags()
    {
        var t = new TalkTable(null, Table((0, "Close"), (1, "Lock"), (0, ""), (7, "Save")));
        Assert.Equal("Close", t.Get(TalkTable.CustomFlag));
        Assert.Equal("Lock", t.Get(TalkTable.CustomFlag + 1));
        Assert.Equal("", t.Get(TalkTable.CustomFlag + 2));
        Assert.Equal("Save", t.Get(TalkTable.CustomFlag + 3));
    }

    /// <summary>NuiBind's objects carry number and text flags beside the name.</summary>
    [Fact]
    public void BindsWithFormatFlagsAreFound()
    {
        var window = JsonNode.Parse("""
            { "geometry": { "bind": "geo", "number_flags": 0, "number_precision": 0, "text_flags": 0 },
              "root": { "type": "col", "children": [ { "type": "label", "value": { "bind": "text" } } ] } }
            """);
        Assert.Equal(new[] { "geo", "text" }, NuiService.BindsIn(window));
    }
}
