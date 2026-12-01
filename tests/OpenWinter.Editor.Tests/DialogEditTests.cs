using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class DialogEditTests
{
    static GffLocString Loc(string text) => new() { Texts = [new GffLocText { Id = 0, Raw = Encoding.ASCII.GetBytes(text) }] };

    static string TextOf(GffStruct line) => Encoding.ASCII.GetString(((GffLocString)line.Find("Text")!.Value).Texts[0].Raw);

    static DialogSpot Add(GffDocument doc, CommandStack stack, DialogOwner owner, int index, string text)
    {
        var (command, spot) = DialogEdit.Add(doc, owner, index, Loc(text), "Add line")!.Value;
        stack.Do(command);
        return spot;
    }

    /// <summary>The conversation as text: every line under its owner, links marked, in the order shown.</summary>
    static string Shape(GffStruct root)
    {
        var sb = new StringBuilder();
        void Walk(DialogOwner owner, int index, int depth)
        {
            foreach (var p in DialogEdit.Pointers(root, owner, index))
            {
                var (node, at) = DialogEdit.Target(root, owner, p)!.Value;
                bool link = DialogEdit.IsLink(p);
                sb.Append(' ', depth).Append(link ? "->" : "").Append(TextOf(node)).Append('\n');
                if (!link) Walk(DialogEdit.LeadsToEntries(owner) ? DialogOwner.Entry : DialogOwner.Reply, at, depth + 1);
            }
        }
        Walk(DialogOwner.Start, 0, 0);
        return sb.ToString();
    }

    /// <summary>hello → (yes → good → (bye), no → bad), and a second first line "busy".</summary>
    static (GffDocument Doc, CommandStack Stack) Sample()
    {
        var doc = DialogEdit.New();
        var stack = new CommandStack();
        Add(doc, stack, DialogOwner.Start, 0, "hello"); // entry 0
        Add(doc, stack, DialogOwner.Entry, 0, "yes");   // reply 0
        Add(doc, stack, DialogOwner.Entry, 0, "no");    // reply 1
        Add(doc, stack, DialogOwner.Reply, 0, "good");  // entry 1
        Add(doc, stack, DialogOwner.Reply, 1, "bad");   // entry 2
        Add(doc, stack, DialogOwner.Entry, 1, "bye");   // reply 2
        Add(doc, stack, DialogOwner.Start, 0, "busy");  // entry 3
        return (doc, stack);
    }

    [Fact]
    public void Lines_are_added_under_the_start_and_under_each_other()
    {
        var (doc, stack) = Sample();
        Assert.Equal("hello\n yes\n  good\n   bye\n no\n  bad\nbusy\n", Shape(doc.Root));
        Assert.Equal(4, doc.Root.GetList(DialogEdit.Entries).Count);
        Assert.Equal(3, doc.Root.GetList(DialogEdit.Replies).Count);
        Assert.NotNull(doc.Root.GetList(DialogEdit.Entries)[0].Find("Speaker"));
        Assert.Null(doc.Root.GetList(DialogEdit.Replies)[0].Find("Speaker"));
        Assert.Null(DialogEdit.Add(doc, DialogOwner.Entry, 99, Loc("x"), "Add line"));

        // The file written and read again is the same conversation.
        var again = GffDocument.Load(doc.ToBytes());
        Assert.Equal("DLG ", again.FileType);
        Assert.True(GffDocument.DeepEquals(doc.Root, again.Root));

        while (stack.CanUndo) stack.Undo();
        Assert.Equal("", Shape(doc.Root));
        Assert.True(GffDocument.DeepEquals(doc.Root, DialogEdit.New().Root));
    }

    [Fact]
    public void A_removed_line_takes_what_is_under_it_and_the_rest_is_numbered_anew()
    {
        var (doc, stack) = Sample();
        var before = doc.Root.Clone();
        // "yes" goes, with "good" and "bye" under it.
        stack.Do(DialogEdit.Remove(doc, new DialogSpot(DialogOwner.Entry, 0, 0), "Delete line")!);
        Assert.Equal("hello\n no\n  bad\nbusy\n", Shape(doc.Root));
        Assert.Equal(3, doc.Root.GetList(DialogEdit.Entries).Count);
        Assert.Single(doc.Root.GetList(DialogEdit.Replies));
        Assert.Equal([0u, 1u, 2u], doc.Root.GetList(DialogEdit.Entries).Select(e => e.Id));
        Assert.Null(DialogEdit.Remove(doc, new DialogSpot(DialogOwner.Entry, 0, 5), "Delete line"));

        stack.Undo();
        Assert.True(GffDocument.DeepEquals(before, doc.Root));
        stack.Redo();
        Assert.Equal("hello\n no\n  bad\nbusy\n", Shape(doc.Root));
    }

    [Fact]
    public void A_link_shows_a_line_elsewhere_and_becomes_its_place_when_the_place_goes()
    {
        var (doc, stack) = Sample();
        // Under "bad" (entry 2), a link to the answer "yes" (reply 0).
        var (link, spot) = DialogEdit.Link(doc, DialogOwner.Entry, 2, 0, "Link line")!.Value;
        stack.Do(link);
        Assert.Equal(new DialogSpot(DialogOwner.Entry, 2, 0), spot);
        Assert.Equal("hello\n yes\n  good\n   bye\n no\n  bad\n   ->yes\nbusy\n", Shape(doc.Root));
        Assert.Null(DialogEdit.Link(doc, DialogOwner.Start, 0, 0, "Link line"));
        Assert.Null(DialogEdit.Link(doc, DialogOwner.Entry, 2, 9, "Link line"));

        // The link alone goes and comes back.
        stack.Do(DialogEdit.Remove(doc, spot, "Delete line")!);
        Assert.Equal("hello\n yes\n  good\n   bye\n no\n  bad\nbusy\n", Shape(doc.Root));
        Assert.Equal(3, doc.Root.GetList(DialogEdit.Replies).Count);
        stack.Undo();

        // "yes" loses its place under "hello": the link under "bad" is its place now, with what is under it.
        stack.Do(DialogEdit.Remove(doc, new DialogSpot(DialogOwner.Entry, 0, 0), "Delete line")!);
        Assert.Equal("hello\n no\n  bad\n   yes\n    good\n     bye\nbusy\n", Shape(doc.Root));
        Assert.Equal(4, doc.Root.GetList(DialogEdit.Entries).Count);
        Assert.Equal(3, doc.Root.GetList(DialogEdit.Replies).Count);
        var pointer = DialogEdit.Pointers(doc.Root, DialogOwner.Entry, 2)[0];
        Assert.False(DialogEdit.IsLink(pointer));
        Assert.Null(pointer.Find("LinkComment"));
    }

    [Fact]
    public void Lines_that_link_to_each_other_keep_one_place_each()
    {
        var (doc, stack) = Sample();
        // "bye" (reply 2) links back to "hello" (entry 0); "busy" (entry 3) links to "yes" (reply 0).
        stack.Do(DialogEdit.Link(doc, DialogOwner.Reply, 2, 0, "Link line")!.Value.Command);
        stack.Do(DialogEdit.Link(doc, DialogOwner.Entry, 3, 0, "Link line")!.Value.Command);
        // "hello" loses its first place: it is still shown through busy → yes → good → bye → hello.
        stack.Do(DialogEdit.Remove(doc, new DialogSpot(DialogOwner.Start, 0, 0), "Delete line")!);
        Assert.Equal("busy\n yes\n  good\n   bye\n    hello\n     ->yes\n     no\n      bad\n", Shape(doc.Root));
        Assert.Equal(4, doc.Root.GetList(DialogEdit.Entries).Count);
        Assert.Equal(3, doc.Root.GetList(DialogEdit.Replies).Count);
    }

    [Fact]
    public void A_line_moves_among_its_owners_lines()
    {
        var (doc, stack) = Sample();
        var (move, spot) = DialogEdit.Move(doc, new DialogSpot(DialogOwner.Entry, 0, 0), 1, "Move line")!.Value;
        stack.Do(move);
        Assert.Equal(1, spot.Position);
        Assert.Equal("hello\n no\n  bad\n yes\n  good\n   bye\nbusy\n", Shape(doc.Root));
        Assert.Equal([0u, 1u], DialogEdit.Pointers(doc.Root, DialogOwner.Entry, 0).Select(p => p.Id));
        Assert.Null(DialogEdit.Move(doc, spot, 1, "Move line"));
        Assert.Null(DialogEdit.Move(doc, new DialogSpot(DialogOwner.Start, 0, 0), -1, "Move line"));
        stack.Undo();
        Assert.Equal("hello\n yes\n  good\n   bye\n no\n  bad\nbusy\n", Shape(doc.Root));
    }

    [Fact]
    public void Lines_nothing_led_to_before_are_left_alone()
    {
        var (doc, stack) = Sample();
        // A line of the file that nothing points at, as some old files have.
        var stray = doc.Root.GetList(DialogEdit.Entries)[3].Clone();
        stray.Set("Text", GffType.LocString, Loc("stray"));
        doc.Root.GetList(DialogEdit.Entries).Add(stray);
        stack.Do(DialogEdit.Remove(doc, new DialogSpot(DialogOwner.Start, 0, 1), "Delete line")!); // "busy" goes
        Assert.Equal(["hello", "good", "bad", "stray"], doc.Root.GetList(DialogEdit.Entries).Select(TextOf));
    }

    [Fact]
    public void Names_are_refused_when_taken_or_not_resource_names()
    {
        using var dir = new TempDir();
        string path = Path.Combine(dir.Path, "m.mod");
        File.WriteAllBytes(path, ErfArchiveTests.Build([("guard", DialogEdit.Dlg, DialogEdit.New().ToBytes())]));
        using var module = ModuleFile.Open(path);
        Assert.Null(DialogEdit.NameRefusal(module.Archive, "guard2"));
        Assert.NotNull(DialogEdit.NameRefusal(module.Archive, "guard"));
        Assert.NotNull(DialogEdit.NameRefusal(module.Archive, "Guard"));
        Assert.NotNull(DialogEdit.NameRefusal(module.Archive, ""));
    }

    sealed class TempDir : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ow-dlg-" + Guid.NewGuid().ToString("N"));
        public TempDir() => Directory.CreateDirectory(Path);
        public void Dispose() => Directory.Delete(Path, true);
    }

    [Fact]
    public void A_copied_branch_is_pasted_as_new_lines_and_keeps_the_links_inside_it()
    {
        var (doc, stack) = Sample();
        // Under "bye" a link back to "good" (inside the branch of "yes"), and one to "hello" (outside it).
        stack.Do(DialogEdit.Link(doc, DialogOwner.Reply, 2, 1, "Link")!.Value.Command);
        stack.Do(DialogEdit.Link(doc, DialogOwner.Reply, 2, 0, "Link")!.Value.Command);
        Assert.Equal("hello\n yes\n  good\n   bye\n    ->good\n    ->hello\n no\n  bad\nbusy\n", Shape(doc.Root));

        var branch = DialogEdit.Copy(doc.Root, false, 0)!; // "yes" and what is under it
        Assert.False(branch.Entry);
        Assert.Equal((1, 2, 1), (branch.Entries.Count, branch.Replies.Count, branch.Dropped));
        Assert.Null(DialogEdit.Copy(doc.Root, true, 9));

        // An answer goes under a creature's line, not under the start or another answer.
        Assert.Null(DialogEdit.Paste(doc, DialogOwner.Start, 0, branch, "Paste"));
        Assert.Null(DialogEdit.Paste(doc, DialogOwner.Reply, 1, branch, "Paste"));
        var (command, spot) = DialogEdit.Paste(doc, DialogOwner.Entry, 3, branch, "Paste")!.Value; // under "busy"
        stack.Do(command);
        Assert.Equal(new DialogSpot(DialogOwner.Entry, 3, 0), spot);
        Assert.Equal("hello\n yes\n  good\n   bye\n    ->good\n    ->hello\n no\n  bad\nbusy\n yes\n  good\n   bye\n    ->good\n", Shape(doc.Root));
        Assert.Equal(5, doc.Root.GetList(DialogEdit.Entries).Count);
        Assert.Equal(5, doc.Root.GetList(DialogEdit.Replies).Count);
        // The pasted lines are their own: the copy's link leads to the copy.
        var pastedBye = doc.Root.GetList(DialogEdit.Replies)[4];
        Assert.Equal(4u, pastedBye.GetList("EntriesList")[0].GetUInt("Index"));
        // The branch can be pasted again, and is not changed by having been pasted.
        stack.Do(DialogEdit.Paste(doc, DialogOwner.Entry, 2, branch, "Paste")!.Value.Command);
        Assert.Equal(6, doc.Root.GetList(DialogEdit.Entries).Count);
        stack.Undo();
        stack.Undo();
        Assert.Equal("hello\n yes\n  good\n   bye\n    ->good\n    ->hello\n no\n  bad\nbusy\n", Shape(doc.Root));
    }
}
