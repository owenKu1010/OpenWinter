using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting.Functions;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>fork_feataction.2da: what a feat costs to use, and free, swift and immediate ones happening at once (PHB 3.5 action types).</summary>
public class ForkFeatActionsTests
{
    const int Barbarian = 0, Rage = 293;

    const string TableText = """
        2DA V2.0

            Feat Sub  Cost      Local    LocalCost LocalFeat PerRound
        0   293  **** Swift     OW_T_OUT Free      ****      ****
        1   293  7    Immediate ****     ****      ****      ****
        2   294  **** Standard  ****     ****      ****      ****
        3   293  9    Swift     ****     Free      293       1
        4   293  10   Swift     ****     Free      9999      ****
        """;

    static (World, Creature) Make(bool classic = false, string? table = null)
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("feat actions");
        src.Set(ResKey.Of(ForkFeatActions.Table, ResType.TwoDA), Encoding.UTF8.GetBytes((table ?? TableText).Replace("\r", "")));
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, Barbarian));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        var area = new Area { ResRef = "featact", Tag = "featact", Width = 1, Height = 1 };
        area.Walkmesh.Add(new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(10, 10, 0), new(0, 10, 0), 4, true);
        w.Areas.Add(area);
        w.AddToArea(c, area, new Vector3(5, 5, 0), 0, exact: true, enterEvent: false);
        Assert.True(CreatureRules.HasFeat(w, c, Rage));
        return (w, c);
    }

    [DataFact]
    public void ABandsColumnChangesTheCostByTheClassLevel()
    {
        var (w, c) = Make(table: """
            2DA V2.0

                Feat Sub  Cost      Class Bands
            0   293  **** FullRound 0     Move@3;Swift@6
            """);
        var rage = c.Classes.Single(k => k.Class == Barbarian);
        rage.Level = 1;
        Assert.Equal(TurnEconomy.FullRound, ForkFeatActions.Cost(w, c, Rage, 0));
        rage.Level = 3;
        Assert.Equal(TurnEconomy.Move, ForkFeatActions.Cost(w, c, Rage, 0));
        rage.Level = 7;
        Assert.Equal(TurnEconomy.Swift, ForkFeatActions.Cost(w, c, Rage, 0));
    }

    [DataFact]
    public void TheTableNamesTheCost()
    {
        var (w, c) = Make();
        Assert.Equal(TurnEconomy.Swift, ForkFeatActions.Cost(w, c, Rage, 0));
        Assert.Equal(TurnEconomy.Immediate, ForkFeatActions.Cost(w, c, Rage, 7));
        Assert.Equal(TurnEconomy.Swift, ForkFeatActions.Cost(w, c, Rage, 8));          // a choice without a row of its own
        Assert.Equal(TurnEconomy.Standard, ForkFeatActions.Cost(w, c, 294, 0));
        Assert.Equal(TurnEconomy.None, ForkFeatActions.Cost(w, c, 295, 0));
        // The local is read as the feat is used.
        c.Locals.Ints["OW_T_OUT"] = 1;
        Assert.Equal(TurnEconomy.Free, ForkFeatActions.Cost(w, c, Rage, 0));
        Assert.Equal(TurnEconomy.Immediate, ForkFeatActions.Cost(w, c, Rage, 7));

        var (classic, old) = Make(classic: true);
        Assert.Equal(TurnEconomy.None, ForkFeatActions.Cost(classic, old, Rage, 0));
    }

    [DataFact]
    public void ASwiftFeatHappensAtOnceAndIsNotQueued()
    {
        var (w, c) = Make();
        int uses = CreatureRules.RemainingFeatUses(w, c, Rage);
        Assert.True(uses > 0);
        UseFeatAction.Order(w, c, Rage, 0, c.Id, Location.Invalid);
        Assert.Empty(c.Actions);
        Assert.Equal(uses - 1, CreatureRules.RemainingFeatUses(w, c, Rage));
        Assert.True(TurnEconomy.Used(c, TurnEconomy.Swift));
        Assert.False(TurnEconomy.Used(c, TurnEconomy.Standard));
    }

    [DataFact]
    public void WithNoSwiftActionLeftItIsRefusedAndTheUseKept()
    {
        var (w, c) = Make();
        CreatureRules.AdjustFeatUses(w, c, Rage, 0);
        int uses = CreatureRules.RemainingFeatUses(w, c, Rage);
        c.InCombat = true;
        TurnEconomy.Note(w, c, TurnEconomy.Swift);
        Assert.True(ForkFeatActions.Use(w, c, Rage, 0, c.Id, Location.Invalid));
        Assert.Empty(c.Actions);
        Assert.Equal(uses, CreatureRules.RemainingFeatUses(w, c, Rage));

        // Free while the local is set: the swift action being gone does not matter.
        c.Locals.Ints["OW_T_OUT"] = 1;
        Assert.True(ForkFeatActions.Use(w, c, Rage, 0, c.Id, Location.Invalid));
        Assert.Equal(uses - 1, CreatureRules.RemainingFeatUses(w, c, Rage));
    }

    [DataFact]
    public void OnlyAnImmediateOneCanBeUsedWhileHeld()
    {
        var (w, c) = Make();
        int uses = CreatureRules.RemainingFeatUses(w, c, Rage);
        Func<GameObject, ActHold> gate = o => o == c ? ActHold.Hold : ActHold.None;
        w.ActGates.Add(gate);
        Assert.True(ForkFeatActions.Use(w, c, Rage, 0, c.Id, Location.Invalid));       // swift: not now
        Assert.Equal(uses, CreatureRules.RemainingFeatUses(w, c, Rage));
        Assert.False(TurnEconomy.Used(c, TurnEconomy.Swift));
        Assert.True(ForkFeatActions.Use(w, c, Rage, 7, c.Id, Location.Invalid));       // immediate
        Assert.True(TurnEconomy.Used(c, TurnEconomy.Immediate));
        w.ActGates.Remove(gate);
    }

    [DataFact]
    public void TheClassicRulesQueueItAsBefore()
    {
        var (w, c) = Make(classic: true);
        Assert.False(ForkFeatActions.Use(w, c, Rage, 0, c.Id, Location.Invalid));
        UseFeatAction.Order(w, c, Rage, 0, c.Id, Location.Invalid);
        Assert.Single(c.Actions);
    }

    [DataFact]
    public void AFeatTheUserHasChangesTheCostAndAFreeOneMayBeLimitedARound()
    {
        var (w, c) = Make();
        Assert.Equal(TurnEconomy.Free, ForkFeatActions.Cost(w, c, Rage, 9));          // has the feat in LocalFeat (接口 217)
        Assert.Equal(TurnEconomy.Swift, ForkFeatActions.Cost(w, c, Rage, 10));        // hasn't
        Assert.Equal(1, ForkFeatActions.PerRound(w, Rage, 9));
        Assert.Null(ForkFeatActions.PerRound(w, Rage, 0));
        int uses = CreatureRules.RemainingFeatUses(w, c, Rage);
        Assert.True(ForkFeatActions.Use(w, c, Rage, 9, c.Id, Location.Invalid));
        Assert.Equal(uses - 1, CreatureRules.RemainingFeatUses(w, c, Rage));
        Assert.True(ForkFeatActions.Use(w, c, Rage, 9, c.Id, Location.Invalid));       // once a round: refused
        Assert.Equal(uses - 1, CreatureRules.RemainingFeatUses(w, c, Rage));
        TurnEconomy.NewRound(c);
        CreatureRules.AdjustFeatUses(w, c, Rage, 1);
        Assert.True(ForkFeatActions.Use(w, c, Rage, 9, c.Id, Location.Invalid));
        Assert.Equal(uses - 1, CreatureRules.RemainingFeatUses(w, c, Rage));
    }

    [DataFact]
    public void TryingAFeatRunsTheUsersFeatScriptWithTheFeatAndItsAction()
    {
        var (w, c) = Make();
        w.EnableScripts();
        ForkCombatApiTests.Script(w, "t_featuse", "void main() { object m = OBJECT_SELF; SetLocalInt(m, \"n\", GetLocalInt(m, \"n\") + 1); SetLocalInt(m, \"feat\", GetLocalInt(OBJECT_SELF, \"OW_FEAT_USED\")); SetLocalInt(m, \"act\", GetLocalInt(OBJECT_SELF, \"OW_FEAT_ACTION\")); }");
        c.Locals.Strings[ForkFeatUseEvent.ScriptLocal] = "t_featuse";
        c.Locals.Ints[ForkFeatUseEvent.OnceLocal] = 1;
        UseFeatAction.Order(w, c, Rage, 0, c.Id, Location.Invalid);
        var m = c.Locals.Ints;
        Assert.Equal(1, m.GetValueOrDefault("n"));
        Assert.Equal(Rage, m.GetValueOrDefault("feat"));
        Assert.Equal(TurnEconomy.Swift, m.GetValueOrDefault("act"));
        // Once: gone after the first; the module's runs for everyone.
        Assert.False(c.Locals.Strings.ContainsKey(ForkFeatUseEvent.ScriptLocal));
        w.Module.Locals.Strings[ForkFeatUseEvent.ScriptLocal] = "t_featuse";
        TurnEconomy.NewRound(c);
        CreatureRules.AdjustFeatUses(w, c, Rage, 1);
        UseFeatAction.Order(w, c, Rage, 0, c.Id, Location.Invalid);
        Assert.Equal(2, m.GetValueOrDefault("n"));
    }
}
