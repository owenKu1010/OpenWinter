using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Persistence;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The save DC handed to PRC's scripts for a class they can't look up (PrcSpellDc).</summary>
public class PrcSpellDcTests
{
    const int Wizard = 10, Own = 60, Booked = 61;

    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("prc spell dc");
        src.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.UTF8.GetBytes("""
2DA V2.0

    Name Label FeatsTable SpellCaster Arcane MemorizesSpells SpellGainTable SpellcastingAbil SpellTableColumn
0   -1 0 **** **** **** **** **** **** ****
10  -1 Wizard cls_feat_wiz 1 1 1 cls_spgn_wiz INT Wiz_Sorc
60  -1 Own cls_feat_own 1 0 0 cls_spgn_wiz CHA OwnList
61  -1 Booked cls_feat_bkd 1 0 0 cls_spgn_wiz CHA BookedList
"""));
        src.Set(ResKey.Of("cls_spgn_wiz", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3\n0   3 1 0 0\n1   3 2 0 0\n2   3 2 1 0\n3   3 3 2 1\n"));
        src.Set(ResKey.Of("cls_spell_bkd", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Level\n0   1\n"));
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Label Name School Innate Wiz_Sorc OwnList BookedList\n0   **** **** V 1 3 3 3\n"));
        SparseRows.Densify(src);
        rm.Add(src);
        return new World(rm);
    }

    static (Creature, SpellCastInfo) Caster(World w, int cls)
    {
        var c = new Creature { RulesInitialised = true };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        c.Abilities[NwRules.AbilityCha] = 18;
        c.Classes.Add(new CreatureClass { Class = cls, Level = 4 });
        var info = new SpellCastInfo { SpellId = 0, CasterLevel = 4, ClassType = cls, SpellLevel = 3 };
        c.LastSpell = info;
        return (c, info);
    }

    [Fact]
    public void AClassWithItsOwnColumnAndNoPrcTableIsUnknown()
    {
        var w = Make();
        Assert.True(PrcSpellDc.Unknown(w, Own));
        Assert.False(PrcSpellDc.Unknown(w, Wizard));      // a column PRC's script names
        Assert.False(PrcSpellDc.Unknown(w, Booked));      // PRC finds cls_spell_bkd
        Assert.False(PrcSpellDc.Unknown(w, -1));
    }

    [Fact]
    public void TheEnginesDcIsThereWhileTheScriptRunsAndGoneAfter()
    {
        var w = Make();
        var (c, info) = Caster(w, Own);
        using (PrcSpellDc.Override(w, c, info))
            Assert.Equal(10 + 3 + 4, c.Locals.Ints[PrcSpellDc.BaseOverride]);
        Assert.False(c.Locals.Ints.ContainsKey(PrcSpellDc.BaseOverride));
    }

    [Fact]
    public void AModulesOwnOverrideAndItemSpellsAreLeftAlone()
    {
        var w = Make();
        var (c, info) = Caster(w, Own);
        c.Locals.Ints[PrcSpellDc.BaseOverride] = 30;
        Assert.Null(PrcSpellDc.Override(w, c, info));
        c.Locals.Ints.Remove(PrcSpellDc.BaseOverride);
        c.Locals.Ints[PrcSpellDc.TotalOverride] = 30;
        Assert.Null(PrcSpellDc.Override(w, c, info));
        c.Locals.Ints.Remove(PrcSpellDc.TotalOverride);
        info.CastItem = 5;
        Assert.Null(PrcSpellDc.Override(w, c, info));
        var (known, cast) = Caster(w, Wizard);
        Assert.Null(PrcSpellDc.Override(w, known, cast));
    }
}
