using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// The fork's own psionics, first stage (tabletop rules only): power points, manifester level with the prestige
/// classes that advance it, and powers known. The tables here are made up; three stock classes stand in.
/// </summary>
public class PsionicsTests
{
    const int Prestige = 0, Psion = 4, Warrior = 8;        // barbarian, fighter, rogue as stand-ins
    const int PowerA = 1, PowerB = 2, PowerHigh = 3;

    static void Table(MemorySource s, string name, string text) =>
        s.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(bool tables = true)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        var source = new MemorySource("fork psionics");
        if (tables)
        {
            Table(source, "fork_psionics", $"  Class Book    Powers   Ability\n0 {Psion}    t_book  t_powers INT\n1 {Warrior}    t_book  t_powers WIS\n");
            // class level 1..6: powers known, highest power level, power points a day
            Table(source, "t_book", "  Level PowersKnown MaxPowerLevel PowerPoints\n0 1 3 1 2\n1 2 5 1 6\n2 3 7 2 11\n3 4 9 2 17\n4 5 11 3 25\n5 6 13 3 35\n");
            Table(source, "t_powers", $"  Label Level FeatID RealSpellID\n0 head 3 **** ****\n1 a 1 100 {PowerA}\n2 b 1 101 {PowerB}\n3 c 2 102 {PowerHigh}\n4 sub 1 **** 9\n");
        }
        // classes.2da with the progression column: the prestige stand-in advances from its second level on
        var lines = Encoding.Latin1.GetString(w.Resources.Read("classes", ResType.TwoDA)!).Replace("\r", "").Split('\n').ToList();
        int header = lines.FindIndex(1, l => l.Contains("HitDie"));
        for (int i = header; i < lines.Count; i++)
            if (lines[i].Trim().Length > 0)
                lines[i] = lines[i].TrimEnd() + " " + (i == header ? "PsiCastProg" : lines[i].TrimStart().StartsWith($"{Prestige} ") ? "0111111111" : "****");
        source.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.Latin1.GetBytes(string.Join("\r\n", lines)));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = 18; pc.Abilities[NwRules.AbilityWis] = 14;
        pc.Race = 6;                                            // human: no ability adjustments
        Levels(pc, (Psion, 1));
        return (f, w, pc);
    }

    static void Levels(Creature pc, params (int Class, int Level)[] classes)
    {
        pc.Classes.Clear();
        foreach (var (c, l) in classes) pc.Classes.Add(new CreatureClass { Class = c, Level = l });
    }

    static void Classic(World w) => w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;

    [DataFact]
    public void TheSystemIsOnlyForTheTabletopRulesAndNeedsItsTable()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.True(ForkPsionics.IsManifester(w, Psion));
        Classic(w);
        Assert.False(ForkPsionics.IsManifester(w, Psion));       // the classic rules keep PRC8's psionics
        Assert.Equal(0, ForkPsionics.MaxPoints(w, pc));
        var (g, w2, _) = Setup(tables: false); using var __ = g;
        Assert.False(ForkPsionics.IsManifester(w2, Psion));
    }

    [DataFact]
    public void PowerPointsAreTheClassTablePlusHalfTheAbilityModifierPerLevel()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.Equal(2 + 2, ForkPsionics.MaxPoints(w, pc));      // Int 18: +4 x 1 / 2
        Levels(pc, (Psion, 3));
        Assert.Equal(11 + 6, ForkPsionics.MaxPoints(w, pc));
        Levels(pc, (Psion, 3), (Warrior, 1));                    // each manifesting class adds its own
        Assert.Equal(11 + 6 + 2 + 1, ForkPsionics.MaxPoints(w, pc));
    }

    [DataFact]
    public void PointsAreSpentAndComeBackWithRest()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Levels(pc, (Psion, 3));
        Assert.True(ForkPsionics.Spend(w, pc, 5));
        Assert.Equal(12, ForkPsionics.PointsLeft(w, pc));
        Assert.False(ForkPsionics.Spend(w, pc, 13));             // not enough: nothing is taken
        Assert.Equal(12, ForkPsionics.PointsLeft(w, pc));
        CreatureRules.RestoreSpells(w, pc);
        Assert.Equal(17, ForkPsionics.PointsLeft(w, pc));
    }

    [DataFact]
    public void APrestigeClassRaisesTheManifesterLevelOfOneBaseClass()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Levels(pc, (Psion, 3), (Prestige, 3));                   // "011": two of its three levels count
        Assert.Equal(5, ForkPsionics.ManifesterLevel(w, pc, Psion));
        Assert.Equal(25 + 4 * 5 / 2, ForkPsionics.MaxPoints(w, pc));
        Levels(pc, (Psion, 2), (Warrior, 3), (Prestige, 3));     // the higher base class gets it unless chosen
        Assert.Equal(5, ForkPsionics.ManifesterLevel(w, pc, Warrior));
        ForkPsionics.ChooseAdvance(pc, Prestige, Psion);
        Assert.Equal(4, ForkPsionics.ManifesterLevel(w, pc, Psion));
        Assert.Equal(3, ForkPsionics.ManifesterLevel(w, pc, Warrior));
    }

    [DataFact]
    public void AbilityScoreCapsThePowerLevel()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Levels(pc, (Psion, 5));
        Assert.Equal(3, ForkPsionics.MaxPowerLevel(w, pc, Psion));
        pc.Abilities[NwRules.AbilityInt] = 11;
        Assert.Equal(1, ForkPsionics.MaxPowerLevel(w, pc, Psion));
        pc.Abilities[NwRules.AbilityInt] = 10;
        Assert.Equal(0, ForkPsionics.MaxPowerLevel(w, pc, Psion));
    }

    [DataFact]
    public void LevellingOffersTheNewPowersOfTheRaisedClass()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Levels(pc, (Psion, 1));
        var first = ForkPsionics.PickFor(w, pc, Psion);          // the first level: three powers of level 1
        Assert.Equal(Psion, first!.Value.Target);
        Assert.Equal(2, first.Value.Count);                      // only two level-1 powers exist here
        Assert.Equal(new[] { PowerA, PowerB }, first.Value.Choices[1]);
        pc.Classes[0].KnownSpells[1].AddRange(new[] { PowerA, PowerB });
        Levels(pc, (Psion, 3), (Prestige, 2));                   // its second level raises the psion to 4
        pc.Classes[0].KnownSpells[1].AddRange(new[] { PowerA, PowerB });
        var raised = ForkPsionics.PickFor(w, pc, Prestige);
        Assert.Equal(Psion, raised!.Value.Target);
        Assert.Equal(1, raised.Value.Count);                     // 9 - 7 known, but one power is left to learn
        Assert.Equal(new[] { PowerHigh }, raised.Value.Choices[2].ToArray());
        Levels(pc, (Psion, 3), (Prestige, 1));
        Assert.Null(ForkPsionics.PickFor(w, pc, Prestige));      // its first level raises nothing
    }

    [DataFact]
    public void APrestigeLevelUpTeachesThePickedPowerToTheRaisedClass()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Levels(pc, (Psion, 3), (Prestige, 1));
        pc.Classes[0].KnownSpells[1].AddRange(new[] { PowerA, PowerB });
        var wrong = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Prestige });
        Assert.Contains(wrong.Errors, e => e.Code == "spells");  // the pick isn't made yet
        var choice = new LevelChoice { Class = Prestige };
        choice.Spells[2] = new List<int> { PowerHigh };
        var plan = ProgressionRules.Plan(w, pc, choice);
        Assert.DoesNotContain(plan.Errors, e => e.Code == "spells");
        LevelApplier.Apply(w, pc, choice, plan, hitDie: 6);
        Assert.Contains(PowerHigh, pc.Classes.First(c => c.Class == Psion).KnownSpells[2]);
        Assert.DoesNotContain(PowerHigh, pc.Classes.First(c => c.Class == Prestige).KnownSpells[2]);
    }

    [DataFact]
    public void ADisciplinesPowersAreOnlyForThePsionWhoChoseIt()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        const int Seer = 10, Shaper = 11;                        // two stock feats stand in for disciplines
        var source = new MemorySource("fork disciplines");
        Table(source, "fork_psionics", $"  Class Book    Powers   Ability Disciplines\n0 {Psion}    t_book  t_powers INT t_disc\n1 {Warrior}    t_book  t_powers WIS ****\n");
        Table(source, "t_disc", $"  Feat\n0 {Seer}\n1 {Shaper}\n");
        Table(source, "t_powers", $"  Label Level FeatID RealSpellID Discipline\n0 a 1 100 {PowerA} ****\n1 b 1 101 {PowerB} {Seer}\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Feats.Remove(Seer); pc.Feats.Remove(Shaper);
        Assert.Equal(new[] { Seer, Shaper }, ForkPsionics.Disciplines(w, Psion));
        Assert.Empty(ForkPsionics.Disciplines(w, Warrior));
        Assert.Equal(new[] { PowerA }, ForkPsionics.PowerList(w, Psion, pc).Select(p => p.Spell));
        Assert.Equal(new[] { PowerA }, ForkPsionics.PickFor(w, pc, Psion)!.Value.Choices[1]);
        Assert.True(ForkPsionics.DisciplineAllowed(w, Psion, Shaper, pc.Feats));
        Assert.False(ForkPsionics.DisciplineAllowed(w, Warrior, Shaper, pc.Feats));   // not this class's
        pc.Feats.Add(Seer);
        Assert.Equal(new[] { PowerA, PowerB }, ForkPsionics.PowerList(w, Psion, pc).Select(p => p.Spell));
        Assert.False(ForkPsionics.DisciplineAllowed(w, Psion, Shaper, pc.Feats));     // never a second
        Assert.True(ForkPsionics.DisciplineAllowed(w, Psion, 1, pc.Feats));           // other feats aren't its business
        Classic(w);
        Assert.Empty(ForkPsionics.Disciplines(w, Psion));
        Assert.True(ForkPsionics.DisciplineAllowed(w, Warrior, Shaper, pc.Feats));
    }

    [DataFact]
    public void KnowingAPowerKnowsItsOtherForms()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var source = new MemorySource("fork power forms");
        // PowerB is a form of PowerA (another energy of the same power); PowerHigh stands alone
        Table(source, "fork_powers", $"  Spell Script Augment Base\n0 {PowerA} s_a 1 ****\n1 {PowerB} s_b 1 {PowerA}\n2 {PowerHigh} s_c 0 ****\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        CreatureRules.EnsureInit(w, pc);
        pc.Classes[0].KnownSpells[1].Add(PowerA);
        Assert.Equal(PowerA, ForkPsionics.BaseOf(w, PowerB));
        Assert.Equal(PowerHigh, ForkPsionics.BaseOf(w, PowerHigh));
        Assert.Equal(new[] { PowerB }, ForkPsionics.Forms(w, PowerA));
        Assert.Empty(ForkPsionics.Forms(w, PowerB));
        Assert.Equal("s_a", ForkPsionics.FindPower(w, pc, 0, PowerA)!.Script);
        var form = ForkPsionics.FindPower(w, pc, 0, PowerB)!;
        Assert.Equal(("s_b", 1, 1), (form.Script, form.SpellLevel, form.Points));
        Assert.Null(ForkPsionics.FindPower(w, pc, 0, PowerHigh));                     // not known
    }
}
