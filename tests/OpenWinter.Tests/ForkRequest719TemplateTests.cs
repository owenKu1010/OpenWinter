using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 719 (templates): guarded minds, dream-born and god-blooded numbers, soul speed, psionic points, living spells.</summary>
public class ForkRequest719TemplateTests
{
    static void Give(Creature c, string local, int value) => c.Locals.Ints[local] = value;

    static int Spell(World w, Func<string, bool> wanted)
    {
        var t = w.Resources.TwoDA("spells");
        for (int r = 0; r < t.RowCount; r++)
            if (wanted(t.Get(r, "Label") ?? "")) return r;
        return -1;
    }

    [DataFact]
    public void AGuardedMindStrikesBackAndBonusPointsMakeAPsionicCreature()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Reader").Item1.Creature!;
        var mist = f.Join("Mist").Item1.Creature!;
        int dominate = Spell(w, l => l.StartsWith("Dominate", StringComparison.OrdinalIgnoreCase));
        int fireball = Spell(w, l => l.Equals("Fireball", StringComparison.OrdinalIgnoreCase));
        Assert.True(ForkTemplateWards.ReadsMinds(w, dominate));
        Assert.False(ForkTemplateWards.ReadsMinds(w, fireball));
        Give(mist, ForkTemplateWards.MindWisLocal, 4);
        Give(mist, ForkTemplateWards.MindTaintLocal, 3);
        int wisdom = CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis);
        ForkTemplateWards.Targeted(w, pc, new SpellCastInfo { SpellId = fireball, Target = mist.Id });
        Assert.Equal(wisdom, CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis));
        ForkTemplateWards.Targeted(w, pc, new SpellCastInfo { SpellId = dominate, Target = mist.Id });
        Assert.InRange(wisdom - CreatureRules.AbilityScore(w, pc, NwRules.AbilityWis), 1, 4);
        Assert.InRange(pc.Locals.Ints[ForkTemplateWards.TaintLocal], 1, 3);

        Assert.False(ForkPsionics.IsPsionic(w, mist));
        Give(mist, PrcPsionics.BonusPointsLocal, 1);
        Assert.True(ForkPsionics.MaxPoints(w, mist) >= 1);
        Assert.True(ForkPsionics.IsPsionic(w, mist));
        Assert.True(PrcPsionics.IsPsionicCharacter(w, mist));
    }

    [DataFact]
    public void DreamBornAndGodBloodedNumbers()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Seer").Item1.Creature!;
        var born = f.Join("Born").Item1.Creature!;

        Assert.Equal(0, ForkTemplateWards.MindLock(w, born));
        Give(born, ForkTemplateWards.MindLockLocal, 1);
        Assert.Equal(20 + born.TotalLevel, ForkTemplateWards.MindLock(w, born));
        Assert.False(ForkDivination.CanDivine(w, pc, born, 0));           // caster level 0: d20 can't reach 21
        Assert.True(ForkDivination.CanDivine(w, pc, born, 100));
        Give(born, ForkTemplateWards.SecretLocal, 1);
        Assert.False(ForkDivination.CanDivine(w, pc, born, 100));
        Assert.True(ForkNondetection.StopsSpell(w, born, pc, SpellTable.SchoolDivination, 100));

        born.Abilities[NwRules.AbilityCha] = 8;
        born.Abilities[NwRules.AbilityInt] = 18;
        int plain = ForkTemplateWards.DcModifier(w, born, NwRules.AbilityCha);
        Give(born, ForkTemplateWards.DcIntLocal, 1);
        Assert.True(ForkTemplateWards.DcModifier(w, born, NwRules.AbilityCha) > plain);

        int animate = Spell(w, l => l.StartsWith("Animate", StringComparison.OrdinalIgnoreCase) && w.Resources.TwoDA("spells").Get(Spell(w, x => x == l), "School") == "N");
        born.LastSpell = new SpellCastInfo { SpellId = animate, SpellLike = true };
        int before = CreatureRules.SpellSaveDC(w, born);
        Give(born, ForkTemplateWards.NecromancyDcLocal, 1);
        Give(born, ForkTemplateWards.SlaDcLocal, 1);
        Assert.Equal(before + 2, CreatureRules.SpellSaveDC(w, born));

        var k = EffectConstants.Of(w);
        int con = CreatureRules.AbilityScore(w, born, NwRules.AbilityCon);
        Give(born, ForkTemplateWards.ConHalfLocal, 1);
        var hurt = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Extraordinary, Creator = pc.Id, SpellId = -1 };
        hurt.Ints[0] = NwRules.AbilityCon;
        hurt.Ints[1] = 4;
        w.System<EffectSystem>().Apply(hurt, k.Permanent, born, 0);
        Assert.Equal(con - 2, CreatureRules.AbilityScore(w, born, NwRules.AbilityCon));
    }

    [DataFact]
    public void SoulSpeedIsEssentiaInARecepticle()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Zombie").Item1.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 12 });
        int pool = ForkIncarnum.Pool(w, pc), speed = ForkFeatGifts.Land(w, pc), init = ForkInitiative.Bonus(w, pc);
        w.Module.Locals.Ints[ForkIncarnum.Switch] = ForkSystems.New;
        Give(pc, ForkIncarnum.SoulSpeedLocal, 1);
        Assert.Equal(pool + 3, ForkIncarnum.Pool(w, pc));
        Assert.Contains(ForkIncarnum.FeatContainers(w, pc), c => c.Container == ForkIncarnum.SoulSpeed && c.Capacity == 3);
        var invest = new Dictionary<string, int> { [ForkIncarnum.SoulSpeed] = 3 };
        Assert.True(ForkIncarnum.Enabled(w));
        Assert.True(ForkIncarnum.Invest(w, pc, [], invest, spend: false).Ok);
        Assert.Equal(speed + 30, ForkFeatGifts.Land(w, pc));
        Assert.Equal(init + 6, ForkInitiative.Bonus(w, pc));
        invest[ForkIncarnum.SoulSpeed] = 4;
        Assert.False(ForkIncarnum.CheckInvest(w, pc, [], invest).Ok);
    }

    [DataFact]
    public void AnAreaSpellComesAlive()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        w.EnableScripts();
        var pc = f.Join("Mistwalker").Item1.Creature!;
        int fireball = Spell(w, l => l.Equals("Fireball", StringComparison.OrdinalIgnoreCase));
        Assert.True(ForkLivingSpell.CanLive(w, fireball));
        var info = new SpellCastInfo { SpellId = fireball, CasterLevel = 7, SpellLevel = 3 };
        Assert.False(ForkLivingSpell.Takes(w, pc, info, null));            // not made ready
        Assert.Equal("", ForkLivingSpell.Ready(w, pc));
        Assert.True(ForkLivingSpell.Takes(w, pc, info, null));
        var ooze = pc.Area!.Objects.OfType<Creature>().Single(c => c.Locals.Ints.ContainsKey(ForkLivingSpell.SpellLocal));
        Assert.Equal(pc.Id, ooze.Master);
        Assert.Equal(7, ooze.TotalLevel);
        Assert.Equal(13, ooze.Abilities[NwRules.AbilityStr]);
        Assert.False(ForkLivingSpell.Takes(w, pc, info, null));
        ooze.Locals.Floats[ForkLivingSpell.UntilLocal] = 0.001f;
        for (int i = 0; i < 8 * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate);
        Assert.True(ooze.IsDestroyed);
    }
}
