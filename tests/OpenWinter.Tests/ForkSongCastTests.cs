using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

public class ForkSongCastTests
{
    [DataFact]
    public void ASingerCastsUnpreparedAndPaysBeyondTheDaysLimit()                      // request 696 G
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Singer");
        var w = f.Server.World;
        var pc = session.Creature!;
        const int Cleric = 2;
        ForkBeholderTests.Table(w, ForkTemplates.Table, "  Label CastMode\n0 Deneir SONG:2\n");
        pc.Classes.Clear();
        pc.Classes.Add(new() { Class = Cleric, Level = 5 });
        pc.Abilities[4] = 16;
        int spell = Enumerable.Range(0, 200).First(s => CreatureRules.SpellLevelFor(w, pc, Cleric, s) == 3);
        Assert.Null(SpellSlots.Find(w, pc, spell, NwRules.MetaNone, Cleric, 0, false));
        pc.Locals.Strings[ForkTemplates.ListLocal] = "Deneir";
        Assert.True(ForkSongCast.Has(w, pc, Cleric));
        var slot = SpellSlots.Find(w, pc, spell, NwRules.MetaNone, Cleric, 0, false);
        Assert.True(slot is { Song: true, SlotLevel: 3 });
        int limit = CreatureRules.SpellSlots(w, pc, Cleric, 3);
        for (int i = 0; i < limit; i++) SpellSlots.Spend(w, pc, slot!);
        Assert.Equal(limit, ForkSongCast.Used(w, pc, 0, 3));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkSongCast.OverLocal));
        SpellSlots.Spend(w, pc, slot!);
        Assert.Equal(1, pc.Locals.Ints[ForkSongCast.OverLocal]);
        ForkSongCast.Rest(pc);
        Assert.Equal(0, ForkSongCast.Used(w, pc, 0, 3));
        pc.Locals.Ints[ForkSongCast.BanLocal] = (int)w.Clock.TotalHours + 24;
        Assert.True(ForkSongCast.Banned(w, pc, 5));
        Assert.False(ForkSongCast.Banned(w, pc, 4));
    }
}
