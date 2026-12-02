using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Spells;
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

    const int Psion = 4, Improved = 28055, Empower = 4938;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc, Creature Crystal) Setup(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Psion");
        var w = f.Server.World;
        var source = new MemorySource("fork psicrystal");
        void Table(string name, params string[] rows) =>
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + string.Join("\r\n", rows) + "\r\n"));
        Table("fork_psionics", "  Class Book   Powers   Ability", $"0 {Psion}     t_book t_powers INT");
        Table("t_book", new[] { "  Level PowersKnown MaxPowerLevel PowerPoints" }
            .Concat(Enumerable.Range(1, 12).Select(i => $"{i - 1} {i} {i} {Math.Min(5, (i + 1) / 2)} {10 * i}")).ToArray());
        Table("t_powers", "  Label Level FeatID RealSpellID", $"0 own 1 100 {Spell}");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = 18;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Psion, Level = level });
        CreatureRules.EnsureInit(w, pc);
        var crystal = new Creature { MaxHitPoints = 3, CurrentHitPoints = 3 };
        CreatureRules.EnsureInit(w, crystal);
        w.Register(crystal);
        w.AddToArea(crystal, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        Assert.True(ForkPsicrystal.Bond(w, crystal, pc));
        return (f, w, pc, crystal);
    }

    [DataFact]
    public void ImprovedPsicrystalCountsAsALevelMore()
    {
        var (f, w, pc, crystal) = Setup(4); using var _ = f;
        Assert.Equal(1, ForkPsicrystal.NaturalArmor(w, crystal));
        pc.Feats.Add(Improved);
        Assert.Equal(5, ForkPsicrystal.Level(w, pc));
        Assert.Equal(2, ForkPsicrystal.NaturalArmor(w, crystal));
    }

    [DataFact]
    public void APersonalPowerIsSharedWithTheAdjacentPsicrystalUntilTheyPart()
    {
        var (f, w, pc, crystal) = Setup(5); using var _ = f;
        var k = EffectConstants.Of(w);
        var info = new SpellCastInfo { SpellId = Spell, Target = pc.Id };
        var shared = ForkPsicrystal.Sharing(w, pc, info);
        Assert.NotNull(shared);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], Ints = { [1] = 3 }, Creator = pc.Id, SpellId = Spell }, k.Temporary, pc, 60);
        shared!();
        Assert.Contains(crystal.Effects, e => e.SpellId == Spell && e.Creator == pc.Id);
        ForkCompanion.CheckShared(w, crystal);
        Assert.Contains(crystal.Effects, e => e.SpellId == Spell);
        crystal.Position += new Vector3(10, 0, 0);
        crystal.Locals.Ints[ForkPsicrystal.CarriedLocal] = 1;                              // carried: adjacent all the same
        ForkCompanion.CheckShared(w, crystal);
        Assert.Contains(crystal.Effects, e => e.SpellId == Spell);
        crystal.Locals.Ints.Remove(ForkPsicrystal.CarriedLocal);
        ForkCompanion.CheckShared(w, crystal);
        Assert.DoesNotContain(crystal.Effects, e => e.SpellId == Spell);
        Assert.Contains(pc.Effects, e => e.SpellId == Spell);
        Assert.Null(ForkPsicrystal.Sharing(w, pc, info));                                  // not adjacent
    }

    [DataFact]
    public void ThePsicrystalBecomesTheToucherOfATouchPower()
    {
        var (f, w, pc, crystal) = Setup(3); using var _ = f;
        var spells = SpellTable.Table(w);
        int touch = Enumerable.Range(0, spells.RowCount).First(i => spells.Get(i, "Range").Trim() == "T");
        var other = new Creature { MaxHitPoints = 10, CurrentHitPoints = 10 };
        CreatureRules.EnsureInit(w, other);
        w.Register(other);
        w.AddToArea(other, pc.Area!, pc.Position + new Vector3(8, 0, 0), 0);
        ForkPsicrystal.BeforeCast(w, pc, touch, other);
        Assert.Null(ForkSpellEmitter.Get(w, pc));                                          // not asked for
        pc.Locals.Ints[ForkPsicrystal.DeliverLocal] = 1;
        ForkPsicrystal.BeforeCast(w, pc, touch, other);
        Assert.Equal(crystal.Id, ForkSpellEmitter.Get(w, pc)!.Emitter);
    }

    [DataFact]
    public void ThePsicrystalsFocusPaysForItsMaster()
    {
        var (f, w, pc, crystal) = Setup(5); using var _ = f;
        pc.Feats.Add(Empower);
        pc.Locals.Ints["PRC_PsiMeta_Empower"] = 1;
        Assert.Equal(ForkPsionics.Option.None, ForkPsionics.Chosen(w, pc, 1, 0).Options);
        Assert.True(PsionicFocus.Gain(w, crystal));
        Assert.Equal(ForkPsionics.Option.Empower, ForkPsionics.Chosen(w, pc, 1, 0).Options);
        Assert.True(PsionicFocus.Expend(w, pc));
        Assert.False(PsionicFocus.Has(crystal));
        Assert.False(PsionicFocus.Expend(w, pc));
    }

    [DataFact]
    public void HardnessComesOffEveryBlowAndTheCrystalNotesPlaces()
    {
        var (f, w, pc, crystal) = Setup(5); using var _ = f;
        var k = EffectConstants.Of(w);
        crystal.Locals.Ints[HitPoints.HardnessLocal] = 8;
        crystal.CurrentHitPoints = crystal.MaxHitPoints = 40;
        Assert.Equal(4, HitPoints.Damage(w, crystal, GameObject.InvalidId, 12, k["DAMAGE_TYPE_FIRE"]));
        Assert.Empty(ForkPlaces.List(pc));
        w.Module.Locals.Ints[ForkPlaces.LocalAuto] = 1;
        ForkPlaces.Entered(w, crystal.Area!, crystal.Id);
        Assert.Single(ForkPlaces.List(pc));
    }

    [DataFact]
    public void APersonalSpellOrPowerCanGoOntoThePartnerInstead()
    {
        var (f, w, pc, crystal) = Setup(5); using var _ = f;
        var k = EffectConstants.Of(w);
        var table = SpellTable.Table(w);
        int own = Enumerable.Range(0, table.RowCount).First(i => SpellTable.IsPersonal(w, i) && SpellTable.UserType(w, i) == 1
            && table.Get(i, "TargetType").Trim() == "0x01");
        var info = new SpellCastInfo { SpellId = own, Target = pc.Id };
        Assert.Null(ForkCompanion.Onto(w, pc, info, -1, power: true));                   // not asked for
        pc.Locals.Ints[ForkCompanion.OntoLocal] = 1;
        Assert.Null(ForkCompanion.Onto(w, pc, info, -1, power: false));                  // a spell has no partner here
        using (var onto = ForkCompanion.Onto(w, pc, info, -1, power: true))
        {
            Assert.Equal(crystal.Id, onto!.Info.Target);
            Assert.Equal(pc.Id, info.Target);
            Assert.Equal(pc.Race, ForkStack.ScriptRace(crystal));
            // a script that still puts it on the caster: it moves across
            w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], Ints = { [1] = 3 }, Creator = pc.Id, SpellId = own }, k.Temporary, pc, 60);
        }
        Assert.Equal(crystal.Race, ForkStack.ScriptRace(crystal));
        Assert.Contains(crystal.Effects, e => e.SpellId == own);
        Assert.DoesNotContain(pc.Effects, e => e.SpellId == own);
        crystal.Position += new Vector3(10, 0, 0);
        ForkCompanion.CheckShared(w, crystal);
        Assert.Contains(crystal.Effects, e => e.SpellId == own);                         // cast on it: no distance after
        Assert.Null(ForkCompanion.Onto(w, pc, info, -1, power: true));                   // out of touch
        pc.Locals.Objects[ForkCompanion.OntoWithLocal] = crystal.Id;                      // a named partner for spells
        Assert.Null(ForkCompanion.Onto(w, pc, info, -1, power: false));
        crystal.Position = pc.Position + new Vector3(1, 0, 0);
        using var named = ForkCompanion.Onto(w, pc, info, -1, power: false);
        Assert.Equal(crystal.Id, named!.Info.Target);
    }
}
