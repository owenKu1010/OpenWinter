using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class VarEditTests
{
    static byte[] Enc(string s) => Encoding.UTF8.GetBytes(s);
    static string Dec(byte[] b) => Encoding.UTF8.GetString(b);

    [Fact]
    public void VariablesAreAddedChangedAndTakenAway()
    {
        var node = new GffStruct { Id = 0xFFFFFFFF };
        var history = new CommandStack();
        history.Do(VarEdit.Set(node, "nCount", VarEdit.Int, "-3", Enc, Dec, "x"));
        history.Do(VarEdit.Set(node, "sName", VarEdit.String, "龙", Enc, Dec, "x"));
        Assert.Equal(["sName", "nCount"], VarEdit.Of(node).Select(e => VarEdit.Read(e, Dec).Name)); // the newest first
        Assert.Equal(new VarEdit.Variable("nCount", VarEdit.Int, "-3"), VarEdit.Read(VarEdit.Of(node)[1], Dec));
        Assert.Equal(GffType.Int, VarEdit.Of(node)[1].Find("Value")!.Type);

        history.Do(VarEdit.Set(node, "nCount", VarEdit.Float, "1.5", Enc, Dec, "x")); // same name: in its place
        Assert.Equal(2, VarEdit.Of(node).Count);
        Assert.Equal(new VarEdit.Variable("nCount", VarEdit.Float, "1.5"), VarEdit.Read(VarEdit.Of(node)[1], Dec));
        history.Undo();
        Assert.Equal("-3", VarEdit.Read(VarEdit.Of(node)[1], Dec).Value);

        history.Do(VarEdit.Remove(node, 0, "x")!);
        Assert.Equal("nCount", VarEdit.Read(VarEdit.Of(node).Single(), Dec).Name);
        history.Undo();
        history.Undo();
        history.Undo();
        Assert.Null(node.Find(VarEdit.Table));

        Assert.Throws<FieldEditException>(() => VarEdit.Set(node, " ", VarEdit.Int, "1", Enc, Dec, "x"));
        Assert.Throws<FieldEditException>(() => VarEdit.Set(node, "n", VarEdit.Int, "1.5", Enc, Dec, "x"));
        Assert.Throws<FieldEditException>(() => VarEdit.Set(node, "n", VarEdit.Object, "1", Enc, Dec, "x"));
    }
}
