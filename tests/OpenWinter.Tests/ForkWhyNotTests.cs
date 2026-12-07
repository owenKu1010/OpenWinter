using System.Text;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Capabilities;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 744 item 2: why something can't be used, from the engine's own checks.</summary>
public class ForkWhyNotTests
{
    [DataFact]
    public void ItSaysWhatIsMissingAndNothingWhenNothingIs()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("why744");
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n  LABEL MINSTR\n0 a 40\n1 b ****\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Asker").Item1.Creature!;
        pc.Feats.Clear();

        var strength = Assert.Single(ForkWhyNot.Feat(w, pc, 0), r => r.Key == "ability");
        Assert.Equal(["STR", "40"], strength.Args.Take(2));
        Assert.Contains(ForkWhyNot.Feat(w, pc, 1), r => r.Key == "not-owned");
        pc.Feats.Add(1);
        Assert.Empty(ForkWhyNot.Feat(w, pc, 1));
        Assert.Contains(ForkWhyNot.Spell(w, pc, 100000 - 1), r => r.Key == "not-known");
        Assert.Empty(ForkWhyNot.Action(w, pc, "standard"));
    }

    [DataFact]
    public void TheEquipReasonIsTheRuleEquipItselfGoesBy()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Wearer").Item1.Creature!;
        pc.Feats.Clear();
        var sword = w.Items.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct().SetInt("BaseItem", 1).SetInt("StackSize", 1));   // a longsword
        w.Register(sword);
        sword.Possessor = pc.Id;
        pc.Inventory.Add(sword);

        Assert.Equal("proficiency", Assert.Single(ForkWhyNot.Equip(w, pc, sword, 4)).Key);
        Assert.False(w.Inventory.Equip(pc, sword, 4));
        Assert.Equal("slot", Assert.Single(ForkWhyNot.Equip(w, pc, sword, 1)).Key);
        pc.Feats.Add(45);   // FEAT_WEAPON_PROFICIENCY_MARTIAL
        Assert.Empty(ForkWhyNot.Equip(w, pc, sword, 4));
        Assert.True(w.Inventory.Equip(pc, sword, 4));
    }

    [DataFact]
    public void TheCardRefusesACallThatLacksWhatItsKindNeeds()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Asked").Item1.Creature!;
        var tool = Assert.Single(new ForkWhyNot.Card().Tools);
        string? Check(string rest) => tool.Check(null!, new AiDmArgs(w, JsonDocument.Parse($"{{\"who\":\"{pc.Id:x}\",{rest}}}").RootElement));

        Assert.Equal("feat needs id (the feat row)", Check("\"what\":\"feat\""));
        Assert.Equal("equip needs item", Check("\"what\":\"equip\""));
        Assert.Equal("action needs cost", Check("\"what\":\"action\""));
        Assert.Null(Check("\"what\":\"skill\",\"id\":0"));
    }
}
