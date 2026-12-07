using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 719: several spreading rules for a template, attackers' morale penalty, a lycanthrope's own animals.</summary>
public class ForkRequest719Tests
{
    static (ModuleTransitionTests.Fixture F, World W, Creature C) Setup(params (string Name, string Text)[] tables)
    {
        var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("r719");
        foreach (var (name, text) in tables)
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = f.Join("Other").Item1.Creature!;
        return (f, w, Goblin(w, pc));
    }

    static Creature Goblin(World w, Creature near)
    {
        var c = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(c, near.Area!, near.Position, 0);
        CreatureRules.EnsureInit(w, c);
        return c;
    }

    [DataFact]
    public void TheFirstSpreadingRuleThatFitsIsTheOneThatWorks()
    {
        var (f, w, c) = Setup(
            (ForkTemplates.Table, "    Label\n0   wyrm\n1   thrall\n2   husk\n"),
            (ForkTemplates.SpreadTable, "    Template Spread SpreadHit MinHD MaxHD SpreadDC\n" +
                "0   wyrm     thrall bite      5     ****  99\n" +
                "1   wyrm     husk   bite      ****  4     99\n")); using var _ = f;
        ForkTemplates.ApplyStage(w, c, "wyrm");
        foreach (var (hd, taken) in new[] { (3, "husk"), (6, "thrall") })
        {
            var victim = Goblin(w, c);
            victim.Classes.Clear();
            victim.Classes.Add(new CreatureClass { Class = 0, Level = hd });
            var given = ForkTemplates.SpreadFrom(w, c, victim, null, true, 3, _ => false);
            Assert.Empty(given);   // no weapon: not a bite
            var teeth = w.Items.FromBlueprint("nw_it_creitem001") ?? new Item();
            teeth.Locals.Strings[ForkTemplates.HitKindLocal] = "bite";
            Assert.Equal([taken], ForkTemplates.SpreadFrom(w, c, victim, teeth, true, 3, _ => false));
        }
    }

    [DataFact]
    public void AttackersLoseHeartAgainstATentacledShape()
    {
        var (f, w, c) = Setup(); using var _ = f;
        var other = Goblin(w, c);
        var rules = (CreatureCombatRules)w.System<CombatSystem>().Rules;
        Assert.Equal(0, rules.AttackedMorale(c, other));
        other.Locals.Ints[CreatureCombatRules.AttackedMoraleLocal] = 1;
        Assert.Equal(1, rules.AttackedMorale(c, other));
    }

    [DataFact]
    public void AWerebearWinsOverItsOwnKindWithoutWildEmpathy()
    {
        var (f, w, c) = Setup((ForkTemplates.Table, "    Label    Kin\n0   werebear bear\n")); using var _ = f;
        var bear = Goblin(w, c);
        bear.Race = OpenWinter.Game.Skills.SkillIds.RaceAnimal;
        ForkTemplates.ApplyStage(w, c, "werebear");
        Assert.Equal(0, ForkTemplates.KinBonus(w, c, bear));
        Assert.Equal(0, ForkNature.WildEmpathy(w, c, bear, false).Code);
        bear.Locals.Strings[ForkTemplates.SpeciesLocal] = "bear";
        Assert.Equal(4, ForkTemplates.KinBonus(w, c, bear));
        Assert.Equal(1, ForkNature.WildEmpathy(w, c, bear, false).Code);
    }
}
