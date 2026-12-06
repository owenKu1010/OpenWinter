using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Requests 239, 244 and 245: feats and powers taken or lent for a while and powers forgotten for good; psionic
/// creatures pooling their points behind a conductor; a personality parasite manifesting its host's powers.
/// </summary>
public class ForkPowerTheftTests
{
    const int Psion = 4, MageArmor = 102, Missile = 107, Haste = 78, Talent = 5, Other = 6;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int maxLevelAtFive = 2)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World; w.EnableScripts();
        var source = new MemorySource("fork power theft");
        void Table(string name, string text) =>
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        Table("fork_psionics", $"  Class Book   Powers   Ability\n0 {Psion}     t_book t_powers INT\n");
        Table("t_book", $"  Level PowersKnown MaxPowerLevel PowerPoints\n0 1 3 1 2\n1 2 5 1 6\n2 3 7 2 11\n3 4 9 2 17\n4 5 11 {maxLevelAtFive} 25\n");
        Table("t_powers", $"  Label Level FeatID RealSpellID\n0 armor 1 100 {MageArmor}\n1 missile 1 101 {Missile}\n2 haste 3 102 {Haste}\n");
        Table("fork_powers", $"  Spell Script Augment\n0 {MageArmor} nw_s0_magearm 0\n1 {Missile} nw_s0_magmiss 0\n2 {Haste} nw_s0_haste 0\n");
        Table("fork_featkind", $"  Feat Kind\n0 {Talent} PSIONIC\n1 {Other} METAPSIONIC\n2 7 GENERAL\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        Make(w, pc);
        pc.Actions.Clear();
        return (f, w, pc);
    }

    static void Make(World w, Creature c)
    {
        c.Abilities[NwRules.AbilityInt] = 18;
        c.Race = 6;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = Psion, Level = 5 });
        CreatureRules.EnsureInit(w, c);
        c.Classes[0].KnownSpells[1].Add(MageArmor);
    }

    static Creature Second(World w, Creature pc, float metres = 2)
    {
        var c = new Creature { Tag = "second", CurrentHitPoints = 30, MaxHitPoints = 30 };
        w.Register(c);
        Make(w, c);
        w.AddToArea(c, pc.Area!, pc.Position + new Vector3(metres, 0, 0), 0, exact: true, enterEvent: false);
        return c;
    }

    static Effect Tagged(Creature c, string tag, uint creator = GameObject.InvalidId)
    {
        var e = new Effect { Tag = tag, Creator = creator };
        c.Effects.Add(e);
        return e;
    }

    // ------------------------------------------------------------------ 239

    [DataFact]
    public void ATaggedEffectTakesAFeatAwayForAsLongAsItLasts()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        pc.Feats.Add(Talent);
        pc.Feats.Add(Other);
        Assert.Equal(new[] { Talent }, ForkPowerTheft.FeatsOfKind(w, pc, "PSIONIC"));
        Assert.Equal(new[] { Talent, Other }, ForkPowerTheft.FeatsOfKind(w, pc, "psionic|METAPSIONIC"));
        var e = Tagged(pc, "OW_FEAT_LOSS:" + Talent);
        Assert.False(CreatureRules.HasFeat(w, pc, Talent));
        Assert.True(CreatureRules.HasFeat(w, pc, Other));
        Assert.Equal(new[] { Other }, ForkPowerTheft.FeatsOfKind(w, pc, "PSIONIC|METAPSIONIC"));
        pc.Effects.Remove(e);
        Assert.True(CreatureRules.HasFeat(w, pc, Talent));
        Tagged(pc, "OW_FEAT_LOSS");                                    // no feat stated: nothing is taken
        Tagged(pc, "OW_FEAT_LOSSES:" + Talent);
        Assert.True(CreatureRules.HasFeat(w, pc, Talent));
    }

    [DataFact]
    public void ATaggedEffectKeepsAKnownPowerFromBeingManifested()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.NotNull(ForkPsionics.FindPowerOf(w, pc, Psion, MageArmor));
        var e = Tagged(pc, "OW_POWER_LOSS:" + MageArmor);
        Assert.Null(ForkPsionics.FindPowerOf(w, pc, Psion, MageArmor));
        Assert.Equal(1, ForkPowerTheft.LevelOf(w, pc, MageArmor));     // still known
        pc.Effects.Remove(e);
        Assert.NotNull(ForkPsionics.FindPowerOf(w, pc, Psion, MageArmor));
    }

    [DataFact]
    public void ALentPowerIsManifestedOnceEvenAboveTheLevelTheClassReaches()
    {
        var (f, w, pc) = Setup(maxLevelAtFive: 2); using var _ = f;
        Assert.Null(ForkPsionics.FindPowerOf(w, pc, Psion, Haste));
        Tagged(pc, "OW_POWER_LENT:" + Haste);                          // level 3 by the class's list, above its 2
        var slot = ForkPsionics.FindPowerOf(w, pc, Psion, Haste)!;
        Assert.Equal((3, 5, Haste), (slot.SpellLevel, slot.Points, slot.LentPower));
        Assert.Contains(Haste, ForkPsionics.UsableExtraPowers(w, pc));
        Assert.Equal(-1, ForkPowerTheft.LevelOf(w, pc, Haste));        // lent, not learnt
        ForkPsionics.Publish(w, pc, slot);                             // manifested: the loan is over
        Assert.Null(ForkPsionics.FindPowerOf(w, pc, Psion, Haste));
        Assert.Empty(ForkPowerTheft.Lent(pc));

        Tagged(pc, $"OW_POWER_LENT:{Haste}:1");                        // the level may be stated
        Assert.Equal((1, 1), (ForkPsionics.FindPowerOf(w, pc, Psion, Haste)!.SpellLevel, ForkPsionics.FindPowerOf(w, pc, Psion, Haste)!.Points));
        Tagged(pc, $"OW_POWER_LENT:{MageArmor}");                      // a power it knows anyway is its own
        Assert.Equal(-1, ForkPsionics.FindPowerOf(w, pc, Psion, MageArmor)!.LentPower);
    }

    [DataFact]
    public void LearntPowersAreListedAndForgottenForGood()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        pc.Classes[0].KnownSpells[1].Add(Missile);
        pc.Classes[0].KnownSpells[2].Add(Haste);
        Assert.Equal(new[] { MageArmor, Missile, Haste }, ForkPowerTheft.Known(w, pc).Select(p => p.Spell));
        Assert.Equal(2, ForkPowerTheft.LevelOf(w, pc, Haste));
        Assert.Empty(ForkPowerTheft.Forget(w, pc, 3, 1));              // none of that level
        Assert.Equal(new[] { Haste }, ForkPowerTheft.Forget(w, pc, 2, 5));
        Assert.Equal(new[] { Missile }, ForkPowerTheft.Forget(w, pc, 0, 1, n => n - 1));
        Assert.Equal(new[] { MageArmor }, pc.Classes[0].KnownSpells.SelectMany(l => l));
        Assert.Null(ForkPsionics.FindPowerOf(w, pc, Psion, Missile));
    }

    // ------------------------------------------------------------------ 244

    [DataFact]
    public void MembersPourPointsIntoAPoolTheirConductorManifestsFrom()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var other = Second(w, pc);
        other.Classes[0].KnownSpells[1].Add(Missile);
        int mine = ForkPsionics.PointsLeft(w, pc), theirs = ForkPsionics.PointsLeft(w, other);
        Assert.Equal(ForkMetaconcert.TooFewPoints, ForkMetaconcert.Join(w, pc, other, theirs + 1, 60));
        Assert.Equal(ForkMetaconcert.Joined, ForkMetaconcert.Join(w, pc, pc, 3, 60));
        Assert.Equal(ForkMetaconcert.Joined, ForkMetaconcert.Join(w, pc, other, 4, 60));
        Assert.Equal((7, 2), (ForkMetaconcert.Pool(w, pc), ForkMetaconcert.Count(pc)));
        Assert.Equal(theirs - 4, ForkPsionics.PointsLeft(w, other));
        Assert.Equal(mine - 3 + 7, ForkPsionics.PointsLeft(w, pc));
        Assert.Same(pc, ForkMetaconcert.ConductorOf(w, other));
        Assert.Equal(2, ForkPsionics.DcBonus(pc));                     // +1 a member to its powers' DCs
        Assert.Equal(0, ForkPsionics.DcBonus(other));
        Assert.Equal(2, ForkMetaconcert.SaveBonus(w, pc, Missile));    // and to its saves against powers
        Assert.Equal(0, ForkMetaconcert.SaveBonus(w, pc, 0));
        Assert.NotNull(ForkPsionics.FindPowerOf(w, pc, Psion, Missile));   // the conductor knows the members' powers
        Assert.Null(ForkPsionics.FindPowerOf(w, other, Psion, Haste));

        Assert.True(ForkPsionics.Spend(w, pc, 5));                     // from the pool first
        Assert.Equal((2, mine - 3 + 2), (ForkMetaconcert.Pool(w, pc), ForkPsionics.PointsLeft(w, pc)));
        Assert.Equal(ForkMetaconcert.Elsewhere, ForkMetaconcert.Join(w, other, pc, 0, 60));

        Assert.True(ForkMetaconcert.Leave(w, other));                  // leaves early with pool / members
        Assert.Equal((1, 1), (ForkMetaconcert.Pool(w, pc), ForkMetaconcert.Count(pc)));
        Assert.Equal(theirs - 4 + 1, ForkPsionics.PointsLeft(w, other));
        Assert.Null(ForkPsionics.FindPowerOf(w, pc, Psion, Missile));
        Assert.True(ForkMetaconcert.Leave(w, pc));
        Assert.Equal((0, 0, mine - 3 + 1), (ForkMetaconcert.Pool(w, pc), ForkMetaconcert.Count(pc), ForkPsionics.PointsLeft(w, pc)));
        Assert.False(ForkMetaconcert.Leave(w, pc));
    }

    [DataFact]
    public void AGroupOfTwoOrMoreMovesAtTenFeetAndItsConductorSharesTheExperienceCost()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var other = Second(w, pc);
        int alone = CreatureRules.LandSpeedFeet(w, pc);
        Assert.True(alone > ForkMetaconcert.GroupSpeedFeet);
        ForkMetaconcert.Join(w, pc, pc, 3, 60);
        Assert.Equal(alone, CreatureRules.LandSpeedFeet(w, pc));                 // a concert of one is no group
        Assert.Null(ForkMetaconcert.SpeedCapFeet(w, pc));
        ForkMetaconcert.Join(w, pc, other, 4, 60);
        Assert.Equal(10, CreatureRules.LandSpeedFeet(w, pc));                    // the whole group at 10 feet
        Assert.Equal(10, CreatureRules.LandSpeedFeet(w, other));
        Assert.Same(pc, ForkMetaconcert.MemberAt(w, other, 0));
        Assert.Same(other, ForkMetaconcert.MemberAt(w, pc, 1));
        Assert.Null(ForkMetaconcert.MemberAt(w, pc, 2));

        int floorPc = CreatureRules.XPForLevel(w, Math.Max(1, pc.TotalLevel)), floorOther = CreatureRules.XPForLevel(w, Math.Max(1, other.TotalLevel));
        pc.Experience = floorPc + 100; other.Experience = floorOther + 100;
        Assert.Equal(61, ForkMetaconcert.SpendXp(w, other, 61));                 // 30 each, the conductor the odd one
        Assert.Equal((floorPc + 100 - 31, floorOther + 100 - 30), (pc.Experience, other.Experience));
        Assert.Equal(-1, ForkMetaconcert.SpendXp(w, pc, 1000));                  // one would lose a level: nothing is spent
        Assert.Equal((floorPc + 100 - 31, floorOther + 100 - 30), (pc.Experience, other.Experience));

        Assert.True(ForkMetaconcert.Leave(w, other));
        Assert.Equal(alone, CreatureRules.LandSpeedFeet(w, pc));                 // back to its own speed
        Assert.Equal(0, ForkMetaconcert.SpendXp(w, pc, 10));                     // a concert of one pays nothing here
    }

    [DataFact]
    public void WhenTheConductorsEffectEndsWhatIsLeftIsDividedAndItTakesTheRemainder()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var other = Second(w, pc);
        int mine = ForkPsionics.PointsLeft(w, pc), theirs = ForkPsionics.PointsLeft(w, other);
        ForkMetaconcert.Join(w, pc, pc, 5, 60);
        ForkMetaconcert.Join(w, pc, other, 2, 60);
        var mark = pc.Effects.Single(e => e.Strings[3] != null && e.Strings[3].StartsWith(ForkMetaconcert.Mark));
        w.System<EffectSystem>().Remove(pc, mark);
        Assert.Equal(0, ForkMetaconcert.Count(pc));
        Assert.Null(ForkMetaconcert.ConductorOf(w, other));
        Assert.DoesNotContain(other.Effects, e => e.Strings[3] != null && e.Strings[3].StartsWith(ForkMetaconcert.Mark));
        // 7 among two: 3 each and the remainder to the conductor; no one comes out above its own most (the member gave 2).
        Assert.Equal((theirs, mine - 5 + 4), (ForkPsionics.PointsLeft(w, other), ForkPsionics.PointsLeft(w, pc)));
    }

    [DataFact]
    public void AMemberTooFarAwayIsOutAndTheClassicRulesHaveNoConcert()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var far = Second(w, pc, 8);                                    // more than 20 feet
        Assert.Equal(ForkMetaconcert.TooFar, ForkMetaconcert.Join(w, pc, far, 2, 60));
        var other = Second(w, pc);
        int theirs = ForkPsionics.PointsLeft(w, other);
        Assert.Equal(ForkMetaconcert.Joined, ForkMetaconcert.Join(w, pc, other, 4, 60));
        Assert.Equal(2, ForkMetaconcert.Count(pc));                    // the conductor is in it from the first
        other.Position = pc.Position + new Vector3(8, 0, 0);
        Assert.Equal(2, ForkMetaconcert.Pool(w, pc));                  // it left with 4 / 2
        Assert.Equal((1, theirs - 2), (ForkMetaconcert.Count(pc), ForkPsionics.PointsLeft(w, other)));
        ForkMetaconcert.Leave(w, pc);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(ForkMetaconcert.Classic, ForkMetaconcert.Join(w, pc, pc, 1, 60));
    }

    // ------------------------------------------------------------------ 245

    [DataFact]
    public void AParasiteManifestsTheHostsLowPowersAgainstIt()
    {
        var (f, w, pc) = Setup(maxLevelAtFive: 4); using var _ = f;
        var maker = Second(w, pc);
        pc.Classes[0].KnownSpells[1].Add(Missile);
        pc.Classes[0].KnownSpells[2].Add(Haste);
        Assert.Equal(-1, ForkParasite.Act(w, pc));                     // no parasite
        var seen = new List<(int Spell, GameObject On)>();
        w.System<ForkParasite>().Manifested = (_, spell, on) => seen.Add((spell, on));
        var e = Tagged(pc, "OW_PSI_PARASITE", maker.Id);
        int points = ForkPsionics.PointsLeft(w, pc);
        Assert.Equal(Missile, ForkParasite.Act(w, pc));                // level 4 - 3: the hostile one, on the host
        Assert.Equal((Missile, (GameObject)pc), seen[^1]);
        Assert.Equal(points - 1, ForkPsionics.PointsLeft(w, pc));
        Assert.Empty(pc.Actions);

        e.Tag = "OW_PSI_PARASITE:2";                                   // up to level 2: haste, on the one who sent it
        Assert.Equal(Haste, ForkParasite.Act(w, pc));
        Assert.Equal((Haste, (GameObject)maker), seen[^1]);
        e.Creator = GameObject.InvalidId;                              // no one to help: the best it can turn on the host
        Assert.Equal(Missile, ForkParasite.Act(w, pc));

        seen.Clear();
        var sys = w.System<ForkParasite>();
        for (int second = 0; second < 5; second++) sys.Step(1f);
        Assert.Empty(seen);
        sys.Step(1f);                                                  // once a round
        Assert.Single(seen);
        for (int second = 0; second < 6; second++) sys.Step(1f);
        Assert.Equal(2, seen.Count);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(-1, ForkParasite.Act(w, pc));
    }
}
