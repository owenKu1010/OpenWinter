using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 596: a save bonus only against some kinds of spell, and psionic items.</summary>
public class ForkSaveVersusTests
{
    [DataFact]
    public void TheBonusCountsOnlyAgainstASpellOfThatKindAndTheOrdinarySaveLeavesItOut()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var pc = f.Join("Hidden").Item1.Creature!;
        var w = f.Server.World;
        var source = new MemorySource("r596s");
        source.Set(ResKey.Of("fork_spell_effect", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Spell Effect\r\n0  100 MINDREADING\r\n1  101 SLEEP\r\n"));
        w.Resources.AddFirst(source);
        int plain = CreatureRules.SavingThrow(w, pc, NwRules.SaveWill);
        int before = CreatureRules.SpellSaveBonus(w, pc, 100, null, NwRules.SaveWill);
        var e = ForkSaveVersus.Make(NwRules.SaveAll, 4, "MINDREADING");
        w.System<EffectSystem>().Apply(e, EffectConstants.Of(w).Permanent, pc, 0);
        Assert.Equal(plain, CreatureRules.SavingThrow(w, pc, NwRules.SaveWill));                      // an ordinary save is not helped
        Assert.Equal(before + 4, CreatureRules.SpellSaveBonus(w, pc, 100, null, NwRules.SaveWill));    // the mind reading spell is
        Assert.Equal(before, CreatureRules.SpellSaveBonus(w, pc, 101, null, NwRules.SaveWill));        // a sleep spell is not
        Assert.Equal(before, CreatureRules.SpellSaveBonus(w, pc, -1, null, NwRules.SaveWill));         // nor is a save against nothing
    }

    [DataFact]
    public void AnItemIsPsionicByItsLocalOrByItsBlueprint()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var source = new MemorySource("r596i");
        source.Set(ResKey.Of(ForkPsionicItem.Table, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Resref Level\r\n0  psiring 7\r\n"));
        w.Resources.AddFirst(source);
        var item = new Item { ResRef = "psiring" };
        Assert.Equal(7, ForkPsionicItem.Level(w, item));
        item.Locals.Ints[ForkPsionicItem.Local] = 3;
        Assert.Equal(3, ForkPsionicItem.Level(w, item));                                              // its own local first
        Assert.Equal(0, ForkPsionicItem.Level(w, new Item { ResRef = "sword" }));
        Assert.Equal(0, ForkPsionicItem.Level(w, null));
    }
}
