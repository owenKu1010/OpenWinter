using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 696: a template class's next stage keeps the picks of a group it also has; BreathDCAbility; magic natural weapons with DR/magic.</summary>
public class ForkRequest696Tests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature C) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("r696");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        Table(ForkTemplates.Table,
            "    Label  Kind DR   DRBypass BreathDCAbility SaveMod SaveAbility SRMin StrikeAs SRVsSpells ClassBan\n" +
            "0   st1 4 **** **** **** **** **** **** **** **** ****\n" +
            "1   st2 4 **** **** **** **** **** **** **** **** ****\n" +
            "2   st3 4 **** **** **** **** **** **** **** **** ****\n" +
            "3   moan 4 **** **** **** **** **** **** **** **** ****\n" +
            "4   gaze 4 **** **** **** **** **** **** **** **** ****\n" +
            "5   holy 1 5@4 magic **** **** **** **** **** **** ****\n" +
            "6   zombie 2 **** **** Cha **** **** **** **** **** ****\n" +
            "7   raver 2 **** **** **** will:2 Will:Cha 16 Evil 15+HD:48;96 all\n");
        Table(ForkTemplateClass.Table,
            "    Class Template Levels Stage Empty\n" +
            "0   500   ****     3      st    0\n");
        Table(ForkRaceChoice.Table,
            "    Race Template Group Count Min Name Feat Row\n" +
            "0   **** st1      sp    1     1   **** **** moan\n" +
            "1   **** st1      sp    1     1   **** **** gaze\n" +
            "2   **** st2      sp    1     1   **** **** moan\n" +
            "3   **** st2      sp    1     1   **** **** gaze\n" +
            "4   **** st3      sp    2     2   **** **** moan\n" +
            "5   **** st3      sp    2     2   **** **** gaze\n" +
            "6   **** raver    gift  1+HD/4 1 **** **** moan\n" +
            "7   **** raver    gift  1+HD/4 1 **** **** gaze\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var c = f.Join("Mind").Item1.Creature!;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 0, Level = 1 });
        CreatureRules.EnsureInit(w, c);
        return (f, w, c);
    }

    [DataFact]
    public void TheNextStageKeepsWhatWasPicked()
    {
        var (f, w, c) = Setup(); using var _ = f;
        var cls = new CreatureClass { Class = 500, Level = 1 };
        c.Classes.Add(cls);
        ForkTemplateClass.Sync(w, c);
        Assert.Equal(ForkTemplatePick.Done, ForkTemplatePick.Choose(w, c, "sp", "gaze"));
        Assert.True(ForkTemplates.Has(c, "gaze"));

        cls.Level = 2;
        ForkTemplateClass.Sync(w, c);
        Assert.Equal(["gaze"], ForkTemplatePick.Picked(c, "sp"));
        Assert.True(ForkTemplates.Has(c, "gaze"));
        Assert.False(ForkTemplatePick.Open(w, c));

        cls.Level = 3;
        ForkTemplateClass.Sync(w, c);
        Assert.True(ForkTemplatePick.Open(w, c));
        Assert.Equal(ForkTemplatePick.Done, ForkTemplatePick.Choose(w, c, "sp", "moan"));

        cls.Level = 2;
        ForkTemplateClass.Sync(w, c);
        Assert.Equal(["gaze"], ForkTemplatePick.Picked(c, "sp"));
        Assert.False(ForkTemplates.Has(c, "moan"));

        cls.Level = 0;
        ForkTemplateClass.Sync(w, c);
        Assert.Empty(ForkTemplatePick.Picked(c, "sp"));
        Assert.False(ForkTemplates.Has(c, "gaze"));
    }

    [DataFact]
    public void SavesResistanceStrikesAndClassBan()
    {
        var (f, w, c) = Setup(); using var _ = f;
        int will = CreatureRules.SavingThrow(w, c, NwRules.SaveWill), fort = CreatureRules.SavingThrow(w, c, NwRules.SaveFort);
        c.Locals.Ints["x"] = 0;
        Assert.Equal(0, CreatureRules.SpellResistance(w, c));
        ForkTemplates.ApplyStage(w, c, "raver");
        Assert.Equal(NwRules.AbilityCha, ForkTemplates.SaveAbilityOf(w, c, NwRules.SaveWill));
        int swap = CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha) - CreatureRules.AbilityModifier(w, c, NwRules.AbilityWis);
        Assert.Equal(will + 2 + swap, CreatureRules.SavingThrow(w, c, NwRules.SaveWill));
        Assert.Equal(fort, CreatureRules.SavingThrow(w, c, NwRules.SaveFort));
        Assert.Equal(16, CreatureRules.SpellResistance(w, c));
        Assert.Equal(["Evil"], ForkTemplates.StrikeAs(w, c));
        Assert.Equal(15 + c.TotalLevel, ForkTemplates.SpellResistanceAgainst(w, c, 48));
        Assert.Equal(0, ForkTemplates.SpellResistanceAgainst(w, c, 49));
        Assert.NotNull(ForkTemplates.ClassRefusal(w, c, 4));
        Assert.Equal(1, Assert.Single(ForkTemplatePick.Groups(w, c)).Count);
        c.Classes[0].Level = 4;
        Assert.Equal(2, Assert.Single(ForkTemplatePick.Groups(w, c)).Count);
    }

    [DataFact]
    public void BreathAbilityAndMagicNaturalWeapons()
    {
        var (f, w, c) = Setup(); using var _ = f;
        Assert.Equal(-1, ForkTemplates.BreathDcAbility(w, c));
        ForkTemplates.ApplyStage(w, c, "zombie");
        Assert.Equal(NwRules.AbilityCha, ForkTemplates.BreathDcAbility(w, c));
        ForkTemplates.ApplyStage(w, c, "holy");
        c.Classes[0].Level = 1;
        Assert.False(ForkTemplates.MagicNatural(w, c));
        c.Classes[0].Level = 4;
        Assert.True(ForkTemplates.MagicNatural(w, c));
    }
}
