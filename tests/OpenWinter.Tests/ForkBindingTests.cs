using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// The engine's pact magic (A14, Tome of Magic's binder): table 1-1's numbers, the binding check and good or poor pacts, 24 hours,
/// pact augmentation, the vestige's protection, Expel Vestige, requirements, the powers' cooldowns. The tables are small
/// copies of what 專案資料/a14_binder/make_binder.py writes.
/// </summary>
[Collection("Static rule toggles")]
public class ForkBindingTests
{
    const int Binder = 43, AnimaMage = 44;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(params (int Class, int Level)[] classes)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Seal");
        var w = f.Server.World; w.EnableScripts();
        var source = new MemorySource("fork binding");
        void Table(string name, string text) =>
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes(text.Replace("\n", "\r\n") + "\r\n"));
        Table("fork_system", @"2DA V2.0

  Code Name Desc Default PrcScripts
0 BINDING New_pact_magic **** 0 bnd_bindingcnv");
        Table("fork_vestige", @"2DA V2.0

  Label Name Level DC Spell ReqKind Req Sign Influence Desc Source
0 Amon Amon 1 20 19020 **** **** **** **** **** ****
1 Leraje Leraje 1 15 19022 NOTBOUND:Amon **** **** **** **** ****
2 Paimon Paimon 3 23 19032 NIGHT **** **** **** **** ****");
        Table("fork_vestige_ab", @"2DA V2.0

  Vestige Label Name Kind Items Shape Dice Damage Save OnSave Feet Action Cooldown Status Rounds Spell MinLevel Sign FeatRank Desc Note
0 Amon Darkvision Darkvision PASSIVE Darkvision=untyped=60 **** **** **** **** **** **** **** **** **** **** **** **** **** 1 **** ****
1 Amon FireBreath Fire_Breath ACT **** LINE EBLd6 Fire Reflex Half ""EBL*10 max:50"" Standard 5 **** **** **** **** **** 2 **** ****
2 Leraje Hide Hide PASSIVE Skill:Hide=competence=4 **** **** **** **** **** **** **** **** **** **** **** **** **** 1 **** ****
3 Paimon Dex Dex PASSIVE Dex=untyped=EBL/2 **** **** **** **** **** **** **** **** **** **** **** **** **** 1 **** ****
4 Paimon Haste Haste ACT **** SELF **** **** **** **** **** Swift DAY **** 1 **** **** **** 2 **** ****
5 Leraje Smite Smite ACT attack=CHA;damage=EBL NEXT **** **** **** **** **** Free 5 ONLY:Evil **** **** **** **** 1 **** ****
6 Leraje Sadness Sadness TOGGLE **** **** **** **** **** **** **** **** **** **** **** **** **** **** 1 **** ****");
        Table("fork_pact_aug", @"2DA V2.0

  Label Name Item Type Amount
0 Saves Saves AllSaves insight 1
1 Initiative Initiative Initiative insight 2
2 ResistFire ResistFire ER:Fire untyped 5
3 HitPoints HitPoints HP untyped 5");
        Table("fork_binder", @"2DA V2.0

  Label Kind Ref Mech Arg
0 Binder CLASS 43 BASE ****
1 AnimaMage CLASS 44 FULL ****
2 SkilledPactMaking FEAT 9134 CHECK 4
3 ExpelVestige FEAT 9136 EXPEL 1
4 ImprovedBinding FEAT 9135 LEVELEBL 2");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        w.Module.Locals.Ints[ForkSystems.Variable(ForkBinding.System)] = ForkSystems.New;
        var pc = session.Creature!;
        pc.Classes.Clear();
        foreach (var (cls, level) in classes) pc.Classes.Add(new CreatureClass { Class = cls, Level = level });
        CreatureRules.EnsureInit(w, pc);
        return (f, w, pc);
    }

    static void Cha(World w, Creature pc, int score)
    {
        pc.Abilities[NwRules.AbilityCha] = score;
        pc.Abilities[NwRules.AbilityCha] = score - (CreatureRules.AbilityScore(w, pc, NwRules.AbilityCha) - score);
    }

    static void Bind(World w, Creature pc, int vestige, int roll, bool rushed = false, string augments = "")
    {
        Assert.Equal(ForkBinding.BindError.None, ForkBinding.Begin(w, pc, vestige, rushed, augments));
        Assert.Equal(ForkBinding.BindError.None, ForkBinding.Finish(w, pc, roll));
    }

    [Fact]
    public void TableOneOneGivesVestigeLevelsCountsAugmentationsAndProtection()
    {
        Assert.Equal([1, 1, 2, 2, 3, 3, 4, 4, 4, 5, 5, 6, 6, 6, 7, 7, 8, 8, 8, 8], Enumerable.Range(1, 20).Select(ForkBinding.MaxVestigeLevel));
        Assert.Equal(1, ForkBinding.MaxVestiges(7)); Assert.Equal(2, ForkBinding.MaxVestiges(8));
        Assert.Equal(3, ForkBinding.MaxVestiges(14)); Assert.Equal(4, ForkBinding.MaxVestiges(20));
        Assert.Equal([0, 1, 1, 1, 2, 2, 2, 2, 2, 3], Enumerable.Range(1, 10).Select(ForkBinding.Augmentations));
        Assert.Equal(5, ForkBinding.Augmentations(20));
        Assert.Equal(ForkBinding.Protection.None, ForkBinding.ProtectionAt(5));
        Assert.Equal(ForkBinding.Protection.Fear | ForkBinding.Protection.SlipperyMind, ForkBinding.ProtectionAt(9));
        Assert.Equal((ForkBinding.Protection)15, ForkBinding.ProtectionAt(19));
    }

    [DataFact]
    public void FormulasReadTheBindersNumbers()
    {
        var (f, w, pc) = Setup((Binder, 6), (AnimaMage, 2)); using var _ = f;
        Cha(w, pc, 16);
        Assert.Equal(8, ForkBinding.BinderLevel(w, pc));         // binder 6 + anima mage 2 (FULL)
        Assert.Equal(6, ForkBinding.BinderClassLevel(w, pc));
        Assert.Equal(4, ForkBinding.Formula("EBL/2", w, pc, 0));
        Assert.Equal(40, ForkBinding.Formula("EBL*5", w, pc, 0));
        Assert.Equal(50, ForkBinding.Formula("EBL*10 max:50", w, pc, 0));
        Assert.Equal(4, ForkBinding.Formula("3+max(0,(EBL-5)/3)", w, pc, 0));
        Assert.Equal(3, ForkBinding.Formula("CHA", w, pc, 0));
        Assert.Equal(7, ForkBinding.Formula("nonsense", w, pc, 7));
        Assert.Equal(10 + 4 + 3, ForkBinding.AbilityDc(w, pc));   // 10 + EBL/2 + Cha (ToM p.10)
        Assert.Equal(8 + 3, ForkBinding.CheckBonus(w, pc));
    }

    [DataFact]
    public void ABindingCheckMakesAGoodOrAPoorPactThatLasts24Hours()
    {
        var (f, w, pc) = Setup((Binder, 1)); using var _ = f;
        Cha(w, pc, 10);
        Bind(w, pc, 0, 19);                                       // 19 + 1 = 20 vs DC 20: good
        var p = Assert.Single(ForkBinding.Pacts(pc));
        Assert.True(p.Good);
        Assert.Equal(ForkBinding.BindError.AlreadyBound, ForkBinding.MayBind(w, pc, 0));
        Assert.Equal(ForkBinding.BindError.Full, ForkBinding.MayBind(w, pc, 1));   // one vestige at 1st level
        Assert.Equal(ForkBinding.BindError.TooHigh, ForkBinding.MayBind(w, pc, 2));
        Assert.Equal(w.Clock.TotalMs + ForkBinding.PactLength(w), p.Until);
        w.Clock.AddHours(25);
        ForkBinding.Tick(w, pc);
        Assert.Empty(ForkBinding.Pacts(pc));

        Bind(w, pc, 0, 18);                                       // 19 < 20: poor, the sign always shows
        Assert.False(ForkBinding.Pacts(pc)[0].Good);
        Assert.True(ForkBinding.SignShows(w, pc, ForkBinding.Pacts(pc)[0]));
    }

    [DataFact]
    public void ARushedBindingTakesTenOffAndMovingSpoilsIt()
    {
        var (f, w, pc) = Setup((Binder, 1)); using var _ = f;
        Cha(w, pc, 10);
        Bind(w, pc, 1, 20, rushed: true);                         // 20 + 1 − 10 = 11 vs DC 15: poor
        Assert.False(ForkBinding.Pacts(pc)[0].Good);
        pc.Locals.Ints.Remove(ForkBinding.LocalCount);
        Assert.Equal(ForkBinding.BindError.None, ForkBinding.Begin(w, pc, 1, false));
        pc.Position = pc.Position with { X = pc.Position.X + 5 };
        Assert.Equal(ForkBinding.BindError.Moved, ForkBinding.Finish(w, pc, 20));
        Assert.Empty(ForkBinding.Pacts(pc));
    }

    [DataFact]
    public void TheVestigesPowersAugmentationAndProtectionAreGivenWhileBound()
    {
        var (f, w, pc) = Setup((Binder, 6)); using var _ = f;
        Cha(w, pc, 10);
        int will = CreatureRules.SavingThrow(w, pc, NwRules.SaveWill);
        w.Clock.Hour = 23;                                        // Paimon comes only at night
        Bind(w, pc, 2, 20, augments: "Saves;Saves");              // Paimon: Dex +EBL/2; Saves twice = +2
        Assert.Equal(3, ForkBonuses.Total(w, pc, "Dex"));
        Assert.Equal(will + 2, CreatureRules.SavingThrow(w, pc, NwRules.SaveWill));
        Assert.True(ForkBonuses.Total(w, pc, "Immune:Fear") > 0); // 6th: immune to fear while bound
        pc.Locals.Ints.Remove(ForkBinding.LocalCount);
        ForkBinding.Apply(w, pc);
        Assert.Equal(0, ForkBonuses.Total(w, pc, "Dex") ?? 0);
        Assert.Equal(0, ForkBonuses.Total(w, pc, "Immune:Fear") ?? 0);
    }

    [DataFact]
    public void TooManyAugmentationsAreRefused()
    {
        var (f, w, pc) = Setup((Binder, 2)); using var _ = f;
        Assert.Equal(ForkBinding.BindError.Augments, ForkBinding.Begin(w, pc, 0, false, "Saves;Initiative"));   // 2nd level: one pick
        Assert.Equal(ForkBinding.BindError.Augments, ForkBinding.Begin(w, pc, 0, false, "Nothing"));
    }

    [DataFact]
    public void RequirementsAndTheNightAreChecked()
    {
        var (f, w, pc) = Setup((Binder, 8)); using var _ = f;
        Cha(w, pc, 10);
        Bind(w, pc, 0, 20);                                       // Amon
        Assert.Equal(ForkBinding.BindError.Requirement, ForkBinding.MayBind(w, pc, 1));   // Leraje won't come to Amon's binder
        w.Clock.Hour = 12;
        Assert.Equal(ForkBinding.BindError.Requirement, ForkBinding.MayBind(w, pc, 2));   // Paimon: night only
        w.Clock.Hour = 23;
        Assert.Equal(ForkBinding.BindError.None, ForkBinding.MayBind(w, pc, 2));
    }

    [DataFact]
    public void ExpelVestigeEndsAPactOnceADayAndCostsTheNextCheckTen()
    {
        var (f, w, pc) = Setup((Binder, 4)); using var _ = f;
        Cha(w, pc, 10);
        Bind(w, pc, 1, 20);
        Assert.Equal(ForkBinding.BindError.NoExpel, ForkBinding.Expel(w, pc, 1));
        pc.Feats.Add(9136);
        Assert.Equal(ForkBinding.BindError.None, ForkBinding.Expel(w, pc, 1, roll: 20));
        Assert.Empty(ForkBinding.Pacts(pc));
        Bind(w, pc, 1, 15);                                       // 15 + 4 − 10 = 9 < 15: poor
        Assert.False(ForkBinding.Pacts(pc)[0].Good);
        Assert.Equal(ForkBinding.BindError.ExpelUsed, ForkBinding.Expel(w, pc, 1, roll: 20));
        ForkBinding.Rested(w, pc);
        Assert.Equal(1, ForkBinding.ExpelsLeft(w, pc));
    }

    [DataFact]
    public void ImprovedBindingRaisesOnlyTheVestigeLevel()
    {
        var (f, w, pc) = Setup((Binder, 4)); using var _ = f;
        Assert.Equal(2, ForkBinding.MaxVestigeLevel(w, pc));
        pc.Feats.Add(9135);
        Assert.Equal(3, ForkBinding.MaxVestigeLevel(w, pc));      // as EBL 6
        Assert.Equal(4, ForkBinding.BinderLevel(w, pc));
    }

    [DataFact]
    public void ADailyPowerIsUsedOnceThenComesBackWithRest()
    {
        var (f, w, pc) = Setup((Binder, 6)); using var _ = f;
        Cha(w, pc, 10);
        w.Clock.Hour = 23;
        Bind(w, pc, 2, 20);
        var act = Assert.Single(ForkBinding.Acts(w, pc));
        Assert.Equal("Haste", act.Label);
        Assert.False(act.Cooling);
        Assert.Equal(ForkBinding.ActError.None, ForkBinding.UseAct(w, pc, "Haste", null));
        Assert.True(ForkBinding.Acts(w, pc)[0].Cooling);
        Assert.Equal(ForkBinding.ActError.Cooling, ForkBinding.UseAct(w, pc, "Haste", null));
        ForkBinding.Rested(w, pc);
        Assert.False(ForkBinding.Acts(w, pc)[0].Cooling);
    }

    [DataFact]
    public void NothingWorksWithPrcVersion()
    {
        var (f, w, pc) = Setup((Binder, 6)); using var _ = f;
        w.Module.Locals.Ints[ForkSystems.Variable(ForkBinding.System)] = ForkSystems.Prc;
        Assert.Equal(ForkBinding.BindError.Off, ForkBinding.Begin(w, pc, 0, false));
    }

    [DataFact]
    public void HitPointsSlipperyMindSmitesAndAurasUseRequest675()
    {
        var (f, w, pc) = Setup((Binder, 9)); using var _ = f;
        Cha(w, pc, 14);
        Bind(w, pc, 1, 20, augments: "HitPoints");               // Leraje
        Assert.Equal(5, ForkBonuses.Total(w, pc, "HP") ?? 0);    // pact augmentation +5 hit points
        Assert.True(ForkBonuses.SlipperyMind(w, pc));             // 9th: slippery mind

        Assert.Equal(ForkBinding.ActError.None, ForkBinding.UseAct(w, pc, "Smite", null));
        string tag = ForkBinding.NextTag("Smite", "ONLY:Evil");
        Assert.Equal(2, pc.Effects.Count(e => e.Tag == tag));     // +2 attack (Cha 14), +9 damage, only against evil
        Assert.True(OpenWinter.Game.Combat.ForkNextAttack.Is(pc.Effects.First(e => e.Tag == tag)));

        Assert.True(ForkBinding.SetToggle(w, pc, "Sadness", true));
        ForkBinding.Apply(w, pc);
        Assert.Equal(1, pc.Locals.Ints.GetValueOrDefault(ForkBinding.LocalOn + "Sadness"));   // fork_auraeffect's Local
        pc.Locals.Ints.Remove(ForkBinding.LocalCount);
        ForkBinding.Apply(w, pc);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkBinding.LocalOn + "Sadness"));
        Assert.Equal(0, ForkBonuses.Total(w, pc, "HP") ?? 0);
    }

    [DataFact]
    public void ABreathWithNoTargetGoesTheWayTheBinderFacesAndShows()
    {
        var (f, w, pc) = Setup((Binder, 4)); using var _ = f;
        Bind(w, pc, 0, 20);                                       // Amon: fire breath, a line 10 ft per EBL
        Creature Put(float x, float y)
        {
            var c = new Creature { Tag = "dummy", Faction = 2, Race = 6, CurrentHitPoints = 200, MaxHitPoints = 200 };
            w.AddToArea(c, pc.Area!, pc.Position + new System.Numerics.Vector3(x, y, 0), 0);
            CreatureRules.EnsureInit(w, c);
            return c;
        }
        var north = Put(0, 3);
        var east = Put(3, 0);
        pc.Facing = MathF.PI / 2;                                 // radians: north
        Assert.Equal(ForkBinding.ActError.None, ForkBinding.UseAct(w, pc, "FireBreath", null));
        Assert.True(north.CurrentHitPoints < 200);                // 4d6 fire, half on a save: at least 2
        Assert.Equal(200, east.CurrentHitPoints);
        Assert.Contains(w.System<EffectSystem>().LastingVisuals(north), v => v.Kind == "beam");   // the line shows as a beam from the binder
    }

    [DataFact]
    public void ASpellPowerCastOnTheBinderTakesItsLocationTheWayItLooks()
    {
        var (f, w, pc) = Setup((Binder, 1)); using var _ = f;
        Cha(w, pc, 10);
        var source = new MemorySource("fork 675 spell power");
        source.Set(ResKey.Of("fork_vestige_ab", ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(
            "2DA V2.0\r\n\r\n   Vestige Label Name Kind Items Shape Dice Damage Save OnSave Feet Action Cooldown Status Rounds Spell MinLevel Sign FeatRank Desc Note\r\n"
            + "0 Amon TestSpell Test_Spell ACT **** SPELL **** **** **** **** **** Free **** **** **** Slow **** 1 **** **** ****\r\n"
            + "1 Amon TestLine Test_Line ACT **** LINE 2d6 Fire **** **** 10 Free **** **** **** **** **** 1 **** **** ****\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        string impact = w.Resources.TwoDA("spells").Get(ConstructMaking.SpellNamed(w, "Slow"), "ImpactScript");
        Assert.True(impact.Length > 0);
        var script = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile(
            "void main(){ object m = GetModule(); SetLocalFloat(m, \"facing\", GetFacingFromLocation(GetSpellTargetLocation())); }", "ow_spell_loc",
            w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(script != null, error);
        w.Scripts.Register(impact, new OpenWinter.Game.Scripting.NcsProgram("ow_spell_loc", script!));
        Bind(w, pc, 0, 20);
        pc.Facing = MathF.PI / 2;                                                    // radians: north
        Assert.Equal(ForkBinding.ActError.None, ForkBinding.UseAct(w, pc, "TestSpell", null));
        Assert.Equal(90f, w.Module.Locals.Floats.GetValueOrDefault("facing"));
    }
}
