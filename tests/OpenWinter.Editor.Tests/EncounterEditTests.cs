using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

public sealed class EncounterEditTests
{
    static byte[] A(string s) => Encoding.ASCII.GetBytes(s);

    static GffStruct Encounter()
    {
        var e = new GffStruct();
        e.Set("MaxCreatures", GffType.Int, 4u);
        e.Set("RecCreatures", GffType.Int, 2u);
        return e;
    }

    [Fact]
    public void What_the_file_leaves_out_reads_as_the_game_takes_it()
    {
        var e = Encounter();
        Assert.True(EncounterEdit.IsEncounter(e));
        Assert.False(EncounterEdit.IsEncounter(new GffStruct()));
        var s = EncounterEdit.Read(e);
        Assert.Equal(new EncounterEdit.Settings(2, 2, 4, -1, 60, true, true, true, true), s);
        Assert.Empty(EncounterEdit.Set(e, s, "x"));
    }

    [Fact]
    public void Only_what_differs_is_changed_and_all_of_it_can_be_taken_back()
    {
        var e = Encounter();
        var to = EncounterEdit.Read(e) with { Difficulty = 4, Most = 6, Respawns = 3, Continuous = false, Active = false };
        Assert.Null(EncounterEdit.Refused(to));
        var parts = EncounterEdit.Set(e, to, "Change encounter");
        Assert.Equal(5, parts.Count);
        var stack = new CommandStack();
        stack.Do(new CompositeCommand("Change encounter", parts));
        Assert.Equal(to, EncounterEdit.Read(e));
        Assert.Equal(1u, e.GetUInt("SpawnOption"));
        stack.Undo();
        Assert.Equal(new EncounterEdit.Settings(2, 2, 4, -1, 60, true, true, true, true), EncounterEdit.Read(e));
        Assert.Null(e.Find("SpawnOption"));
        Assert.Null(e.Find("DifficultyIndex"));
    }

    [Fact]
    public void Numbers_that_make_no_encounter_are_refused()
    {
        var ok = new EncounterEdit.Settings(2, 1, 1, -1, 0, true, true, true, true);
        Assert.Null(EncounterEdit.Refused(ok));
        Assert.NotNull(EncounterEdit.Refused(ok with { Difficulty = 5 }));
        Assert.NotNull(EncounterEdit.Refused(ok with { Least = 0 }));
        Assert.NotNull(EncounterEdit.Refused(ok with { Least = 3, Most = 2 }));
        Assert.NotNull(EncounterEdit.Refused(ok with { Respawns = -2 }));
        Assert.NotNull(EncounterEdit.Refused(ok with { ResetTime = -1 }));
    }

    [Fact]
    public void Creatures_are_added_at_the_end_marked_and_removed()
    {
        var e = Encounter();
        var stack = new CommandStack();
        stack.Do(EncounterEdit.Add(e, EncounterEdit.Entry(A("nw_goblina"), 0.5f, 86, false), "Add creature"));
        stack.Do(EncounterEdit.Add(e, EncounterEdit.Entry(A("nw_orca"), 1f, 140, true), "Add creature"));
        var list = EncounterEdit.CreaturesOf(e);
        Assert.Equal(2, list.Count);
        Assert.Equal("nw_orca", Encoding.ASCII.GetString(list[1].GetRaw("ResRef")!));
        Assert.Equal(0.5f, EncounterEdit.Cr(list[0]));
        Assert.Equal(140u, list[1].GetUInt("Appearance"));
        Assert.Equal(1u, list[1].GetUInt(EncounterEdit.Single));

        Assert.Null(EncounterEdit.SetSingle(e, 1, true, "x"));
        Assert.Null(EncounterEdit.SetSingle(e, 2, true, "x"));
        stack.Do(EncounterEdit.SetSingle(e, 0, true, "x")!);
        Assert.Equal(1u, EncounterEdit.CreaturesOf(e)[0].GetUInt(EncounterEdit.Single));

        Assert.Null(EncounterEdit.Remove(e, 5, "x"));
        stack.Do(EncounterEdit.Remove(e, 0, "Remove creature")!);
        Assert.Single(EncounterEdit.CreaturesOf(e));
        stack.Undo();
        Assert.Equal("nw_goblina", Encoding.ASCII.GetString(EncounterEdit.CreaturesOf(e)[0].GetRaw("ResRef")!));
        stack.Undo(); stack.Undo(); stack.Undo();
        Assert.Empty(EncounterEdit.CreaturesOf(e));
        Assert.Null(e.Find(EncounterEdit.Creatures));
    }

    [Fact]
    public void A_creature_moves_up_and_down_and_takes_another_challenge_rating()
    {
        var e = Encounter();
        var stack = new CommandStack();
        foreach (string name in new[] { "a", "b", "c" }) stack.Do(EncounterEdit.Add(e, EncounterEdit.Entry(A(name), 1f, 1, false), "x"));
        string Order() => string.Concat(EncounterEdit.CreaturesOf(e).Select(c => Encoding.ASCII.GetString(c.GetRaw("ResRef")!)));
        Assert.Null(EncounterEdit.Move(e, 0, -1, "x"));
        Assert.Null(EncounterEdit.Move(e, 2, 1, "x"));
        Assert.Null(EncounterEdit.Move(e, 1, 2, "x"));
        stack.Do(EncounterEdit.Move(e, 0, 1, "x")!);
        Assert.Equal("bac", Order());
        stack.Do(EncounterEdit.Move(e, 2, -1, "x")!);
        Assert.Equal("bca", Order());
        stack.Undo(); stack.Undo();
        Assert.Equal("abc", Order());

        Assert.Null(EncounterEdit.SetCr(e, 0, 1f, "x"));
        Assert.Null(EncounterEdit.SetCr(e, 0, -1f, "x"));
        Assert.Null(EncounterEdit.SetCr(e, 0, float.NaN, "x"));
        Assert.Null(EncounterEdit.SetCr(e, 3, 2f, "x"));
        stack.Do(EncounterEdit.SetCr(e, 0, 0.5f, "x")!);
        Assert.Equal(0.5f, EncounterEdit.Cr(EncounterEdit.CreaturesOf(e)[0]));
        stack.Undo();
        Assert.Equal(1f, EncounterEdit.Cr(EncounterEdit.CreaturesOf(e)[0]));
    }
}
