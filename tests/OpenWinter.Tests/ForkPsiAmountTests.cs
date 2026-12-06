using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 197: another creature's manifester level, how long a creature has been dead, an amount entered for a power.</summary>
public class ForkPsiAmountTests
{
    const int Psion = 4, Feedback = 102, Revive = 107;

    static (World W, OpenWinter.Game.Areas.Area Area, Creature Pc) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var source = new MemorySource("psi amount");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_psionics", $" Class Book Powers Ability\n0 {Psion} t_book t_powers INT\n");
        Table("t_book", " PowersKnown MaxPowerLevel PowerPoints\n0 3 1 2\n1 5 1 6\n2 7 2 11\n3 9 2 17\n4 11 3 25\n5 13 3 35\n");
        Table("t_powers", $" Label Level FeatID RealSpellID\n0 feedback 1 100 {Feedback}\n1 revive 1 101 {Revive}\n");
        Table("fork_powers", $" Spell Script Augment AmountMin AmountMax Split\n0 {Feedback} a 0 1 ML 1\n1 {Revive} b 0 **** **** ****\n");
        rm.AddFirst(source);
        var w = new World(rm);
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        var pc = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, BaseHitPoints = 30, Race = 6, Name = new LocString("Seer") };
        for (int i = 0; i < 6; i++) pc.Abilities[i] = 14;
        pc.Abilities[NwRules.AbilityInt] = 18;
        var cls = new CreatureClass { Class = Psion, Level = 5 };
        cls.KnownSpells[1].AddRange(new[] { Feedback, Revive });
        pc.Classes.Add(cls);
        w.AddToArea(pc, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        return (w, area, pc);
    }

    [DataFact]
    public void TheHighestManifesterLevelOfACreature()
    {
        var (w, area, pc) = Make();
        Assert.Equal(5, ForkPsionics.HighestManifesterLevel(w, pc));
        var plain = new Creature { RulesInitialised = true, CurrentHitPoints = 5, MaxHitPoints = 5, Race = 6 };
        plain.Classes.Add(new CreatureClass { Class = 0, Level = 7 });
        w.AddToArea(plain, area, new(32, 15, 0), 0, exact: true, enterEvent: false);
        Assert.Equal(0, ForkPsionics.HighestManifesterLevel(w, plain));
    }

    [DataFact]
    public void ADeadCreatureCountsTheRoundsSinceItDied()
    {
        var (w, area, pc) = Make();
        var victim = new Creature { RulesInitialised = true, CurrentHitPoints = 5, MaxHitPoints = 5, BaseHitPoints = 5, Race = 6 };
        w.AddToArea(victim, area, new(33, 15, 0), 0, exact: true, enterEvent: false);
        Assert.Equal(-1, HitPoints.DeadRounds(w, victim));
        HitPoints.Kill(w, victim, pc.Id);
        Assert.True(victim.IsDead);
        Assert.Equal(0, HitPoints.DeadRounds(w, victim));
        w.SkipTime(13);
        Assert.Equal(2, HitPoints.DeadRounds(w, victim));
        victim.IsDead = false;                                                    // raised
        Assert.Equal(-1, HitPoints.DeadRounds(w, victim));
    }

    [DataFact]
    public void ABurnSplitAcrossAbilitiesIsKeptOnlyWhenItFits()
    {
        var (w, area, pc) = Make();
        Assert.True(ForkPsionics.CanSplit(w, Feedback));
        Assert.False(ForkPsionics.CanSplit(w, Revive));
        ForkPsionics.SetAmount(pc, Feedback, 4);
        ForkPsionics.SetSplit(pc, Feedback, "0,0,0,2,1,1");                         // 4 burned from Int, Wis, Cha
        Assert.Equal("0,0,0,2,1,1", ForkPsionics.SplitOf(w, pc, Feedback, 5));
        ForkPsionics.SetSplit(pc, Feedback, "0,0,0,2,1,0");                         // adds up to 3, not 4
        Assert.Equal("", ForkPsionics.SplitOf(w, pc, Feedback, 5));
        ForkPsionics.SetSplit(pc, Feedback, "1,0,0,1,1,1");                         // burns the one raised (Str: the choice's tens digit 0)
        Assert.Equal("", ForkPsionics.SplitOf(w, pc, Feedback, 5));
        ForkPsionics.SetSplit(pc, Feedback, "");
        Assert.Equal("", ForkPsionics.SplitOf(w, pc, Feedback, 5));
    }

    [DataFact]
    public void APowerIsManifestedWithTheAmountEnteredWithinItsBounds()
    {
        var (w, _, pc) = Make();
        Assert.Null(ForkPsionics.AmountRange(w, Revive, 5));
        Assert.Equal((1, 5), ForkPsionics.AmountRange(w, Feedback, 5));
        Assert.Equal(1, ForkPsionics.FindPowerOf(w, pc, Psion, Feedback)!.Amount);   // none entered: the least
        ForkPsionics.SetAmount(pc, Feedback, 4);
        var power = ForkPsionics.FindPowerOf(w, pc, Psion, Feedback)!;
        Assert.Equal(4, power.Amount);
        ForkPsionics.Publish(w, pc, power);
        Assert.Equal(4, pc.Locals.Ints["OW_PSI_AMOUNT"]);
        ForkPsionics.SetAmount(pc, Feedback, 40);                                  // past the manifester level
        Assert.Equal(5, ForkPsionics.FindPowerOf(w, pc, Psion, Feedback)!.Amount);
        Assert.Equal(0, ForkPsionics.FindPowerOf(w, pc, Psion, Revive)!.Amount);
    }
}
