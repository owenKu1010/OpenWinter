using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class FactionEditTests
{
    static GffDocument Standard(bool players)
    {
        var root = new GffStruct { Id = 0xFFFFFFFF };
        var factions = new List<GffStruct>();
        var reps = new List<GffStruct>();
        string[] names = ["PC", "Hostile", "Commoner", "Merchant", "Defender"];
        for (int i = 0; i < names.Length; i++)
        {
            var f = new GffStruct { Id = (uint)i };
            f.Set(FactionEdit.Name, GffType.String, Encoding.ASCII.GetBytes(names[i]));
            f.Set(FactionEdit.Global, GffType.Word, i == 0 ? 0u : 1u);
            f.Set(FactionEdit.Parent, GffType.Dword, i < 2 ? FactionEdit.NoParent : 0u);
            factions.Add(f);
        }
        for (int seen = 0; seen < 5; seen++)
            for (int seer = players ? 0 : 1; seer < 5; seer++)
            {
                var r = new GffStruct { Id = (uint)reps.Count };
                r.Set(FactionEdit.Seen, GffType.Dword, (uint)seen);
                r.Set(FactionEdit.Seer, GffType.Dword, (uint)seer);
                r.Set(FactionEdit.Rep, GffType.Dword, seen == seer ? 100u : seen == 1 || seer == 1 ? 0u : 50u + (uint)seen);
                reps.Add(r);
            }
        root.Set(FactionEdit.Factions, GffType.List, factions);
        root.Set(FactionEdit.Reps, GffType.List, reps);
        return new GffDocument { FileType = "FAC ", Root = root };
    }

    [Fact]
    public void A_feeling_is_set_within_bounds_and_made_where_the_file_left_it_out()
    {
        var doc = Standard(players: false);
        var root = doc.Root;
        Assert.True(FactionEdit.IsFactions(root));
        Assert.Equal(52, FactionEdit.Feeling(root, 2, 3));
        Assert.Null(FactionEdit.Feeling(root, 2, 0));
        Assert.Null(FactionEdit.SetFeeling(root, 2, 3, 52, "x"));
        Assert.Null(FactionEdit.SetFeeling(root, 2, 3, 101, "x"));
        Assert.Null(FactionEdit.SetFeeling(root, 2, 9, 10, "x"));
        var stack = new CommandStack();
        stack.Do(FactionEdit.SetFeeling(root, 2, 3, 0, "x")!);
        Assert.Equal(0, FactionEdit.Feeling(root, 2, 3));
        int lines = root.GetList(FactionEdit.Reps).Count;
        stack.Do(FactionEdit.SetFeeling(root, 2, 0, 80, "x")!);
        Assert.Equal(80, FactionEdit.Feeling(root, 2, 0));
        Assert.Equal((uint)lines, root.GetList(FactionEdit.Reps)[^1].Id);
        while (stack.Undo()) { }
        Assert.Equal(52, FactionEdit.Feeling(root, 2, 3));
        Assert.Equal(lines, root.GetList(FactionEdit.Reps).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_new_faction_feels_as_its_parent_does_and_only_the_last_one_goes(bool players)
    {
        var doc = Standard(players);
        var stack = new CommandStack();
        Assert.Null(FactionEdit.Add(doc, [], 2, "x"));
        Assert.Null(FactionEdit.Add(doc, "Wolves"u8.ToArray(), 7, "x"));
        var (add, at) = FactionEdit.Add(doc, "Wolves"u8.ToArray(), 2, "x")!.Value;
        stack.Do(add);
        Assert.Equal(5, at);
        var read = GffDocument.Load(doc.ToBytes()).Root;
        var wolves = FactionEdit.FactionsOf(read)[5];
        Assert.Equal((5u, 2u, 1u, "Wolves"), (wolves.Id, wolves.GetUInt(FactionEdit.Parent), wolves.GetUInt(FactionEdit.Global), Encoding.ASCII.GetString(wolves.GetRaw(FactionEdit.Name)!)));
        Assert.Equal(100, FactionEdit.Feeling(read, 5, 5));
        Assert.Equal(FactionEdit.Feeling(read, 2, 3), FactionEdit.Feeling(read, 5, 3)); // the merchants see it as they see commoners
        Assert.Equal(FactionEdit.Feeling(read, 3, 2), FactionEdit.Feeling(read, 3, 5));
        Assert.Equal(0, FactionEdit.Feeling(read, 5, 1));
        Assert.Equal(players ? 52 : null, FactionEdit.Feeling(read, 5, 0));
        Assert.Equal(50, FactionEdit.Feeling(read, 0, 5));
        var reps = read.GetList(FactionEdit.Reps);
        Assert.Equal(Enumerable.Range(0, reps.Count).Select(i => (uint)i), reps.Select(r => r.Id));

        var (lone, second) = FactionEdit.Add(doc, "Ghosts"u8.ToArray(), -1, "x")!.Value;
        stack.Do(lone);
        Assert.Equal((6, 50, FactionEdit.NoParent), (second, FactionEdit.Feeling(doc.Root, 6, 5), FactionEdit.FactionsOf(doc.Root)[6].GetUInt(FactionEdit.Parent)));

        Assert.Null(FactionEdit.Rename(doc.Root, 6, "Ghosts"u8.ToArray(), "x"));
        Assert.Null(FactionEdit.Rename(doc.Root, 6, [], "x"));
        stack.Do(FactionEdit.Rename(doc.Root, 6, "Shades"u8.ToArray(), "x")!);

        Assert.False(FactionEdit.CanRemove(doc.Root, 5)); // not the last
        Assert.Null(FactionEdit.Remove(doc, 5, "x"));
        stack.Do(FactionEdit.Remove(doc, 6, "x")!);
        Assert.Equal(6, FactionEdit.FactionsOf(doc.Root).Count);
        Assert.DoesNotContain(doc.Root.GetList(FactionEdit.Reps), r => r.GetUInt(FactionEdit.Seen) == 6 || r.GetUInt(FactionEdit.Seer) == 6);
        stack.Do(FactionEdit.Remove(doc, 5, "x")!);
        Assert.False(FactionEdit.CanRemove(doc.Root, 4)); // every module starts with it
        Assert.Equal(players ? 25 : 20, doc.Root.GetList(FactionEdit.Reps).Count);

        while (stack.Undo()) { }
        Assert.Equal(5, FactionEdit.FactionsOf(doc.Root).Count);
        while (stack.Redo()) { }
        Assert.Equal(5, FactionEdit.FactionsOf(doc.Root).Count);
    }
}
