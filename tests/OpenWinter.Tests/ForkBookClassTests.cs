using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// The Streetfighter, Thief-Acrobat, Dungeon Delver, Invisible Blade, Illithid Slayer and Elocater by the book: their class
/// features in the rules, and the deeds their prerequisites ask for.
/// </summary>
public class ForkBookClassTests
{
    const int Dagger = 22, Longsword = 1, Fighter = 4, MindBlast = 789;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level, params int[] feats)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Delver");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork book classes");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(text.Replace("|", "\r\n")));
        Table("fork_classfeat", "2DA V2.0||   Feat Class|" + string.Concat(feats.Select((x, i) => $"{i} {x} {Fighter}|")));
        Table("fork_blade", $"2DA V2.0||   BaseItem|0 {Dagger}|");
        Table("classes", "2DA V2.0||   Label PreReqTable|0 Duel zcp_duel|1 Flayer zcp_flay|2 Delver zcp_delv|3 Psi zcp_psi|");
        Table("zcp_duel", "2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 Duel BLADEDUEL 0 ****|");
        Table("zcp_flay", "2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 Slain ILLITHIDSLAIN 0 ****|");
        Table("zcp_delv", "2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 Under UNDERGROUND 0 ****|");
        Table("zcp_psi", "2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 Point PSIPOINT 0 ****|1 Power PSILEVEL 1 ****|");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Fighter, Level = level });
        foreach (int x in feats) pc.Feats.Add(x);
        pc.Equipment.Clear();
        pc.LoadStage = 0;
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    static Item Wield(World w, Creature c, int baseItem, int slot = EquipSlot.RightHand)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem).SetInt("StackSize", 1));
        w.Register(item);
        c.Equipment[slot] = item;
        item.Possessor = c.Id;
        return item;
    }

    static Creature Foe(World w, Creature pc, int hp = 500, float away = 1.5f)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(away, 0, 0), 0);
        CreatureRules.MaxHitPoints(w, foe);
        foe.BaseHitPoints = foe.MaxHitPoints = foe.CurrentHitPoints = hp;
        return foe;
    }

    static void Classic(World w) => w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;

    static bool Asked(World w, Creature pc, int cls) => ProgressionRules.PrerequisiteErrors(w, pc, cls).Count > 0;

    static Creature Away(World w, Creature pc) { var c = Foe(w, pc); c.ChallengeRating = 20; return c; }

    // ------------------------------------------------------------------ Streetfighter, Thief-Acrobat, Dungeon Delver

    [DataTheory]
    [InlineData(1, 1), InlineData(2, 1), InlineData(3, 2), InlineData(5, 3)]
    public void AlwaysReadyGrowsToThree(int level, int bonus)
    {
        var (f, pc, w, _) = Setup(level, ForkRogueClassRules.FeatReady); using var _ = f;
        Assert.Equal(bonus, ForkRogueClassRules.InitiativeBonus(w, pc));
    }

    [DataFact]
    public void AgileFightingNeedsAnUnburdenedFighter()
    {
        var (f, pc, w, rules) = Setup(4, ForkRogueClassRules.FeatAgile); using var _ = f;
        Assert.Equal(2, ForkRogueClassRules.DodgeBonus(w, pc));
        var foe = Foe(w, pc);
        int Ac() { var a = rules.Context(foe, pc, null, false, new ScriptedDice(1, 10)); a.TargetDeniedDex = false; return rules.ArmorClass(a); }
        int with = Ac();
        pc.Feats.Remove(ForkRogueClassRules.FeatAgile);
        Assert.Equal(with - 2, Ac());
        pc.Feats.Add(ForkRogueClassRules.FeatAgile);
        pc.LoadStage = 1;
        Assert.Equal(0, ForkRogueClassRules.DodgeBonus(w, pc));
    }

    [DataFact]
    public void StandToughHalvesABlowThatWouldFell()
    {
        foreach (bool classic in new[] { false, true })
        {
            var (f, pc, w, rules) = Setup(5, ForkRogueClassRules.FeatTough); using var _ = f;
            if (classic) Classic(w);
            CreatureRules.MaxHitPoints(w, pc);
            pc.BaseHitPoints = pc.MaxHitPoints = pc.CurrentHitPoints = 30;
            pc.Locals.Ints[ForkRogueClassRules.ToughLocal] = 1;
            var combat = w.System<CombatSystem>();
            combat.Dice = new ScriptedDice(1, 20);                                    // the save is made
            var foe = Foe(w, pc);
            var o = new AttackOutcome { Context = rules.Context(foe, pc, null, false, combat.Dice), Damage = new DamageRoll() };
            o.Damage.ByType[CombatK.DamageSlashing] = 10;
            ForkRogueClassRules.StandTough(w, o, pc);
            Assert.Equal(classic ? 5 : 0, o.Damage.ByType[CombatK.DamageSlashing]);
            if (!classic) Assert.Equal(5, Nonlethal.Of(pc));
        }
    }

    [DataFact]
    public void TheDelverKnowsTheUnderground()
    {
        var (f, pc, w, _) = Setup(7, ForkRogueClassRules.FeatDelving, ForkRogueClassRules.FeatStone); using var _ = f;
        Assert.Equal(3, ForkRogueClassRules.TrapSave(w, pc));
        int Skill(string label) { var t = w.Resources.TwoDA("skills"); for (int i = 0; i < t.RowCount; i++) if (t.Get(i, "Label") == label) return i; return -1; }
        int search = Skill("Search");
        pc.Area!.Are.SetInt("Flags", 0);
        Assert.Equal(0, ForkRogueClassRules.SkillBonus(w, pc, search));
        pc.Area!.Are.SetInt("Flags", 2);
        Assert.Equal(2, ForkRogueClassRules.SkillBonus(w, pc, search));
        Assert.Equal(0, ForkRogueClassRules.Blindsense(w, pc));
        pc.Effects.Add(new Effect { Type = 1, Tag = ForkRogueClassRules.BlindsenseTag });
        Assert.Equal(30, ForkRogueClassRules.Blindsense(w, pc));
        Assert.False(ForkRogueClassRules.TakesTen(w, pc, search));
        pc.Feats.Add(ForkRogueClassRules.FeatMastery);
        pc.Locals.Ints[ForkRogueClassRules.MasterLocal + search] = 1;
        Assert.True(ForkRogueClassRules.TakesTen(w, pc, search));
    }

    // ------------------------------------------------------------------ the deeds

    [DataFact]
    public void OnlyAnHonestDuelWithBladesCounts()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var combat = w.System<CombatSystem>();
        void Kill(Creature foe, Item weapon, Action<Creature>? between = null)
        {
            foe.BaseHitPoints = foe.MaxHitPoints = foe.CurrentHitPoints = 2;
            combat.Dice = new ScriptedDice(1, 19);
            for (int i = 0; i < 20 && !foe.IsDead; i++)
            {
                foe.CurrentHitPoints = i == 0 ? 2 : foe.CurrentHitPoints;
                between?.Invoke(foe);
                if (!foe.IsDead) combat.Resolve(rules.Context(pc, foe, weapon, false, combat.Dice));
            }
            Assert.True(foe.IsDead);
        }
        Assert.True(Asked(w, pc, 0));
        var sword = Wield(w, pc, Longsword);
        var a = Away(w, pc); Kill(a, sword);
        Assert.True(Asked(w, pc, 0));                                              // not a blade
        var dagger = Wield(w, pc, Dagger);
        var b = Foe(w, pc); b.ChallengeRating = 1; Kill(b, dagger);
        Assert.True(Asked(w, pc, 0));                                              // no worthy opponent
        var c = Away(w, pc); var helper = Foe(w, pc);
        Kill(c, dagger, x => { x.MaxHitPoints = 50; x.CurrentHitPoints = 1; HitPoints.Damage(w, x, helper.Id, new Dictionary<int, int> { [CombatK.DamageFire] = 0 }); ForkDeeds.Hurt(w, x, helper.Id, false); });
        Assert.True(Asked(w, pc, 0));                                              // somebody else had a hand in it
        var d = Away(w, pc); Kill(d, dagger);
        Assert.False(Asked(w, pc, 0));
        Assert.True(ForkDeeds.Has(pc, ForkDeeds.Duel));
    }

    [DataFact]
    public void TheDeedGoesWithTheSkin()
    {
        var (f, pc, w, _) = Setup(5); using var _ = f;
        var skin = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 73).SetInt("StackSize", 1));
        w.Register(skin);
        pc.Equipment[EquipSlot.CreatureArmour] = skin;
        var flayer = Foe(w, pc); flayer.AppearanceType = 414;
        Assert.True(Asked(w, pc, 1));
        HitPoints.Kill(w, flayer, pc.Id);
        Assert.False(Asked(w, pc, 1));
        pc.Locals.Ints.Clear();
        Assert.False(Asked(w, pc, 1));
    }

    [DataFact]
    public void HalfALevelAloneUndergroundWithinAWeekMakesADelver()
    {
        var (f, pc, w, _) = Setup(3); using var _ = f;
        int floor = CreatureRules.XPForLevel(w, 3), half = (CreatureRules.XPForLevel(w, 4) - floor) / 2;
        pc.Experience = floor;
        pc.Area!.Are.SetInt("Flags", 0);
        CreatureRules.SetXP(w, pc, floor + half);
        Assert.True(Asked(w, pc, 2));                                              // in the open
        pc.Experience = floor;
        pc.Area!.Are.SetInt("Flags", 2);
        ForkDeeds.Tick(w, pc);
        CreatureRules.SetXP(w, pc, floor + half / 2);
        Assert.True(Asked(w, pc, 2));
        w.Clock.AddHours(24L * (8));
        CreatureRules.SetXP(w, pc, floor + half);                                  // too long: a new week began
        Assert.True(Asked(w, pc, 2));
        pc.Area!.Are.SetInt("Flags", 0);                                           // up for air, which counts for nothing
        ForkDeeds.Tick(w, pc);
        CreatureRules.SetXP(w, pc, floor + half / 2 + half);
        Assert.True(Asked(w, pc, 2));
        pc.Area!.Are.SetInt("Flags", 2);
        CreatureRules.SetXP(w, pc, floor + 2 * half + 1);
        Assert.False(Asked(w, pc, 2));
    }

    [DataFact]
    public void AYearWithoutSunlightMakesADelverToo()
    {
        var (f, pc, w, _) = Setup(3); using var _ = f;
        pc.Area!.Are.SetInt("Flags", 1);                                           // a house
        ForkDeeds.Tick(w, pc);
        w.Clock.AddHours(24L * (ForkDeeds.SunlessDays - 1));
        ForkDeeds.Tick(w, pc);
        Assert.False(ForkDeeds.Has(pc, ForkDeeds.Ordeal));
        w.Clock.AddHours(24L * (1));
        ForkDeeds.Tick(w, pc);
        Assert.True(ForkDeeds.Has(pc, ForkDeeds.Ordeal));
    }

    [DataFact]
    public void PsionicPrerequisitesAreTheTabletopRulesOnly()
    {
        var (f, pc, w, _) = Setup(3); using var _ = f;
        Assert.Equal(2, ProgressionRules.PrerequisiteErrors(w, pc, 3).Count);
        Classic(w);
        Assert.Empty(ProgressionRules.PrerequisiteErrors(w, pc, 3));
    }

    // ------------------------------------------------------------------ Invisible Blade, Illithid Slayer

    [DataFact]
    public void UnfetteredDefenseIsHeldToTheClassLevel()
    {
        var (f, pc, w, _) = Setup(2, ForkClassRules.FeatUnfettered); using var _ = f;
        pc.Abilities[NwRules.AbilityInt] = 18;
        Wield(w, pc, Dagger);
        Assert.Equal(2, ForkClassRules.UnfetteredDefense(w, pc));
        pc.Classes[0].Level = 5;
        Assert.Equal(4, ForkClassRules.UnfetteredDefense(w, pc));
    }

    [DataFact]
    public void BlastFeedbackStunsTheBlasterThatFailsItsOwnSave()
    {
        var (f, pc, w, _) = Setup(10, ForkPsiClassRules.FeatBlastFeedback); using var _ = f;
        var flayer = Foe(w, pc);
        bool Stunned() => flayer.Effects.Any(e => e.Type == CombatK.EffectStunned);
        ForkPsiClassRules.Withstood(w, pc, NwRules.SaveWill, 100, flayer, 0);
        Assert.False(Stunned());                                                   // some other spell
        bool failed = false;
        for (int i = 0; i < 200 && !failed; i++)                                   // a natural 20 saves
        {
            ForkPsiClassRules.Withstood(w, pc, NwRules.SaveWill, 100, flayer, MindBlast);
            failed = Stunned();
        }
        Assert.True(failed);
    }

    [DataFact]
    public void IllithidSenseTellsOfOneNearAndNotOfOneFar()
    {
        var (f, pc, w, _) = Setup(1, ForkPsiClassRules.FeatIllithidSense); using var _ = f;
        var flayer = Foe(w, pc, away: 5); flayer.AppearanceType = 413;
        Assert.True(ForkPsiClassRules.SensesIllithid(w, pc));
        flayer.Position = pc.Position + new Vector3(19, 0, 0);
        Assert.False(ForkPsiClassRules.SensesIllithid(w, pc));
    }

    [DataFact]
    public void AMindLetOpenIsNotImmune()
    {
        var (f, pc, w, _) = Setup(9, ForkClassRules.FeatCerebralImmunity, ForkClassRules.FeatCerebralBlind); using var _ = f;
        pc.Locals.Ints[ForkClassRules.PsionicFocusLocal] = 1;
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunityMind));
        Assert.True(ForkPsiClassRules.Blind(w, pc));
        pc.Locals.Ints[ForkPsiClassRules.OpenMindLocal] = 1;
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityMind));
        pc.Locals.Ints[ForkClassRules.PsionicFocusLocal] = 0;
        Assert.False(ForkPsiClassRules.Blind(w, pc));
    }

    [DataFact]
    public void LucidBufferStandsUnderBothRules()
    {
        var (f, pc, w, _) = Setup(3); using var _ = f;
        bool Saves(int dc, int type) => CreatureRules.RollSave(w, pc, NwRules.SaveWill, dc, type, random: _ => 9) == CreatureRules.SaveSucceeded;
        foreach (int classic in new[] { 0, 1 })
        {
            w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = classic;
            pc.Feats.Remove(CreatureRules.FeatLucidBuffer);
            int most = 1;
            while (Saves(most + 1, NwRules.SaveTypeMind)) most++;
            pc.Feats.Add(CreatureRules.FeatLucidBuffer);
            Assert.True(Saves(most + 4, NwRules.SaveTypeMind));
            Assert.False(Saves(most + 5, NwRules.SaveTypeMind));
            Assert.False(Saves(most + 4, NwRules.SaveTypePoison));
        }
    }

    // ------------------------------------------------------------------ Elocater

    [DataFact]
    public void ScornEarthSinksTenFeetARoundAndSwaysItsBlows()
    {
        var (f, pc, w, _) = Setup(1, CreatureRules.FeatScornEarth); using var _ = f;
        pc.FlightAltitude = 3.5f;
        Assert.True(ForkPsiClassRules.Sinks(w, pc));
        CreatureRules.StepAltitude(pc, 6f, w);
        Assert.Equal(3.5f - 10 * CreatureRules.FeetToMeters, pc.FlightAltitude, 3);
        Assert.Equal([-1, -2, -3, -4, -5, -5], Enumerable.Range(0, 6).Select(_ => ForkPsiClassRules.Unsteady(w, pc)));
        pc.FlightAltitude = CreatureRules.HoverHeight;
        Assert.Equal(0, ForkPsiClassRules.Unsteady(w, pc));
        Classic(w);
        pc.FlightAltitude = 3.5f;
        Assert.False(ForkPsiClassRules.Sinks(w, pc));
    }

    [DataFact]
    public void SidestepChargeDodgesAndStrikesBack()
    {
        var (f, pc, w, rules) = Setup(5, ForkPsiClassRules.FeatSidestepCharge); using var _ = f;
        var foe = Foe(w, pc);
        var a = rules.Context(foe, pc, null, false, new ScriptedDice(1, 10));
        a.TargetDeniedDex = false;
        Assert.Equal(4, ForkPsiClassRules.SidestepBonus(w, a));
        a.TargetDeniedDex = true;
        Assert.Equal(0, ForkPsiClassRules.SidestepBonus(w, a));
    }

    [DataFact]
    public void DimensionSpringStrikesOnceAndComesBack()
    {
        var (f, pc, w, _) = Setup(9); using var _ = f;
        var combat = w.System<CombatSystem>();
        Wield(w, pc, Longsword);
        var foe = Foe(w, pc, away: 5);
        var start = pc.Position;
        combat.Dice = new ScriptedDice(1, 19);
        int swings = 0;
        combat.AttackResolved += _ => swings++;
        Assert.True(combat.DimensionSpring(pc, foe));
        Assert.True(Vector3.Distance(start, pc.Position) < 0.6f);
        Assert.Equal(1, swings);
        Assert.True(foe.CurrentHitPoints < 500);
    }
}
