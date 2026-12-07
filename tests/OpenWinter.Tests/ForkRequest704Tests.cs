using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 703 and 704: companion level feats; a natural weapon's Enh, Keen and Bypass; template SkillVs and Companion.</summary>
public class ForkRequest704Tests
{
    const int Feat = 100;

    static (ModuleTransitionTests.Fixture F, World W, Creature C) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var c = f.Join("Mind").Item1.Creature!;
        var source = new MemorySource("r704");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        Table(ForkTemplates.Table,
            "    Label  Kind SkillVs      Companion CompanionOffset\n" +
            "0   malar  2    6:CHA:10     0         -9\n");
        Table(ForkCompanionFeats.Table,
            "    Feat Bonus CapCharLevel Kind\n" +
            $"0   {Feat}  3     1            ANIMAL\n");
        Table("fork_natural",
            "    Race Feat Name BaseItem Count NumDice Die Secondary Armed Enh Keen Bypass\n" +
            $"0   **** {Feat}  **** 69       2     1       6   0         0     5   1    MAGIC;CHAOTIC;EVIL\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 4, Level = 12 });   // fighter
        return (f, w, c);
    }

    [DataFact]
    public void ATemplatesCompanionAndTheFeatsBonus()
    {
        var (f, w, c) = Setup(); using var _ = f;
        Assert.Equal(0, CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion));
        c.Feats.Add(Feat);
        Assert.Equal(0, CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion));   // no companion, nothing to raise
        ForkTemplates.ApplyStage(w, c, "malar");
        Assert.Equal(6, CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion));   // 12 - 9, and 3
        Assert.Equal(0, CreatureRules.MasterLevel(w, c, NwRules.AssociateFamiliar));
        c.Classes[0].Level = 5;
        Assert.Equal(4, CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion));   // at least 1, and 3
        c.Classes[0] = new CreatureClass { Class = 3, Level = 5 };                       // druid: the bonus stops at the character level
        Assert.Equal(5, CreatureRules.MasterLevel(w, c, NwRules.AssociateCompanion));
    }

    [DataFact]
    public void SkillsAgainstARaceAndAClawOfItsOwn()
    {
        var (f, w, c) = Setup(); using var _ = f;
        var other = w.Creatures.FromBlueprint("nw_goblina")!;
        var skills = w.Resources.TwoDA("skills");
        int charisma = Enumerable.Range(0, skills.RowCount).First(r => skills.Get(r, "KeyAbility").Equals("CHA", StringComparison.OrdinalIgnoreCase));
        ForkTemplates.ApplyStage(w, c, "malar");
        other.Race = 6;
        Assert.Equal(10, ForkTemplates.SkillVs(w, c, charisma, other));
        other.Race = 1;
        Assert.Equal(0, ForkTemplates.SkillVs(w, c, charisma, other));
        c.Feats.Add(Feat);
        var claw = Assert.Single(NaturalWeapons.Items(w, c)).Item;
        Assert.Contains(claw.Properties, p => p.Type == 6 && p.CostTableValue == 5);
        Assert.Contains(claw.Properties, p => p.Type == 43);
        Assert.Equal("MAGIC;CHAOTIC;EVIL", claw.Locals.Strings[ForkReduction.CountsAsLocal]);
    }
}
