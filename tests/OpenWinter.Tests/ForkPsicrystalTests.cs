using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Combat;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 257: a psicrystal follows its master's numbers like a familiar and can keep up its master's concentration.</summary>
public class ForkPsicrystalTests
{
    const int Spell = 102;

    [DataFact]
    public void APsicrystalHasItsMastersNumbersAndKeepsUpItsConcentration()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Psion");
        var w = f.Server.World;
        var k = EffectConstants.Of(w);
        var pc = session.Creature!;
        pc.Skills[1] = 7;                                                                 // Concentration
        var crystal = new Creature { MaxHitPoints = 3, CurrentHitPoints = 3 };
        CreatureRules.EnsureInit(w, crystal);
        w.Register(crystal);
        w.AddToArea(crystal, pc.Area!, pc.Position + new System.Numerics.Vector3(1, 0, 0), 0);

        Assert.True(ForkPsicrystal.Bond(w, crystal, pc));
        Assert.Equal(crystal, ForkPsicrystal.Of(w, pc));
        Assert.Equal(pc, ForkPsicrystal.MasterOf(w, crystal));
        Assert.Equal(CreatureRules.BaseAttackBonus(w, pc), CreatureRules.BaseAttackBonus(w, crystal));
        Assert.Equal(Math.Max(1, CreatureRules.MaxHitPoints(w, pc) / 2), crystal.MaxHitPoints);
        Assert.Equal(crystal.MaxHitPoints, crystal.CurrentHitPoints);
        Assert.Equal(7, FamiliarStats.Ranks(w, crystal, 1, CreatureRules.SkillRankBase(crystal, 1)));

        Assert.False(ForkPsicrystal.Concentrate(w, pc));                                  // nothing kept up
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], Ints = { [0] = 2 }, Creator = pc.Id, Tag = "wish" }, k.Permanent, pc, 0);
        Assert.True(ForkConcentration.Begin(w, pc, "wish", Spell, 30));                   // a check of DC 41 or more: never made
        Assert.True(ForkPsicrystal.Concentrate(w, pc));
        Assert.Equal("wish", ForkConcentration.Current(crystal)!.Tag);
        HitPoints.Damage(w, pc, GameObject.InvalidId, 1, k["DAMAGE_TYPE_MAGICAL"]);       // the master is free to be hit
        Assert.Equal("wish", ForkConcentration.Current(crystal)!.Tag);
        Assert.Contains(pc.Effects, e => e.Tag == "wish");
        HitPoints.Damage(w, crystal, GameObject.InvalidId, 1, k["DAMAGE_TYPE_MAGICAL"]);  // a hit on the psicrystal breaks it
        Assert.Null(ForkConcentration.Current(crystal));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == "wish");

        Assert.True(ForkPsicrystal.Bond(w, crystal, null));
        Assert.Null(ForkPsicrystal.Of(w, pc));
        Assert.False(pc.Locals.Objects.ContainsKey(ForkPsicrystal.MasterLocal));
    }
}
