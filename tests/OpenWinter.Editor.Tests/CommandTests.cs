using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public class CommandTests
{
    static GffDocument Loaded()
    {
        var doc = new GffDocument { FileType = "UTW " };
        doc.Root.Set("Tag", GffType.String, "wp_start"u8.ToArray());
        doc.Root.Set("XPosition", GffType.Float, 0x3F800000u);
        return GffDocument.Load(doc.Serialize());
    }

    [Fact]
    public void Undoing_every_change_leaves_the_document_unmodified()
    {
        var doc = Loaded();
        var stack = new CommandStack();
        int raised = 0;
        stack.Changed += () => raised++;

        stack.Do(new SetFieldCommand(doc.Root, "Tag", GffType.String, "wp_end"u8.ToArray(), "Change tag"));
        stack.Do(new SetFieldCommand(doc.Root, "Comment", GffType.String, "x"u8.ToArray(), "Change comment"));
        Assert.True(doc.IsModified());
        Assert.Equal("Change comment", stack.UndoLabel);

        Assert.True(stack.Undo());
        Assert.Null(doc.Root.Find("Comment"));
        Assert.True(stack.Undo());
        Assert.False(stack.Undo());
        Assert.False(doc.IsModified());
        Assert.Same(doc.Original, doc.ToBytes());

        Assert.True(stack.Redo());
        Assert.Equal("wp_end"u8.ToArray(), doc.Root.GetRaw("Tag"));
        Assert.Equal("Change comment", stack.RedoLabel);
        Assert.Equal(5, raised);
    }

    [Fact]
    public void A_new_change_drops_what_could_be_redone()
    {
        var doc = Loaded();
        var stack = new CommandStack();
        stack.Do(new SetFieldCommand(doc.Root, "Tag", GffType.String, "a"u8.ToArray(), "A"));
        stack.Undo();
        stack.Do(new SetFieldCommand(doc.Root, "Tag", GffType.String, "b"u8.ToArray(), "B"));
        Assert.False(stack.CanRedo);
        Assert.Equal("b"u8.ToArray(), doc.Root.GetRaw("Tag"));
    }

    [Fact]
    public void A_composite_undoes_as_one_in_reverse_order()
    {
        var doc = Loaded();
        var stack = new CommandStack();
        stack.Do(new CompositeCommand("Move", new IEditCommand[]
        {
            new SetFieldCommand(doc.Root, "XPosition", GffType.Float, 1u, "x"),
            new SetFieldCommand(doc.Root, "XPosition", GffType.Float, 2u, "x"),
        }));
        Assert.Equal(2u, doc.Root.GetUInt("XPosition"));
        stack.Undo();
        Assert.Equal(0x3F800000u, doc.Root.GetUInt("XPosition"));
        Assert.False(doc.IsModified());
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 0, TextKind.Utf8, true)]
    [InlineData(1000, 0, 0, 10, 8, TextKind.Utf8, true)]
    [InlineData(0, 0, 0, 2, 8, TextKind.Western, false)]
    [InlineData(0, 300, 2, 500, 0, TextKind.Gbk, true)]
    [InlineData(0, 1, 200, 500, 0, TextKind.Big5, true)]
    [InlineData(0, 0, 0, 40, 0, TextKind.Gbk, false)]
    [InlineData(50, 60, 0, 0, 0, TextKind.Gbk, false)]
    public void Module_encoding_follows_the_majority(long utf8, long gbk, long big5, long either, long western, TextKind kind, bool certain)
    {
        var counts = new long[7];
        counts[(int)TextKind.Utf8] = utf8;
        counts[(int)TextKind.Gbk] = gbk;
        counts[(int)TextKind.Big5] = big5;
        counts[(int)TextKind.GbkOrBig5] = either;
        counts[(int)TextKind.Western] = western;
        var v = ModuleEncoding.Decide(counts);
        Assert.Equal(kind, v.Kind);
        Assert.Equal(certain, v.Certain);
    }
}
