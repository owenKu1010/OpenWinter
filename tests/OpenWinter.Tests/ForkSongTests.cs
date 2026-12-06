using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 109: songs kept up over rounds (ForkSongs).</summary>
[Collection("ForkSongs")]
public class ForkSongTests
{
    const int Bard = 1, Wizard = 10, Courage = 0, Burning = 1, Fascinate = 2;

    static (World W, Creature Bard) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var bard = Add(w, area, 45);
        bard.Classes.Add(new CreatureClass { Class = Bard, Level = 5 });
        bard.Skills[11] = 8;                                                     // Perform
        Table(w, ForkSongs.SongTable,
            "   Label     Pool  Feat  Level Perform Concentrate Rounds Linger Range Refrain Script\n" +
            "0  Courage   ****  ****  1     3       0           0      5      30    0       ****\n" +
            "1  Burning   ****  ****  1     14      0           0      0      30    1       ****\n" +
            "2  Fascinate ****  ****  1     3       1           -1     0      90    1       ****");
        return (w, bard);
    }

    static Creature Add(World w, OpenWinter.Game.Areas.Area area, float x)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10, Race = 6, Name = new LocString("Someone") };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    static void Table(World w, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
    }

    [DataFact]
    public void ASongSpendsAUseAndANewOneEndsTheOld()
    {
        var (w, bard) = Make();
        Assert.Equal(5, ForkSongs.Uses(w, bard, ForkSongs.Bardic));
        Assert.Equal(ForkSongs.Started, ForkSongs.Start(w, bard, Courage));
        Assert.Equal(4, ForkSongs.Uses(w, bard, ForkSongs.Bardic));
        Assert.Equal(ForkSongs.AlreadyPlaying, ForkSongs.Start(w, bard, Courage));
        Assert.Equal(ForkSongs.NotAble, ForkSongs.Start(w, bard, Burning));      // Perform 14
        Assert.True(TurnEconomy.Used(bard, TurnEconomy.Standard));

        Assert.Equal(ForkSongs.Started, ForkSongs.Start(w, bard, Fascinate));
        Assert.Equal(new[] { Fascinate }, ForkSongs.Songs(w, bard).Select(s => s.Row));

        // The refrain: a swift action and one more use, while the song plays.
        Assert.Equal(ForkSongs.NoSong, ForkSongs.Refrain(w, bard, Courage));
        Assert.Equal(ForkSongs.Started, ForkSongs.Refrain(w, bard, Fascinate));
        Assert.Equal(2, ForkSongs.Uses(w, bard, ForkSongs.Bardic));
        Assert.Equal(ForkSongs.NotAble, ForkSongs.Refrain(w, bard, Fascinate));   // one swift action a round

        // Combine songs: two at once.
        Table(w, ForkSongs.FeatTable, "   Feat Kind Bonus\n0  " + NwRules.FeatAlertness + "  1  ****");
        bard.Feats.Add(NwRules.FeatAlertness);
        Assert.Equal(ForkSongs.Started, ForkSongs.Start(w, bard, Courage));
        Assert.Equal(new[] { Fascinate, Courage }, ForkSongs.Songs(w, bard).Select(s => s.Row));

        // Casting a spell from a slot ends them.
        ForkSongs.Casting(w, bard);
        Assert.Empty(ForkSongs.Songs(w, bard));
        Assert.Equal(1, ForkSongs.Uses(w, bard, ForkSongs.Bardic));
        Assert.Equal(ForkSongs.Started, ForkSongs.Start(w, bard, Courage));
        Assert.Equal(ForkSongs.NoUses, ForkSongs.Start(w, bard, Fascinate));
    }

    [DataFact]
    public void TheQuickPreludeIsSwiftForASecondSongNotTheFirst()
    {
        var (w, bard) = Make();
        Table(w, ForkSongs.FeatTable, "   Feat Kind Bonus\n0  " + NwRules.FeatAlertness + "  1  ****\n1  40  2  ****");
        bard.Feats.Add(NwRules.FeatAlertness); bard.Feats.Add(40);
        Assert.Equal(ForkSongs.Started, ForkSongs.Start(w, bard, Courage));
        Assert.True(TurnEconomy.Used(bard, TurnEconomy.Standard));                  // the first one takes a standard action
        Assert.False(TurnEconomy.Used(bard, TurnEconomy.Swift));
        OpenWinter.Game.Combat.TurnEconomy.NewRound(bard);
        Assert.Equal(ForkSongs.Started, ForkSongs.Start(w, bard, Fascinate));
        Assert.True(TurnEconomy.Used(bard, TurnEconomy.Swift));                     // the second, while one plays
        Assert.False(TurnEconomy.Used(bard, TurnEconomy.Standard));
    }

    [DataFact]
    public void TheTablesClassRowsCountTheBardicPoolEvenWhenPrc8ResetsTheBardSongsFeat()
    {
        var (w, bard) = Make();
        bard.Feats.Add(NwRules.FeatBardSongs);
        bard.Classes.Add(new CreatureClass { Class = Wizard, Level = 3 });
        Table(w, ForkSongs.PoolTable, "   Pool   Class Feat Uses\n0  BARDIC 1     **** ****\n1  BARDIC 10    **** ****");
        Assert.Equal(8, ForkSongs.Uses(w, bard, ForkSongs.Bardic));              // the table's count (5 + 3), not the feat's
        CreatureRules.AdjustFeatUses(w, bard, NwRules.FeatBardSongs, -100);       // what PRC8's BardSong() does first: down to nothing...
        for (int i = 0; i < 5; i++) CreatureRules.AdjustFeatUses(w, bard, NwRules.FeatBardSongs, 1);   // ...and up to its own five
        Assert.Equal(8, ForkSongs.Uses(w, bard, ForkSongs.Bardic));              // the other class's levels stay
        Assert.Equal(ForkSongs.Started, ForkSongs.Start(w, bard, Courage));
        Assert.Equal(7, ForkSongs.Uses(w, bard, ForkSongs.Bardic));
    }

    [DataFact]
    public void RoundsRunOutAndAHitBreaksAConcentrationSong()
    {
        var (w, bard) = Make();
        ForkSongs.Start(w, bard, Fascinate);
        var song = ForkSongs.Songs(w, bard)[0];
        Assert.Equal(5, song.MaxRounds);                                         // one a song level
        for (int i = 0; i < 5; i++) { song.Next = w.Time - 1; ForkSongs.Poll(w); }
        Assert.Equal(5, song.Round);
        Assert.True(ForkSongs.Playing(w, bard, Fascinate));
        song.Next = w.Time - 1; ForkSongs.Poll(w);
        Assert.False(ForkSongs.Playing(w, bard, Fascinate));

        ForkSongs.Start(w, bard, Fascinate);
        ForkSongs.TookDamage(w, bard, 100);
        Assert.False(ForkSongs.Playing(w, bard, Fascinate));
        ForkSongs.Start(w, bard, Courage);
        ForkSongs.TookDamage(w, bard, 100);                                      // not a concentration song
        Assert.True(ForkSongs.Playing(w, bard, Courage));
    }

    [DataFact]
    public void ListenersInRangeHearAndClassesAddUp()
    {
        var (w, bard) = Make();
        var near = Add(w, bard.Area!, 50);                                       // 5 m
        var far = Add(w, bard.Area!, 60);                                        // 15 m
        Assert.False(ForkSongs.Hears(w, bard, near, Courage));
        ForkSongs.Start(w, bard, Courage);
        Assert.True(ForkSongs.Hears(w, bard, near, Courage));
        Assert.False(ForkSongs.Hears(w, bard, far, Courage));                    // 30 ft
        ForkSongs.Start(w, bard, Fascinate);
        Assert.True(ForkSongs.Hears(w, bard, far, Fascinate));                   // 90 ft

        // Another singing class adds its levels to the song level and the uses.
        bard.Classes.Add(new CreatureClass { Class = Wizard, Level = 3 });
        Table(w, ForkSongs.PoolTable, "   Pool   Class Feat Uses\n0  BARDIC 1     **** ****\n1  BARDIC 10    **** ****\n2  ****   ****  " + NwRules.FeatAlertness + " 4");
        Assert.Equal(8, ForkSongs.Level(w, bard, ForkSongs.Bardic));
        Assert.Equal(6, ForkSongs.Uses(w, bard, ForkSongs.Bardic));              // 8 - the two spent
        bard.Feats.Add(NwRules.FeatAlertness);
        Assert.Equal(10, ForkSongs.Uses(w, bard, ForkSongs.Bardic));
        Assert.Equal(7, ForkSongs.BardSongBonus(w, bard));                       // what the Bard Songs feat gains (PnP)
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, ForkSongs.BardSongBonus(w, bard));
    }

    [DataFact]
    public void ACostColumnSpendsSeveralUsesAndDivAndLevelsShapeThePool()
    {
        var (w, bard) = Make();
        bard.Classes.Add(new CreatureClass { Class = Wizard, Level = 5 });
        Table(w, ForkSongs.PoolTable, "   Pool   Class Feat Uses Div Levels\n0  BARDIC 1     **** **** 1   1\n1  BARDIC 10    **** **** 2   0");
        Assert.Equal(7, ForkSongs.Uses(w, bard, ForkSongs.Bardic));              // 5 + 5/2: the half level counts uses only
        Assert.Equal(5, ForkSongs.Level(w, bard, ForkSongs.Bardic));             // Levels 0: not the song level
        Table(w, ForkSongs.SongTable, "   Label Pool Feat Level Perform Concentrate Rounds Linger Range Refrain Script Cost\n0  Big **** **** 1 3 0 0 0 30 0 **** 3");
        Assert.Equal(ForkSongs.Started, ForkSongs.Start(w, bard, 0));
        Assert.Equal(4, ForkSongs.Uses(w, bard, ForkSongs.Bardic));              // 7 - 3
    }

    [DataFact]
    public void LingeringCanBeLimitedToTheSongsAFeatNames()
    {
        var (w, bard) = Make();
        bard.Feats.Add(424);
        Table(w, ForkSongs.FeatTable, "   Feat Kind Bonus Songs\n0  424 3 4 0");
        ForkSongs.Start(w, bard, Courage);
        Assert.Equal(9, ForkSongs.Songs(w, bard)[0].Linger);                     // 5 + 4
        ForkSongs.Start(w, bard, Fascinate);
        Assert.Equal(0, ForkSongs.Songs(w, bard).Last().Linger);                 // not named: its own 0
    }

    [DataFact]
    public void AFeatCastSongThatHasASpellColumnCountsAsPlayingWithoutSpendingAUse()
    {
        // Request 456 item 26: the original bard songs (a spell cast as a feat) are rows too, found by their Spell
        var (w, bard) = Make();
        Table(w, ForkSongs.SongTable,
            "   Label     Pool  Feat  Level Perform Concentrate Rounds Linger Range Refrain Script Spell\n" +
            "0  Courage   ****  ****  1     3       0           0      5      30    0       ****   411\n" +
            "1  Other     ****  ****  1     3       0           0      0      30    0       ****   ****");
        Assert.True(ForkSongs.Performs(w, bard, 999));                         // not a song's spell: nothing happens
        Assert.Empty(ForkSongs.Songs(w, bard));
        Assert.True(ForkSongs.Performs(w, bard, 411));
        Assert.Equal(new[] { 0 }, ForkSongs.Songs(w, bard).Select(x => x.Row));
        Assert.Equal(5, ForkSongs.Uses(w, bard, ForkSongs.Bardic));              // the feat's own use is the engine's
        Assert.True(ForkSongs.Performs(w, bard, 411));                           // again: still one song
        Assert.Single(ForkSongs.Songs(w, bard));
        ForkSongs.Casting(w, bard);
        Assert.Empty(ForkSongs.Songs(w, bard));                                  // a spell from a slot ends it as any song
        bard.Effects.Add(new OpenWinter.Game.Scripting.Effect { Type = OpenWinter.Game.Combat.CombatK.EffectSilence });
        Assert.False(ForkSongs.Performs(w, bard, 411));                          // a silenced singer can't
    }

    [DataFact]
    public void AnOriginalSongWithAScriptGetsTheStartAndStopEventsUnderTabletopRulesOnly()
    {
        // Request 456 item 49: a fork_song row with a Spell column and a Script runs it with OW_SONG_EVENT 1 at the start and 3 at the stop
        var (w, bard) = Make();
        w.EnableScripts();
        var code = NssCompiler.Compile("void main(){ int e = GetLocalInt(OBJECT_SELF, \"OW_SONG_EVENT\"); object m = GetModule(); SetLocalInt(m, \"EV\" + IntToString(e), GetLocalInt(m, \"EV\" + IntToString(e)) + 1); SetLocalInt(m, \"ROW\", GetLocalInt(OBJECT_SELF, \"OW_SONG_ROW\")); }",
            "pev_song", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("pev_song", new NcsProgram("pev_song", code!));
        Table(w, ForkSongs.SongTable,
            "   Label     Pool  Feat  Level Perform Concentrate Rounds Linger Range Refrain Script    Spell\n" +
            "0  Courage   ****  ****  1     3       0           0      0      30    0       ****      ****\n" +
            "1  Original  ****  ****  1     3       0           0      0      30    0       pev_song  411");
        int Count(int e) => w.Module.Locals.Ints.GetValueOrDefault("EV" + e);
        Assert.True(ForkSongs.Performs(w, bard, 411));
        Assert.Equal((1, 0, 1), (Count(1), Count(3), w.Module.Locals.Ints["ROW"]));   // started once, on the row
        Assert.True(ForkSongs.Performs(w, bard, 411));                                 // still the same song: no second start
        Assert.Equal(1, Count(1));
        Assert.True(ForkSongs.Stop(w, bard, 1));
        Assert.Equal((1, 1), (Count(1), Count(3)));                                    // stopped once

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;                    // classic: no song state, no events
        Assert.True(ForkSongs.Performs(w, bard, 411));
        Assert.Empty(ForkSongs.Songs(w, bard));
        Assert.Equal((1, 1), (Count(1), Count(3)));
    }
}
