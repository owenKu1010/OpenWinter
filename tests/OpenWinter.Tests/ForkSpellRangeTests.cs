using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Spell ranges by caster level under the tabletop rules (PHB p.148), and a spell's own range (fork_spellrange).</summary>
public class ForkSpellRangeTests
{
    const float Foot = 0.3048f;
    const int Sorcerer = 9;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string rows = "")
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World;
        if (rows.Length > 0)
        {
            var source = new MemorySource("fork spell range");
            source.Set(ResKey.Of(SpellTable.RangeTable, ResType.TwoDA),
                Encoding.ASCII.GetBytes(("2DA V2.0\n\n  Spell Base PerLevel Div Class\n" + rows).Replace("\n", "\r\n")));
            w.Resources.AddFirst(source);
            w.Resources.ClearCaches();
        }
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Sorcerer, Level = 3 });
        return (f, w, pc);
    }

    static int SpellOfRange(World w, string code)
    {
        var t = SpellTable.Table(w);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Range").Equals(code, StringComparison.OrdinalIgnoreCase) && t.Get(r, "Label").Length > 0) return r;
        throw new InvalidOperationException(code);
    }

    [DataFact]
    public void CloseMediumAndLongGrowWithTheCasterLevel()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        int close = SpellOfRange(w, "S"), medium = SpellOfRange(w, "M"), far = SpellOfRange(w, "L"), touch = SpellOfRange(w, "T");
        Assert.Equal(50 * Foot, SpellTable.Range(w, close, pc, 11), 3);        // 25 + 5 per two levels
        Assert.Equal(200 * Foot, SpellTable.Range(w, medium, pc, 10), 3);
        Assert.Equal(800 * Foot, SpellTable.Range(w, far, pc, 10), 3);
        Assert.Equal(SpellTable.Range(w, touch), SpellTable.Range(w, touch, pc, 10));
        Assert.Equal(SpellTable.Range(w, far), SpellTable.Range(w, far, pc, 0));   // no caster level known
        Assert.Equal(SpellTable.Range(w, far), SpellTable.Range(w, far, null, 10));

        w.PnpOff2Choice = 1 << ((int)PnpRule.SpellRange - 32);
        Assert.Equal(SpellTable.Range(w, far), SpellTable.Range(w, far, pc, 10));
        w.PnpOff2Choice = 0;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(SpellTable.Range(w, far), SpellTable.Range(w, far, pc, 10));
    }

    [DataFact]
    public void ASpellsOwnRangeCountsTheLevelOfAClass()
    {
        int spell, other;
        { var (f, w0, _) = Setup(); using var ___ = f; spell = SpellOfRange(w0, "M"); other = SpellOfRange(w0, "S"); }
        var (g, w, pc) = Setup($"0 {spell} 400 40 1 {Sorcerer}\n1 {other} 10 5 3 ****\n"); using var __ = g;
        Assert.Equal((400 + 3 * 40) * Foot, SpellTable.Range(w, spell, pc, 20), 3);     // three sorcerer levels, not 20
        Assert.Equal((10 + 3 * 5) * Foot, SpellTable.Range(w, other, pc, 10), 3);       // caster level 10 in steps of 3
    }

    [DataFact]
    public void ARangeRowWithAFeatCountsOnlyForCastersWithThatFeat()
    {
        int spell;
        { var (f, w0, _) = Setup(); using var ___ = f; spell = SpellOfRange(w0, "M"); }
        var (g, w, pc) = Setup(); using var __ = g;
        var source = new MemorySource("fork spell range feat");
        source.Set(ResKey.Of(SpellTable.RangeTable, ResType.TwoDA),
            Encoding.ASCII.GetBytes(($"2DA V2.0\n\n  Spell Base PerLevel Div Class Feat\n0 {spell} 100 10 1 **** ****\n1 {spell} 500 0 1 **** 77\n").Replace("\n", "\r\n")));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        Assert.Equal(130 * Foot, SpellTable.Range(w, spell, pc, 3), 3);
        pc.Feats.Add(77);
        Assert.Equal(500 * Foot, SpellTable.Range(w, spell, pc, 3), 3);
    }

    [DataFact]
    public void AMagicRowOfKindRangeStretchesTheRangeOfAFeatsSpells()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var source = new MemorySource("fork magic range");
        source.Set(ResKey.Of("fork_magic", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n  Label Feat Kind Bonus\n0 Far 900 RANGE 50\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        int far = SpellOfRange(w, "L");
        float plain = SpellTable.Range(w, far, pc, 10);
        pc.Feats.Add(900);
        Assert.Equal(plain * 1.5f, SpellTable.Range(w, far, pc, 10), 3);
    }
}

