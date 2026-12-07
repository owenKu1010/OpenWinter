using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The psionic metapsionics the engine runs (quicken, widen, chain, split ray, enlarge) and Expanded Knowledge.</summary>
public class ForkPsiMetaTests
{
    const int Psion = 4, Wilder = 10, Own = 102, Higher = 100, Foreign = 103, ForeignHigh = 104;
    const int Quicken = 4944, Widen = 4943, Split = 4941, Chain = 4937, Knowledge = 4867;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int level = 9, string powerRow = "meta_log 0 **** **** **** ****")
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Meta");
        var w = f.Server.World; w.EnableScripts();
        var source = new MemorySource("fork metapsionics");
        void Table(string name, string text) =>
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        Table("fork_psionics", $"  Class Book   Powers   Ability\n0 {Psion}     t_book t_powers INT\n1 {Wilder}    t_book t_other WIS\n");
        var book = new StringBuilder("  Level PowersKnown MaxPowerLevel PowerPoints\n");
        for (int i = 1; i <= 12; i++) book.Append($"{i - 1} {i} {i} {Math.Min(5, (i + 1) / 2)} {10 * i}\n");
        Table("t_book", book.ToString());
        Table("t_powers", $"  Label Level FeatID RealSpellID\n0 own 1 100 {Own}\n1 high 5 101 {Higher}\n");
        Table("t_other", $"  Label Level FeatID RealSpellID\n0 far 2 102 {Foreign}\n1 top 5 103 {ForeignHigh}\n");
        Table("fork_powers", $"  Spell Script Augment Augment2 Choices Action Meta AugmentAction AugmentActionAt Augment2ActionAt\n0 {Own} {powerRow}\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = 18;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Psion, Level = level });
        CreatureRules.EnsureInit(w, pc);
        pc.Classes[0].KnownSpells[1].Add(Own);
        pc.Actions.Clear();
        const string body = "object m = GetModule(); SetLocalInt(m, \"runs\", 1 + GetLocalInt(m, \"runs\"));"
            + "SetLocalInt(m, \"area\", GetLocalInt(OBJECT_SELF, \"OW_PSI_AREA\")); SetLocalInt(m, \"targets\", GetLocalInt(OBJECT_SELF, \"OW_PSI_TARGETS\"));";
        var bytes = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("void main(){" + body + "}", "meta_log", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        w.Scripts.Register("meta_log", new NcsProgram("meta_log", bytes!));
        return (f, w, pc);
    }

    static void On(World w, Creature pc, int feat, string local)
    {
        pc.Feats.Add(feat);
        pc.Locals.Ints[local] = 1;
        if (!PsionicFocus.Has(pc)) Assert.True(PsionicFocus.Gain(w, pc));
    }

    [DataFact]
    public void EnoughAugmentationChangesTheActionAPowerTakes()                              // 接口 296
    {
        var (f, w, pc) = Setup(powerRow: "meta_log 1 **** **** **** **** Immediate 4 ****"); using var _ = f;
        pc.Locals.Ints[ForkPsionics.LocalAugment] = 3;
        Assert.False(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));     // still a standard action
        pc.Locals.Ints[ForkPsionics.LocalAugment] = 4;
        int points = ForkPsionics.PointsLeft(w, pc);
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));
        Assert.Equal(points - 5, ForkPsionics.PointsLeft(w, pc));
    }

    [DataFact]
    public void EnoughAugmentationShortensAFullRoundPower()                                  // 接口 296
    {
        var (f, w, pc) = Setup(powerRow: "meta_log 1 **** **** round **** Standard 4 ****"); using var _ = f;
        Assert.True(ForkPsionics.TakesRound(w, Own, pc));
        pc.Locals.Ints[ForkPsionics.LocalAugment] = 4;
        Assert.False(ForkPsionics.TakesRound(w, Own, pc));
        Assert.True(ForkPsionics.TakesRound(w, Own));
    }

    [DataFact]
    public void AQuickenedPowerIsManifestedAtOnceAsASwiftAction()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.False(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));     // a standard action
        On(w, pc, Quicken, "PRC_PsiMeta_Quicken");
        int points = ForkPsionics.PointsLeft(w, pc);
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));
        Assert.Equal(1, w.Module.Locals.Ints["runs"]);
        Assert.Equal(points - 7, ForkPsionics.PointsLeft(w, pc));                               // 1 + 6
        Assert.False(PsionicFocus.Has(pc));
        Assert.True(PsionicFocus.Gain(w, pc));
        Assert.False(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));     // one a round
    }

    [DataFact]
    public void AWidenedAndSplitPowerTellsItsScriptAndRunsOnASecondTarget()
    {
        var (f, w, pc) = Setup(powerRow: "meta_log 0 **** **** Swift WS"); using var _ = f;
        On(w, pc, Split, "PRC_PsiMeta_Split");
        var chosen = ForkPsionics.Chosen(w, pc, 1, 0, Own);
        Assert.Equal((ForkPsionics.Option.Split, 2), chosen);
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));
        for (int i = 0; i < 8; i++) w.Step(.25f);
        Assert.Equal(2, w.Module.Locals.Ints["targets"]);
        Assert.Equal(2, w.Module.Locals.Ints["runs"]);
        pc.Feats.Remove(Split);
        On(w, pc, Widen, "PRC_PsiMeta_Widen");
        pc.Locals.Ints.Remove("OW_SwiftActionUsed");
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));
        Assert.Equal(2, w.Module.Locals.Ints["area"]);
        Assert.Equal(3, w.Module.Locals.Ints["runs"]);
    }

    [DataFact]
    public void AFeatThatCannotApplyToAPowerCostsNothing()
    {
        var (f, w, pc) = Setup(powerRow: "meta_log 0 **** **** Swift -"); using var _ = f;
        On(w, pc, Quicken, "PRC_PsiMeta_Quicken");
        On(w, pc, Widen, "PRC_PsiMeta_Widen");
        On(w, pc, Chain, "PRC_PsiMeta_Chain");
        Assert.Equal((ForkPsionics.Option.None, 0), ForkPsionics.Chosen(w, pc, 1, 0, Own));
        Assert.True(PsionicFocus.Has(pc));
    }

    [DataFact]
    public void TheBonusActionManifestsOnePowerWithoutTheRoundsAction()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        void Manifest()
        {
            pc.Actions.Clear();
            ActionQueues.EnqueuePlayerTask(w, pc, new CastSpellAction { Spell = Own, Target = pc.Id, Class = Psion, FromPlayer = true });
            for (int i = 0; i < 60 && pc.Actions.Count > 0; i++) w.Step(.25f);
        }
        pc.Locals.Ints[ForkPsionics.BonusManifest] = 1;
        Manifest();
        Assert.Equal(1, w.Module.Locals.Ints["runs"]);
        Assert.False(OpenWinter.Game.Combat.TurnEconomy.Used(pc, OpenWinter.Game.Combat.TurnEconomy.Standard));
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(ForkPsionics.BonusManifest));
        Manifest();                                                                             // the standard action, as ever
        Assert.True(OpenWinter.Game.Combat.TurnEconomy.Used(pc, OpenWinter.Game.Combat.TurnEconomy.Standard));
        pc.Locals.Ints[ForkPsionics.BonusManifest] = 1;                                         // a power was manifested this round
        Assert.False(ForkPsionics.BonusReady(w, pc, OpenWinter.Game.Combat.TurnEconomy.Standard));
        OpenWinter.Game.Combat.TurnEconomy.NewRound(pc);
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(ForkPsionics.BonusManifest));
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(ForkPsionics.ManifestedThisRound));
    }

    [DataFact]
    public void TheBonusActionSparesTheSwiftActionOfASwiftPower()
    {
        var (f, w, pc) = Setup(powerRow: "meta_log 0 **** **** Swift -"); using var _ = f;
        pc.Locals.Ints[ForkPsionics.BonusManifest] = 1;
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));
        Assert.False(OpenWinter.Game.Combat.TurnEconomy.Used(pc, OpenWinter.Game.Combat.TurnEconomy.Swift));
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));
        Assert.True(OpenWinter.Game.Combat.TurnEconomy.Used(pc, OpenWinter.Game.Combat.TurnEconomy.Swift));
        Assert.Equal(2, w.Module.Locals.Ints["runs"]);
    }

    [DataFact]
    public void TheExtraSwiftActionAndANormalActionCannotBothManifestInOneRound()
    {
        var (f, w, pc) = Setup(powerRow: "meta_log 0 **** **** Swift -"); using var _ = f;
        var te = OpenWinter.Game.Combat.TurnEconomy.Swift;
        pc.InCombat = true;
        // normal first, then the extra: refused
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));
        pc.Locals.Ints[OpenWinter.Game.Combat.TurnEconomy.ExtraSwift] = 1;
        Assert.NotNull(ForkPsionics.MultitaskRefusal(w, pc, te));
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));
        Assert.Equal(1, w.Module.Locals.Ints["runs"]);
        OpenWinter.Game.Combat.TurnEconomy.NewRound(pc);
        // the extra first, then a normal one: refused
        OpenWinter.Game.Combat.TurnEconomy.Note(w, pc, te);
        pc.Locals.Ints[OpenWinter.Game.Combat.TurnEconomy.ExtraSwift] = 1;
        Assert.Null(ForkPsionics.MultitaskRefusal(w, pc, te));
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));
        Assert.Equal(1, pc.Locals.Ints.GetValueOrDefault(ForkPsionics.ExtraManifested));
        Assert.NotNull(ForkPsionics.MultitaskRefusal(w, pc, OpenWinter.Game.Combat.TurnEconomy.Standard));
        OpenWinter.Game.Combat.TurnEconomy.NewRound(pc);
        Assert.Null(ForkPsionics.MultitaskRefusal(w, pc, OpenWinter.Game.Combat.TurnEconomy.Standard));
    }

    [DataFact]
    public void ASecondMindManifestsOnceARoundSixLevelsLower()                               // request 668
    {
        var (f, w, pc) = Setup(); using var _ = f;
        pc.InCombat = true;
        pc.Locals.Ints[ForkPsionics.Schism] = 1;
        Assert.False(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));     // the main mind's action is free: cast as ever
        OpenWinter.Game.Combat.TurnEconomy.Note(w, pc, OpenWinter.Game.Combat.TurnEconomy.Standard);
        int points = ForkPsionics.PointsLeft(w, pc);
        Assert.True(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));
        Assert.Equal(1, w.Module.Locals.Ints["runs"]);
        Assert.Equal(points - 1, ForkPsionics.PointsLeft(w, pc));
        Assert.Equal(0, pc.Locals.Ints.GetValueOrDefault(ForkPsionics.SchismMind));
        Assert.False(ForkPsionics.ManifestAtOnce(w, pc, Own, -1, pc.Id, Location.Invalid));     // once a round
        pc.Locals.Ints[ForkPsionics.SchismMind] = 1;
        Assert.Equal(3, ForkPsionics.ManifesterLevel(w, pc, Psion));
    }

    [DataFact]
    public void ExpandedKnowledgeAddsOnePickFromAnotherList()
    {
        var (f, w, pc) = Setup(8); using var _ = f;
        pc.Template.SetList("LvlStatList", Enumerable.Range(0, 8).Select(_ => new OpenWinter.Aurora.Formats.GffStruct()).ToList());   // eight levels taken
        pc.Feats.Add(Knowledge);
        Assert.Equal(1, ForkPsionics.ExpandedUnused(w, pc));
        var choice = new LevelChoice { Class = Psion };
        var offered = ForkPsionics.PickFor(w, pc, Psion)!.Value;
        Assert.Contains(Foreign, offered.Choices[2]);
        Assert.DoesNotContain(offered.Choices.Values.SelectMany(l => l), s => s == ForeignHigh);   // not below the highest level
        choice.Spells[2] = new List<int> { Foreign };
        choice.Spells[5] = new List<int> { Higher };
        var plan = ProgressionRules.Plan(w, pc, choice);
        Assert.DoesNotContain(plan.Errors, e => e.Code == "spells");
        LevelApplier.Apply(w, pc, choice, plan, hitDie: 4);
        Assert.Contains(Foreign, pc.Classes[0].KnownSpells[2]);
        Assert.Equal(0, ForkPsionics.ExpandedUnused(w, pc));
    }
}
