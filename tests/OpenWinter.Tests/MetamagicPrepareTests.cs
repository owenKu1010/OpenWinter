using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using OpenWinter.Game.Persistence;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What can be prepared with metamagic is what can be cast: stacked and module metamagic, and the same refusals.</summary>
public class MetamagicPrepareTests
{
    const int Wizard = 10, Personal = 1, Ranged = 2, ExtendFeat = 12, SilentFeat = 33, PersistentFeat = 500;
    const int Both = NwRules.MetaExtend | NwRules.MetaSilent;

    static (World, Creature) Make(params int[] feats)
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("metamagic prep");
        void Table(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Table("classes", "MemorizesSpells SpellbookRestricted SpellCaster SpellGainTable SpellcastingAbil SpellTableColumn SpellKnownTable CanCastSpontaneously\n"
            + string.Concat(Enumerable.Range(0, 10).Select(i => $"{i} **** **** **** **** **** **** **** ****\n")) + "10 1 1 1 cls_spgn_wiz INT Wiz_Sorc **** 0\n");
        Table("cls_spgn_wiz", "SpellLevel0 SpellLevel1 SpellLevel2 SpellLevel3 SpellLevel4 SpellLevel5 SpellLevel6 SpellLevel7 SpellLevel8 SpellLevel9\n"
            + string.Concat(Enumerable.Range(0, 20).Select(i => $"{i} 2 2 2 2 2 2 2 2 2 2\n")));
        int mask = Both | ForkMetaMagic.Persistent;
        Table("spells", $"Name Label Wiz_Sorc Innate MetaMagic Range\n0 0 **** 0 0 **** ****\n1 0 Personal 1 1 0x{mask:X} P\n2 0 Ranged 1 1 0x{mask:X} L\n");
        Table("feat", "LABEL SUCCESSOR\n" + string.Concat(Enumerable.Range(0, PersistentFeat + 1).Select(i => $"{i} Feat{i} ****\n")));
        Table("fork_metamagic", $"Meta Feat Cost Name\n0 {ForkMetaMagic.Persistent} {PersistentFeat} 6 Persistent\n");
        rm.Add(src);
        var w = new World(rm);
        var c = new Creature();
        c.Abilities[NwRules.AbilityInt] = 30;
        foreach (int f in feats) c.Feats.Add(f);
        var cc = new CreatureClass { Class = Wizard, Level = 20 };
        cc.KnownSpells[1].Add(Personal); cc.KnownSpells[1].Add(Ranged);
        c.Classes.Add(cc);
        return (w, c);
    }

    static string? Prepare(World w, Creature c, int spell, int meta) =>
        SpellbookRequests.Memorize(w, c, Wizard, 1 + CreatureRules.MetaMagicCost(w, c, meta), 0, spell, meta);

    [Fact]
    public void StackedMetamagicIsPreparedAndCast()
    {
        var (w, c) = Make(ExtendFeat, SilentFeat);
        Assert.Null(Prepare(w, c, Ranged, Both));
        CreatureRules.RestoreSpells(w, c);
        Assert.NotNull(SpellSlots.Find(w, c, Ranged, Both, Wizard, 0, false));
        (w, c) = Make(ExtendFeat);
        Assert.NotNull(Prepare(w, c, Ranged, Both));                 // one of the two feats is missing
        Assert.Null(Prepare(w, c, Ranged, NwRules.MetaExtend));
    }

    [Fact]
    public void ModuleMetamagicIsPreparedOnlyWhereItCanBeCast()
    {
        var (w, c) = Make(PersistentFeat);
        Assert.Null(Prepare(w, c, Personal, ForkMetaMagic.Persistent));
        CreatureRules.RestoreSpells(w, c);
        Assert.NotNull(SpellSlots.Find(w, c, Personal, ForkMetaMagic.Persistent, Wizard, 0, false));
        Assert.NotNull(Prepare(w, c, Ranged, ForkMetaMagic.Persistent));     // personal range only
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.NotNull(Prepare(w, c, Personal, ForkMetaMagic.Persistent));   // off under the classic rules
    }

    [Fact]
    public void FifthEditionPreparationCountsEveryMetamagic()
    {
        var (w, c) = Make(ExtendFeat, SilentFeat, PersistentFeat);
        w.FiveESpellPrep = true;
        Assert.Null(Prepare(w, c, Personal, 0));
        CreatureRules.RestoreSpells(w, c);
        Assert.Equal(3, SpellSlots.Find(w, c, Personal, Both, Wizard, 0, false)?.SlotLevel);
        Assert.Equal(7, SpellSlots.Find(w, c, Personal, ForkMetaMagic.Persistent, Wizard, 0, false)?.SlotLevel);
        c.Feats.Remove(SilentFeat);
        Assert.Null(SpellSlots.Find(w, c, Personal, Both, Wizard, 0, false));
    }
}
