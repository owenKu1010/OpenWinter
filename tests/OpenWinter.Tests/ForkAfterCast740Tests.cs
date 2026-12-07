using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

public class ForkAfterCast740Tests
{
    [DataFact]
    public void APreparedSpellIsUsedUpAndTheHookNamesItsScripts()                                      // request 740 (2, 9)
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Cleric");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Classes[0].Class = 2;   // cleric
        CreatureRules.EnsureInit(w, pc);
        var list = pc.Classes[0].Memorized;
        for (int i = 0; i < 10; i++) list[i].Clear();
        pc.DomainSlots.Clear();
        list[1].Add((30, 0, true));
        list[2].Add((31, 0, true));
        list[2].Add((32, 0, false));
        Assert.Equal(2, SpellSlots.SpendPrepared(w, pc, 2, 2, -1));
        Assert.False(list[2][0].Ready);
        Assert.Equal(31, pc.Locals.Ints[SpellSlots.SpentSpellLocal]);
        Assert.Equal(-1, SpellSlots.SpendPrepared(w, pc, 2, 2, -1));
        Assert.Equal(1, SpellSlots.SpendPrepared(w, pc, -1, 0, -1));

        pc.Locals.Strings[ForkAfterCast.ScriptLocal] = "a_one; a_two;a_one";
        ForkBeholderTests.Table(w, "fork_aftercast", "  Feat Script\n0 **** a_three\n");
        Assert.Equal(new[] { "a_one", "a_two" }, ForkAfterCast.Scripts(w, pc));
    }
}
