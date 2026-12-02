using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 155: ability focus DC bonus, the aboleth's slime, glyph crafting cost (ForkAboleth).</summary>
[Collection("ForkAboleth")]
public class ForkAbolethTests
{
    static (World W, Creature Victim, Creature Aboleth) Make(bool classic = false)
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var v = new Creature { RulesInitialised = true, BaseHitPoints = 40, CurrentHitPoints = 40, MaxHitPoints = 40, Race = 6, NaturalAC = 2, Faction = FactionTable.PlayerFaction, Name = new LocString("Victim") };
        w.AddToArea(v, area, new(30, 15, 0), 0, exact: true, enterEvent: false);
        var a = new Creature { RulesInitialised = true, BaseHitPoints = 60, CurrentHitPoints = 60, MaxHitPoints = 60, Race = 19, Name = new LocString("Aboleth") };
        w.AddToArea(a, area, new(32, 15, 0), 0, exact: true, enterEvent: false);
        return (w, v, a);
    }

    /// <summary>Afflicts with an impossible DC (a natural 20 still saves: tries again).</summary>
    static void Slime(World w, Creature v, Creature a, bool quick)
    {
        for (int i = 0; i < 40 && ForkAboleth.SlimeStage(v) == 0; i++)
            Assert.NotEqual(-1, ForkAboleth.Afflict(w, v, a, 200, quick));
        Assert.Equal(ForkAboleth.Transforming, ForkAboleth.SlimeStage(v));
    }

    [DataFact]
    public void FocusAndCraftCost()
    {
        var (w, _, a) = Make();
        Assert.Equal(0, ForkAboleth.DcBonus(w, a, "slime"));
        a.Locals.Ints[ForkAboleth.FocusLocal + "SLIME"] = 4;               // Ability Focus and Quickslime
        Assert.Equal(4, ForkAboleth.DcBonus(w, a, "Slime"));
        Assert.Equal(0, ForkAboleth.DcBonus(w, a, "ENSLAVE"));

        Assert.Equal(15000, ForkAboleth.GlyphPrice(5, 3));
        Assert.Equal(2500, ForkAboleth.GlyphPrice(5, 0));
        Assert.Equal(100, ForkAboleth.CostPercent(w, a, ForkAboleth.GlyphKind));
        Assert.Equal(7500, ForkAboleth.GlyphCost(w, a, 5, 3, xp: false));
        Assert.Equal(600, ForkAboleth.GlyphCost(w, a, 5, 3, xp: true));
        a.Locals.Ints[ForkAboleth.CostLocal + ForkAboleth.GlyphKind] = 75;  // Glyph Mastery
        Assert.Equal(75, ForkAboleth.CostPercent(w, a, "aboleth_glyph"));
        Assert.Equal(5625, ForkAboleth.GlyphCost(w, a, 5, 3, xp: false));
        Assert.Equal(450, ForkAboleth.GlyphCost(w, a, 5, 3, xp: true));
    }

    [DataFact]
    public void SlimeTransformsThenDriesOutUntilHealed()
    {
        var (w, v, a) = Make();
        ForkAboleth.Roll = sides => sides == 4 ? 2 : 7;
        try
        {
            int before = CreatureRules.ArmorClass(w, v).Natural;
            Slime(w, v, a, quick: true);                                    // 3 rounds
            Assert.Equal(-1, ForkAboleth.Afflict(w, v, a, 200, false));     // already slimed
            for (int i = 0; i < 17; i++) ForkAboleth.Poll(w, 1);
            Assert.Equal(ForkAboleth.Transforming, ForkAboleth.SlimeStage(v));
            Assert.Equal(before, CreatureRules.ArmorClass(w, v).Natural);
            ForkAboleth.Poll(w, 1);
            Assert.Equal(ForkAboleth.Transformed, ForkAboleth.SlimeStage(v));
            Assert.Equal(before - 1, CreatureRules.ArmorClass(w, v).Natural);
            Assert.Equal(0, ForkAboleth.NaturalArmor(v, 0));                 // never below 0

            ForkAboleth.Poll(w, 599);
            Assert.Equal(40, v.CurrentHitPoints);
            ForkAboleth.Poll(w, 1);                                         // ten dry minutes
            Assert.Equal(33, v.CurrentHitPoints);
            v.Locals.Ints[ForkAboleth.MoistLocal] = 1;                      // kept wet
            ForkAboleth.Poll(w, 1200);
            Assert.Equal(33, v.CurrentHitPoints);
            v.Locals.Ints.Remove(ForkAboleth.MoistLocal);

            var k = EffectConstants.Of(w);
            ForkAboleth.SpellLanded(w, v, a.Id, k["SPELL_REMOVE_DISEASE"]);  // too late
            Assert.Equal(ForkAboleth.Transformed, ForkAboleth.SlimeStage(v));
            ForkAboleth.SpellLanded(w, v, a.Id, k["SPELL_HEAL"]);
            Assert.Equal(0, ForkAboleth.SlimeStage(v));
            Assert.Equal(before, CreatureRules.ArmorClass(w, v).Natural);

            Slime(w, v, a, quick: false);                                   // 3 minutes
            ForkAboleth.Poll(w, 179);
            ForkAboleth.SpellLanded(w, v, a.Id, k["SPELL_REMOVE_DISEASE"]);  // in time
            Assert.Equal(0, ForkAboleth.SlimeStage(v));
        }
        finally { ForkAboleth.Roll = null; }
    }

    [DataFact]
    public void ClassicRulesHaveNoSlime()
    {
        var (w, v, a) = Make(classic: true);
        Assert.Equal(-1, ForkAboleth.Afflict(w, v, a, 200, false));
        Assert.Equal(0, ForkAboleth.SlimeStage(v));
    }
}
