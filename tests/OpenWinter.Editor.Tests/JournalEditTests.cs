using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class JournalEditTests
{
    static GffLocString Loc(string text) => new() { Texts = [new GffLocText { Id = 0, Raw = Encoding.ASCII.GetBytes(text) }] };

    static string TextOf(GffStruct node, string field) => Encoding.ASCII.GetString(((GffLocString)node.Find(field)!.Value).Texts[0].Raw);

    /// <summary>The journal as text: "name[tag]: id text, id text; …".</summary>
    static string Shape(GffStruct root) => string.Join("; ", root.GetList(JournalEdit.Quests).Select(q =>
        $"{TextOf(q, "Name")}[{Encoding.ASCII.GetString(q.GetRaw("Tag")!)}]: " + string.Join(", ", q.GetList(JournalEdit.Entries).Select(e => $"{e.GetUInt("ID")} {TextOf(e, "Text")}"))));

    [Fact]
    public void Quests_and_entries_are_added_moved_and_removed_and_all_of_it_undoes()
    {
        var doc = JournalEdit.New();
        var stack = new CommandStack();
        stack.Do(JournalEdit.AddQuest(doc, Loc("Rats"), "q_rats", "Add quest").Command);
        var (second, at) = JournalEdit.AddQuest(doc, Loc("Thief"), JournalEdit.FreeTag(doc.Root, "q_rats"), "Add quest");
        stack.Do(second);
        Assert.Equal(1, at);
        stack.Do(JournalEdit.AddEntry(doc, 0, Loc("asked"), "Add entry")!.Value.Command);
        stack.Do(JournalEdit.AddEntry(doc, 0, Loc("done"), "Add entry")!.Value.Command);
        Assert.Null(JournalEdit.AddEntry(doc, 5, Loc("x"), "Add entry"));
        Assert.Equal("Rats[q_rats]: 1 asked, 2 done; Thief[q_rats2]: ", Shape(doc.Root));

        // A number given by hand is kept; the next entry goes past the highest.
        stack.Do(new SetFieldCommand(doc.Root.GetList(JournalEdit.Quests)[0].GetList(JournalEdit.Entries)[1], "ID", GffType.Dword, 10u, "Change entry"));
        stack.Do(JournalEdit.AddEntry(doc, 0, Loc("paid"), "Add entry")!.Value.Command);
        Assert.Equal("Rats[q_rats]: 1 asked, 10 done, 11 paid; Thief[q_rats2]: ", Shape(doc.Root));

        var (move, to) = JournalEdit.Move(doc, 0, 2, -2, "Move")!.Value;
        stack.Do(move);
        Assert.Equal(0, to);
        stack.Do(JournalEdit.Move(doc, 0, -1, 1, "Move")!.Value.Command);
        Assert.Null(JournalEdit.Move(doc, 1, -1, 1, "Move"));
        Assert.Equal("Thief[q_rats2]: ; Rats[q_rats]: 11 paid, 1 asked, 10 done", Shape(doc.Root));
        // Struct numbers are the places.
        var rats = doc.Root.GetList(JournalEdit.Quests)[1];
        Assert.Equal(1u, rats.Id);
        Assert.Equal([0u, 1u, 2u], rats.GetList(JournalEdit.Entries).Select(e => e.Id));

        stack.Do(JournalEdit.Remove(doc, 1, 1, "Delete")!);
        Assert.Equal("Thief[q_rats2]: ; Rats[q_rats]: 11 paid, 10 done", Shape(doc.Root));
        stack.Do(JournalEdit.Remove(doc, 0, -1, "Delete")!);
        Assert.Null(JournalEdit.Remove(doc, 0, 7, "Delete"));
        Assert.Equal("Rats[q_rats]: 11 paid, 10 done", Shape(doc.Root));

        // What a save writes reads back the same.
        var back = GffDocument.Load(doc.ToBytes());
        Assert.Equal("JRL ", back.FileType);
        Assert.Equal(Shape(doc.Root), Shape(back.Root));

        while (stack.Undo()) { }
        Assert.Empty(doc.Root.GetList(JournalEdit.Quests));
        while (stack.Redo()) { }
        Assert.Equal("Rats[q_rats]: 11 paid, 10 done", Shape(doc.Root));
    }
}
