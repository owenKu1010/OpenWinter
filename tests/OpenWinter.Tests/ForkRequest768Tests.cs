using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 768 items 1, 2, 4 and 5.</summary>
public class ForkRequest768Tests
{
    [DataFact]
    public void PreparedLevelsAreGivenUpTogetherOrNotAtAll()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Abjurer");
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Classes[0].Class = 2;
        CreatureRules.EnsureInit(w, pc);
        var list = pc.Classes[0].Memorized;
        for (int i = 0; i < 10; i++) list[i].Clear();
        pc.DomainSlots.Clear();
        list[0].Add((30, 0, true));
        list[1].Add((31, 0, true));
        list[2].Add((32, 0, true));

        Assert.Equal(-1, SpellSlots.SpendPreparedTotal(w, pc, -1, 4));
        Assert.True(list[1][0].Ready && list[2][0].Ready);
        list[3].Add((33, 0, true));
        Assert.Equal(6, SpellSlots.SpendPreparedTotal(w, pc, -1, 4));   // 1 + 2 + 3, lowest first
        Assert.True(list[0][0].Ready);                                   // a cantrip never goes
        Assert.False(list[3][0].Ready);
    }

    [DataFact]
    public void AFreeMetamagicHeldToASchoolWaitsForIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Enchanter").Item1.Creature!;
        var spells = w.Resources.TwoDA("spells");
        int With(string school) => Enumerable.Range(0, spells.RowCount).First(r => spells.Get(r, "School") == school
            && (SpellTable.MetaMagicMask(w, r) & NwRules.MetaExtend) != 0);
        int charm = With("E"), other = With("A");
        pc.Locals.Ints[ForkMetaMagic.SchoolLocal] = NwRules.MetaExtend;
        pc.Locals.Strings[ForkMetaMagic.SchoolOfLocal] = "E";

        Assert.Equal(0, ForkMetaMagic.TakeSudden(w, pc, other, 0));
        Assert.Equal(NwRules.MetaExtend, ForkMetaMagic.TakeSudden(w, pc, charm, 0));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkMetaMagic.SchoolLocal));

        pc.Locals.Ints[ForkMetaMagic.NextIgnoreResistLocal] = 5;
        Assert.Equal(5, ForkMetaMagic.TakeNextIgnoreResist(w, pc));
        Assert.Equal(0, ForkMetaMagic.TakeNextIgnoreResist(w, pc));
    }

    [DataFact]
    public void AConversionMayGoIntoOnesOwnDomainSpells()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var src = new MemorySource("spont768");
        src.Set(ResKey.Of(ForkSpont.Table, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n  Feat Class From To ToDomain\n0 1900 2 **** **** 1\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        var pc = f.Join("Cleric").Item1.Creature!;
        var cc = pc.Classes[0];
        cc.Class = 2;
        cc.Domain1 = Enumerable.Range(0, w.Resources.TwoDA("domains").RowCount).First(d => ForkDomainSpells.Raw(w, d, 1) >= 0);
        cc.Domain2 = -1;
        int own = ForkDomainSpells.Raw(w, cc.Domain1, 1);

        Assert.Equal(-1, ForkSpont.Level(w, pc, cc, own, out _));
        pc.Feats.Add(1900);
        Assert.Equal(1, ForkSpont.Level(w, pc, cc, own, out _));
        Assert.Contains(ForkSpont.Of(w, pc, cc), x => x.Spell == own && x.Level == 1);
    }
}
