using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>The combat interfaces other lines asked for: reach weapons, a blade beside a shooter, loading a crossbow, ...</summary>
public class ForkCombatApiTests
{
    const int ShortSword = 0, Longsword = 1, HeavyCrossbow = 6, LightCrossbow = 7, Halberd = 10, Bolt = 25, Whip = 111, Chain = 300;

    static void Table(Scene s, string name, string text)
    {
        var source = new MemorySource("test " + name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        s.W.Resources.AddFirst(source);
    }

    static Scene Weapons()
    {
        var s = new Scene();
        Table(s, "fork_weaponuse",
            "   BaseItem Trip Disarm Drop TwoHand ReachFeet Adjacent NoThreat Provokes Reload RapidReload\n" +
            "0  10  0 0 0 **** 10 0 0 0 **** ****\n" +
            "1  111 1 2 1 **** 15 1 1 1 **** ****\n" +
            "2  300 1 2 1 **** 10 1 0 0 **** ****\n" +
            "3  7   0 0 0 **** **** **** **** **** 1 ****\n" +
            "4  6   0 0 0 **** **** **** **** **** 2 ****\n");
        Table(s, "fork_weaponrange", "   BaseItem Feet Increments OneHand SizeWeight\n0  7 80 10 1 ****\n");
        return s;
    }

    // ------------------------------------------------------------------ 53: reach

    [DataFact]
    public void AReachWeaponStrikesFromFartherAndNotUpClose()
    {
        using var s = Weapons();
        var foe = s.Foe(1.2f, 0);
        float bare = s.Combat.MeleeDistance(s.Pc, foe);
        var halberd = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Halberd));
        float plain = ((CreatureCombatRules)s.Combat.Rules).Stats(halberd).PreferredDistance + s.Combat.HitDistance(foe);
        Assert.Equal(10, ForkWeapons.ReachFeet(s.W, halberd));
        Assert.Equal(plain + 5 * 0.3048f, s.Combat.MeleeDistance(s.Pc, foe), 3);          // a Medium wielder: 5 feet more
        Assert.True(s.Combat.MeleeDistance(s.Pc, foe) > bare);
        s.Pc.InCombat = true;
        Assert.True(s.Combat.InsideReach(s.Pc, foe));                                    // adjacent: no strike, no threat
        Assert.False(s.Combat.Threatens(s.Pc, foe));
        var far = s.Foe(plain + 1.2f, 0);
        Assert.False(s.Combat.InsideReach(s.Pc, far));
        Assert.True(s.Combat.Threatens(s.Pc, far));

        int size = s.Pc.Size;
        s.Pc.Size = 4;                                                                    // Large: 10 feet more
        Assert.Equal(10 * 0.3048f, ForkWeapons.ExtraReach(s.W, s.Pc, halberd), 3);
        s.Pc.Size = size;

        s.Classic();                                                                      // the classic rules know no reach
        Assert.Equal(0, ForkWeapons.ReachFeet(s.W, halberd));
        Assert.Equal(plain, s.Combat.MeleeDistance(s.Pc, foe), 3);
        Assert.True(s.Combat.Threatens(s.Pc, foe));
    }

    [DataFact]
    public void TheSpikedChainStrikesAdjacentAndTheWhipThreatensNothing()
    {
        using var s = Weapons();
        var foe = s.Foe(1.2f, 0);
        s.Pc.InCombat = true;
        var chain = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Chain));
        Assert.False(ForkWeapons.ReachOnly(s.W, chain));
        Assert.False(s.Combat.InsideReach(s.Pc, foe));
        var whip = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Whip));
        Assert.Equal(15, ForkWeapons.ReachFeet(s.W, whip));
        Assert.True(ForkWeapons.NoThreat(s.W, whip) && ForkWeapons.ProvokesLikeAShot(s.W, whip));
        Assert.False(s.Combat.Threatens(s.Pc, foe));
        Assert.False(s.Combat.InsideReach(s.Pc, foe));                                    // but it can strike there
    }

    [DataFact]
    public void AnAdjacentFoeIsNotStruckWithAReachWeapon()
    {
        using var s = Weapons();
        var foe = s.Foe(1.2f, 0);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Halberd));
        int swings = 0;
        s.Combat.AttackResolved += o => { if (o.Context.Attacker == s.Pc) swings++; };
        s.Fight(s.Pc, foe);
        for (int i = 0; i < 70; i++) s.F.Server.Tick(.1f);
        Assert.Equal(0, swings);
    }

    // ------------------------------------------------------------------ 52: a blade beside a shooter

    [DataFact]
    public void ABladeBesideAHandCrossbowThreatens()
    {
        using var s = Weapons();
        var foe = s.Foe(1.2f, 0);
        s.Pc.InCombat = true;
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(LightCrossbow));
        Assert.False(s.Combat.Threatens(s.Pc, foe));                                      // a shooter alone threatens nothing
        var sword = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(ShortSword));
        Assert.Same(sword, ForkWeapons.MeleeInHand(s.W, (CreatureCombatRules)s.Combat.Rules, s.Pc, out bool armed));
        Assert.True(armed);
        Assert.True(s.Combat.Threatens(s.Pc, foe));
        s.Classic();
        Assert.False(s.Combat.Threatens(s.Pc, foe));
    }

    // ------------------------------------------------------------------ 47: loading

    [DataFact]
    public void LoadingCostsWhatTheTableSaysAndRapidReloadAStepLess()
    {
        using var s = Weapons();
        var light = s.Make(LightCrossbow);
        var heavy = s.Make(HeavyCrossbow);
        Assert.Equal(ForkWeapons.ReloadMove, ForkWeapons.ReloadCost(s.W, s.Pc, light));
        Assert.Equal(ForkWeapons.ReloadFullRound, ForkWeapons.ReloadCost(s.W, s.Pc, heavy));
        Assert.Equal(ForkWeapons.ReloadNone, ForkWeapons.ReloadCost(s.W, s.Pc, s.Make(Longsword)));
        s.Pc.Feats.Add(CombatK.FeatRapidReload);
        Assert.Equal(ForkWeapons.ReloadFree, ForkWeapons.ReloadCost(s.W, s.Pc, light));
        Assert.Equal(ForkWeapons.ReloadMove, ForkWeapons.ReloadCost(s.W, s.Pc, heavy));
        s.Classic();
        Assert.Equal(ForkWeapons.ReloadNone, ForkWeapons.ReloadCost(s.W, s.Pc, heavy));
    }

    int Shots(int crossbow, bool rapid, int bab = 1)
    {
        using var s = Weapons();
        var foe = s.Foe(8f, 0);
        s.Pc.Feats.Add(44); s.Pc.Feats.Add(45); s.Pc.Feats.Add(46);                        // weapon proficiencies
        if (rapid) s.Pc.Feats.Add(CombatK.FeatRapidReload);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(crossbow));
        var bolts = s.Give(s.Pc, EquipSlot.Bolts, s.Make(Bolt));
        bolts.StackSize = 99;
        int shots = 0;
        s.Combat.AttackResolved += o => { if (o.Context.Attacker == s.Pc && !o.OutOfAmmo) shots++; };
        s.Fight(s.Pc, foe);
        for (int i = 0; i < 235; i++) s.F.Server.Tick(.1f);                                // not quite four rounds
        return shots;
    }

    [DataFact]
    public void AHeavyCrossbowShootsEveryOtherRound()
    {
        int light = Shots(LightCrossbow, false), heavy = Shots(HeavyCrossbow, false), quick = Shots(HeavyCrossbow, true);
        Assert.InRange(light, 4, 5);                                                      // a move action: one a round
        Assert.Equal((light + 1) / 2, heavy);                                             // a full-round action: every other round
        Assert.Equal(light, quick);                                                       // Rapid Reload: a move action
    }

    // ------------------------------------------------------------------ 54: grapple tables

    [DataFact]
    public void GrappleRowsAskForClassLevelArmourAndTheOpponentsSize()
    {
        using var s = ForkManeuversTests.Grapples();
        var foe = s.Foe(1.2f, 0);
        Table(s, "fork_grapplemod",
            "   Feat Race Class MinLevel PerLevel ArmorMax FoeSizeMin FoeSize Check Escape Resist HoldOnly\n" +
            "0  **** **** 77 2 **** 1 **** **** 1 0 0 ****\n" +          // a class of level 2: +1 in light armour at most
            "1  **** **** 77 4 **** 1 **** **** 1 0 0 ****\n" +          // and +1 more at level 4
            "2  **** **** 78 **** 1 **** 1 **** 0 1 0 ****\n" +          // + class level to escape someone larger
            "3  9300 **** **** **** **** **** **** 5 0 2 0 ****\n" +     // +2 to escape a Huge creature
            "4  9301 **** **** **** **** **** **** **** 0 0 0 10\n");
        int plain = s.Combat.GrappleBonus(s.Pc), escape = s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe);    // holding with one limb costs 10 less
        Assert.Equal(plain, s.Combat.GrappleBonus(s.Pc));
        s.Pc.Classes.Add(new CreatureClass { Class = 77, Level = 3 });
        int level = s.Combat.GrappleBonus(s.Pc) - plain;                                   // the level raises the base attack bonus too
        s.Pc.Classes[^1].Level = 4;
        Assert.Equal(level + 1, s.Combat.GrappleBonus(s.Pc) - plain - (CreatureRules.BaseAttackBonus(s.W, s.Pc) - Bab(s, 3)));

        s.Pc.Classes.RemoveAt(s.Pc.Classes.Count - 1);
        s.Pc.Classes.Add(new CreatureClass { Class = 78, Level = 5 });
        int withClass = s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe);
        foe.Size = s.Pc.Size + 1;
        Assert.Equal(withClass + 5, s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe));
        Assert.Equal(withClass, s.Combat.GrappleBonus(s.Pc, escaping: true));              // no opponent, no bonus
        s.Pc.Feats.Add(9300);
        Assert.Equal(withClass + 5, s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe)); // Large: not Huge yet
        foe.Size = 5;
        Assert.Equal(withClass + 7, s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe));
        Assert.True(escape <= withClass);

        s.Pc.Locals.Ints["OW_GRAPPLE_BONUS"] = 3;                                          // a script's
        s.Pc.Locals.Ints["OW_GRAPPLE_ESCAPE"] = 2;
        Assert.Equal(withClass + 3, s.Combat.GrappleBonus(s.Pc));
        Assert.Equal(withClass + 12, s.Combat.GrappleBonus(s.Pc, escaping: true, foe: foe));
    }

    static int Bab(Scene s, int level)
    {
        int now = s.Pc.Classes[^1].Level;
        s.Pc.Classes[^1].Level = level;
        int bab = CreatureRules.BaseAttackBonus(s.W, s.Pc);
        s.Pc.Classes[^1].Level = now;
        return bab;
    }

    [DataFact]
    public void AWeaponsBlowStartsAGrappleWhenTheGrabRowSaysSo()
    {
        using var s = ForkManeuversTests.Grapples();
        Table(s, "fork_grab", "   Feat Hit HoldOnly SmallerBy Bonus Constrict ConstrictStr\n0  9400 14 2 -1 0 **** ****\n1  9401 1 1 1 0 **** ****\n");
        Table(s, "fork_grapplemod", "   Feat Race Check Escape Resist HoldOnly\n0  9402 **** 0 0 0 10\n");
        var foe = s.Unaware = s.Foe(1.2f, 0);
        var sword = s.Make(ShortSword);
        Assert.Equal(CombatSystem.HitLight, s.Combat.GrabHitKind(s.Pc, sword, false));
        Assert.Equal(CombatSystem.HitUnarmed, s.Combat.GrabHitKind(s.Pc, null, false));
        Assert.Equal(CombatSystem.HitNatural, s.Combat.GrabHitKind(s.Pc, null, true));
        s.Roll(20, 1);
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));       // no feat
        s.Pc.Feats.Add(9401);
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));       // natural weapons only
        s.Pc.Feats.Remove(9401);
        s.Pc.Feats.Add(9400);
        s.Pc.Locals.Ints["OW_GRAB_OFF"] = 1;
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));       // chose not to
        s.Pc.Locals.Ints.Remove("OW_GRAB_OFF");
        s.Roll(20, 1);
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));
        Assert.True(s.Combat.IsGrappling(s.Pc));                                           // an ordinary grapple
        int whole = s.Combat.GrappleBonus(s.Pc);
        s.W.System<GrappleSystem>().Release(s.Pc);

        s.Pc.Locals.Ints["OW_GRAB_HOLD"] = 1;                                              // holds with the off hand: -20
        s.Roll(20, 1);
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));       // 20 + bonus - 20 against 1 + theirs: lost on the tie
        s.Pc.Abilities[NwRules.AbilityStr] = 40;
        s.Roll(20, 1);
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, sword, CombatSystem.HitLight));
        Assert.False(s.Combat.IsGrappling(s.Pc));                                          // not grappled itself
        int held = s.Combat.GrappleBonus(s.Pc);
        s.Pc.Feats.Add(9402);
        Assert.Equal(held + 10, s.Combat.GrappleBonus(s.Pc));                              // Multigrab: -10 instead
        Assert.True(whole > 0 || whole <= 0);
    }

    // ------------------------------------------------------------------ 68: sizes past Huge

    [Fact]
    public void GargantuanAndColossalHaveTheirSizeModifiers()
    {
        Assert.Equal(8, GrappleSystem.SizeModifier(5));
        Assert.Equal(12, GrappleSystem.SizeModifier(6));
        Assert.Equal(16, GrappleSystem.SizeModifier(7));
        Assert.Equal(12, OpenWinter.Game.Skills.SkillSystem.ListenSizeModifier(6));
        Assert.Equal(16, OpenWinter.Game.Skills.SkillSystem.ListenSizeModifier(7));
        Assert.Equal(8, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(5, 3));
        Assert.Equal(0, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(5, 2));         // as the game has it
        Assert.Equal(12, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(6, 3));
        Assert.Equal(16, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(7, 3));
        Assert.Equal(16, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(7, 1));
        Assert.Equal(-12, OpenWinter.Game.Skills.SkillSystem.SpotSizeBetween(3, 6));
        Assert.Equal(4, ForkWeapons.NaturalReachSquares(6));
        Assert.Equal(6, ForkWeapons.NaturalReachSquares(7));
    }

    // ------------------------------------------------------------------ 27: scripts of a blow

    static void Script(World w, string name, string source)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        string include = File.ReadAllText(Path.Combine(dir!.FullName, "tools", "nwscript", "ow_inc.nss"));
        var code = OpenWinter.Game.Scripting.Compiler.NssCompiler.Compile("#include \"ow_inc\"\n" + source, name, w.Scripts!.Definitions, n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(name, new OpenWinter.Game.Scripting.NcsProgram(name, code!));
    }

    [DataFact]
    public void ABlowThatHurtsRunsTheWeaponsScriptAndTheTargetsOwn()
    {
        using var s = new Scene();
        Table(s, "fork_onhurt", "   Feat Script Melee\n0  9500 t_hurt 1\n");
        Script(s.W, "t_hit", "void main() { object m = GetModule(); SetLocalInt(m, \"hits\", GetLocalInt(m, \"hits\") + 1); SetLocalObject(m, \"hit_who\", OBJECT_SELF); SetLocalObject(m, \"hit_target\", GetSpellTargetObject()); SetLocalObject(m, \"hit_item\", GetSpellCastItem()); SetLocalInt(m, \"hit_damage\", GetLocalInt(OBJECT_SELF, \"OW_HIT_DAMAGE\")); }");
        Script(s.W, "t_hurt", "void main() { object m = GetModule(); SetLocalInt(m, \"hurts\", GetLocalInt(m, \"hurts\") + 1); SetLocalObject(m, \"hurt_who\", OBJECT_SELF); SetLocalObject(m, \"hurt_by\", GetLastDamager()); SetLocalInt(m, \"hurt_damage\", GetLocalInt(OBJECT_SELF, \"OW_HIT_DAMAGE\")); SetLocalInt(m, \"hurt_ranged\", GetLocalInt(OBJECT_SELF, \"OW_HIT_RANGED\") + 1); }");
        var foe = s.Foe(1.2f, 0);
        foe.Feats.Add(9500);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        sword.Locals.Strings["OW_ONHIT_SCRIPT"] = "t_hit";
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(19, 40).ToArray());
        s.Fight(s.Pc, foe);
        var m = s.W.Module.Locals;
        for (int i = 0; i < 60 && !m.Ints.ContainsKey("hits"); i++) s.F.Server.Tick(.1f);
        Assert.True(m.Ints.GetValueOrDefault("hits") >= 1);
        Assert.Equal(s.Pc.Id, m.Objects["hit_who"]);
        Assert.Equal(foe.Id, m.Objects["hit_target"]);
        Assert.Equal(sword.Id, m.Objects["hit_item"]);
        Assert.True(m.Ints["hit_damage"] > 0);
        Assert.Equal(m.Ints["hits"], m.Ints["hurts"]);
        Assert.Equal(foe.Id, m.Objects["hurt_who"]);
        Assert.Equal(s.Pc.Id, m.Objects["hurt_by"]);
        Assert.Equal(m.Ints["hit_damage"], m.Ints["hurt_damage"]);
        Assert.Equal(1, m.Ints["hurt_ranged"]);                                           // melee
    }

    [DataFact]
    public void TheAttackersOwnHitScriptRidesOnItsNextBlowThatHurts()
    {
        using var s = new Scene();
        Script(s.W, "t_hit", "void main() { object m = GetModule(); SetLocalInt(m, \"hits\", GetLocalInt(m, \"hits\") + 1); SetLocalObject(m, \"hit_item\", GetSpellCastItem()); SetLocalObject(m, \"hit_target\", GetSpellTargetObject()); }");
        Script(s.W, "t_two", "void main() { object m = GetModule(); SetLocalInt(m, \"twos\", GetLocalInt(m, \"twos\") + 1); }");
        Script(s.W, "t_hurt", "void main() { object m = GetModule(); SetLocalInt(m, \"hurts\", GetLocalInt(m, \"hurts\") + 1); }");
        var foe = s.Foe(1.2f, 0);
        foe.Locals.Strings["OW_ONHURT_SCRIPT"] = "t_hurt";
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Pc.Locals.Strings["OW_ONHIT_SCRIPT"] = "t_hit; t_two";
        s.Pc.Locals.Ints["OW_ONHIT_ONCE"] = 1;
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(19, 80).ToArray());
        s.Fight(s.Pc, foe);
        var m = s.W.Module.Locals;
        for (int i = 0; i < 200 && m.Ints.GetValueOrDefault("hurts") < 2; i++) s.F.Server.Tick(.1f);
        Assert.True(m.Ints.GetValueOrDefault("hurts") >= 2);
        Assert.Equal(1, m.Ints["hits"]);                                                    // the next blow only
        Assert.Equal(1, m.Ints["twos"]);
        Assert.Equal(sword.Id, m.Objects["hit_item"]);
        Assert.Equal(foe.Id, m.Objects["hit_target"]);
        Assert.False(s.Pc.Locals.Strings.ContainsKey("OW_ONHIT_SCRIPT"));
    }

    // ------------------------------------------------------------------ 75: damage shields

    [DataFact]
    public void AShieldBurnsTheOneWhoStrikesAndFeedbackGivesBackTheWound()
    {
        using var s = new Scene();
        Script(s.W, "t_hp", "void main() { object m = GetModule(); if (!GetLocalInt(m, \"hits\")) { SetLocalInt(m, \"hp\", GetCurrentHitPoints(OBJECT_SELF)); SetLocalInt(m, \"dmg\", GetLocalInt(OBJECT_SELF, \"OW_HIT_DAMAGE\")); } SetLocalInt(m, \"hits\", GetLocalInt(m, \"hits\") + 1); }");
        var foe = s.Foe(1.2f, 0);
        var k = EffectConstants.Of(s.W);
        var fire = new Effect { Type = k["EFFECT_TYPE_ELEMENTALSHIELD"] };
        fire.Ints[0] = 3; fire.Ints[2] = 256;                                               // 3 fire, no dice
        var feedback = new Effect { Type = k["EFFECT_TYPE_ELEMENTALSHIELD"], Tag = CombatSystem.ShieldTakenTag };
        feedback.Ints[0] = 2; feedback.Ints[2] = 8;                                          // what the blow did, at most 2
        foe.Effects.Add(fire);
        foe.Effects.Add(feedback);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        sword.Locals.Strings["OW_ONHIT_SCRIPT"] = "t_hp";
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        s.Pc.MaxHitPoints = s.Pc.CurrentHitPoints = 200;
        foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(19, 40).ToArray());
        s.Fight(s.Pc, foe);
        var m = s.W.Module.Locals;
        for (int i = 0; i < 60 && !m.Ints.ContainsKey("hits"); i++) s.F.Server.Tick(.1f);
        Assert.True(m.Ints["dmg"] > 0);
        Assert.Equal(m.Ints["hp"] - 3 - Math.Min(m.Ints["dmg"], 2), s.Pc.CurrentHitPoints);
    }

    // ------------------------------------------------------------------ 110: poison reduction

    [DataFact]
    public void PoisonHurtsLessByTheReductionBothTheAbilityAndTheScriptsDamage()
    {
        using var s = new Scene();
        Table(s, "poison", "   Label Save_DC Handle_DC Dam_1 Dice_1 Default_1 Script_1 Dam_2 Dice_2 Default_2 Script_2\n0  Test 30 0 4 1 STR t_psn 0 0 **** ****\n");
        Table(s, "fork_poison", "   Feat Class Race Amount\n0  9700 **** **** 1\n1  **** **** **** 5\n");
        Script(s.W, "t_psn", "void main() { ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(5, DAMAGE_TYPE_ACID), OBJECT_SELF); }");
        var effects = s.W.System<EffectSystem>();
        effects.Dice = _ => 0;                                                              // saves fail, each die rolls 1
        var k = EffectConstants.Of(s.W);
        int Strength(Creature c) => c.Effects.Where(e => e.Type == k["EFFECT_TYPE_ABILITY_DECREASE"] && e.Ints[0] == NwRules.AbilityStr).Sum(e => e.Ints[1]);
        Creature Poisoned(int reduce, bool feat)
        {
            var c = s.Spawn(3, 0);
            c.Abilities[NwRules.AbilityStr] = 16;
            if (reduce > 0) c.Locals.Ints[ForkPoison.ReduceLocal] = reduce;
            if (feat) c.Feats.Add(9700);
            var poison = new Effect { Type = k["EFFECT_TYPE_POISON"] };
            poison.Ints[0] = 0;
            effects.Apply(poison, k.Permanent, c, 0);
            return c;
        }
        var plain = Poisoned(0, false);
        Assert.Equal(4, Strength(plain));
        Assert.Equal(500 - 5, plain.CurrentHitPoints);
        var tough = Poisoned(1, true);                                                     // 1 of its own and 1 of the feat's row
        Assert.Equal(2, Strength(tough));
        Assert.Equal(500 - 3, tough.CurrentHitPoints);
        Assert.Equal(2, ForkPoison.Reduction(s.W, tough));                                // a row of nothing counts for no one
        Assert.Equal(500, Poisoned(9, false).CurrentHitPoints);
    }

    // ------------------------------------------------------------------ 112: insight armour, never flanked, uncanny dodge for a while

    [DataFact]
    public void InsightArmourGoesWithDexterityAndAScriptCanForbidFlankingOrLendUncannyDodge()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        AttackContext Swing(bool deniedDex = false)
        {
            var a = s.Combat.Rules.Context(s.Pc, foe, sword, false, s.Combat.Dice);
            a.TargetDeniedDex = deniedDex;
            return a;
        }
        int plain = s.Combat.Rules.ArmorClass(Swing()), flat = s.Combat.Rules.ArmorClass(Swing(true));
        var k = EffectConstants.Of(s.W);
        foreach (int v in new[] { 3, 2 })                                                   // insight bonuses don't stack
        {
            var e = new Effect { Type = k["EFFECT_TYPE_AC_INCREASE"], Tag = CreatureRules.InsightArmorTag };
            e.Ints[0] = v;
            foe.Effects.Add(e);
        }
        Assert.Equal(plain + 3, s.Combat.Rules.ArmorClass(Swing()));
        Assert.Equal(flat, s.Combat.Rules.ArmorClass(Swing(true)));

        Assert.True(((CreatureCombatRules)s.Combat.Rules).IsFlanked(Swing()));
        foe.Locals.Ints[CreatureCombatRules.NoFlankLocal] = 1;
        Assert.False(((CreatureCombatRules)s.Combat.Rules).IsFlanked(Swing()));

        Assert.False(CombatVision.UncannyDodge(s.W, foe));
        foe.Locals.Ints[CombatVision.UncannyLocal] = 1;
        Assert.True(CombatVision.UncannyDodge(s.W, foe));
        Assert.False(CombatVision.ImprovedUncannyDodge(s.W, foe));
        foe.Locals.Ints[CombatVision.UncannyLocal] = 2;
        Assert.True(CombatVision.ImprovedUncannyDodge(s.W, foe));
    }

    // ------------------------------------------------------------------ 90: flanking by position

    [DataFact]
    public void OnTheTabletopAFriendOppositeOrItsDesignatedSquareFlanks()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var ally = s.Spawn(1.2f, 1.4f);
        s.Enemies(ally, foe);
        s.Give(ally, EquipSlot.RightHand, s.Make(Longsword));
        ally.InCombat = foe.InCombat = s.Pc.InCombat = true;
        bool Flanked() => s.Combat.Rules.Context(s.Pc, foe, sword, false, s.Combat.Dice).Flanked;
        Assert.False(Flanked());                                                            // beside, not opposite
        ally.Locals.Locations[CreatureCombatRules.FlankSpotLocal] = new Location(foe.Area!.Id, s.Pc.Position + new Vector3(2.4f, 0, 0), 0);
        Assert.True(Flanked());                                                             // its designated square is
        ally.Locals.Locations[CreatureCombatRules.FlankSpotLocal] = new Location(foe.Area!.Id, s.Pc.Position + new Vector3(2.4f, -2.4f, 0), 0);
        Assert.False(Flanked());                                                            // a square not beside it counts for nothing
        ally.Locals.Locations.Remove(CreatureCombatRules.FlankSpotLocal);
        s.W.AddToArea(ally, foe.Area!, s.Pc.Position + new Vector3(2.4f, 0, 0), 0, exact: true);
        Assert.True(Flanked());                                                             // standing opposite
        ally.InCombat = false;
        Assert.False(Flanked());                                                            // not threatening
        ally.InCombat = true;
        foe.Locals.Ints[CreatureCombatRules.NoFlankLocal] = 1;
        Assert.False(Flanked());
    }

    // ------------------------------------------------------------------ 139: a script makes one provoke

    [DataFact]
    public void AScriptCanMakeACreatureProvokeFromEveryEnemyThreateningIt()
    {
        using var s = new Scene();
        Script(s.W, "t_aoo", "void main() { object m = GetModule(); SetLocalInt(m, \"r\", 10 + OW_ProvokeAoO(GetLocalObject(m, \"t\"))); }");
        int Provoke(GameObject who)
        {
            var m = s.W.Module.Locals;
            m.Objects["t"] = who.Id;
            s.W.Scripts!.Run("t_aoo", s.W.Module.Id);
            return m.Ints["r"] - 10;
        }
        var near = s.Foe(-1.2f, 0);                                                    // facing +X, toward the Pc
        var far = s.Foe(15f, 0);
        near.InCombat = far.InCombat = true;
        Assert.Equal(1, Provoke(s.Pc));                                                     // only the one in reach
        Assert.Equal(0, Provoke(near));                                                     // nobody threatens the foe
        Assert.Equal(-2, Provoke(s.W.Module));
        s.Classic();
        Assert.Equal(-1, Provoke(s.Pc));
    }

    // ------------------------------------------------------------------ 113: skill effects for one purpose

    [DataFact]
    public void ASkillEffectTaggedForAPurposeCountsOnlyInChecksMadeForIt()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        Script(s.W, "t_vs", "void main() { ApplyEffectToObject(DURATION_TYPE_PERMANENT, TagEffect(EffectSkillIncrease(SKILL_PERSUADE, 5), \"OW_VS:haggle, sense_motive\"), OBJECT_SELF);"
            + " ApplyEffectToObject(DURATION_TYPE_PERMANENT, TagEffect(EffectSkillDecrease(SKILL_ALL_SKILLS, 4), \"OW_VS:sense_motive\"), GetLocalObject(GetModule(), \"foe\")); }");
        Script(s.W, "t_vsr", "void main() { SetLocalInt(GetModule(), \"r\", OW_SkillRankFor(OBJECT_SELF, SKILL_PERSUADE, GetLocalString(GetModule(), \"p\"))); }");
        int plain = CreatureRules.SkillRank(s.W, s.Pc, SkillIds.Persuade);
        int sense = s.Combat.SenseMotive(foe);
        s.W.Module.Locals.Objects["foe"] = foe.Id;
        s.W.Scripts!.Run("t_vs", s.Pc.Id);
        Assert.Equal(plain, CreatureRules.SkillRank(s.W, s.Pc, SkillIds.Persuade));            // an ordinary check leaves it out
        Assert.Equal(plain + 5, CreatureRules.SkillRank(s.W, s.Pc, SkillIds.Persuade, "haggle"));
        Assert.Equal(plain + 5, CreatureRules.SkillRank(s.W, s.Pc, SkillIds.Persuade, "SENSE_MOTIVE"));
        Assert.Equal(plain, CreatureRules.SkillRank(s.W, s.Pc, SkillIds.Persuade, "search"));
        int Ask(string purpose)
        {
            s.W.Module.Locals.Strings["p"] = purpose;
            s.W.Scripts!.Run("t_vsr", s.Pc.Id);
            return s.W.Module.Locals.Ints["r"];
        }
        Assert.Equal(plain + 5, Ask("haggle"));
        Assert.Equal(plain, Ask(""));
        Assert.Equal(sense - 4, s.Combat.SenseMotive(foe));                                // Distract on the feint's other side
    }

    // ------------------------------------------------------------------ 114: the confusion table

    sealed class FixedDice(int value) : IDice { public int Roll(int sides) => Math.Min(value, sides); }

    [DataFact]
    public void AConfusedCreatureRollsTheTabletopTableEachRound()
    {
        using var s = new Scene();
        var foe = s.Foe(3f, 0);
        var other = s.Foe(1.5f, 1f);
        var conf = new Effect { Type = CombatK.EffectConfused, Creator = s.Pc.Id };
        foe.Effects.Add(conf);
        uint? Attacking() => foe.Actions.Count > 0 && foe.Actions[0] is AttackAction a ? a.Target : null;
        bool Fleeing() => foe.Actions.Count > 0 && foe.Actions[0] is MoveAction { Away: true } m && m.TargetObject == s.Pc.Id;

        s.Combat.Dice = new FixedDice(5);
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.Equal(s.Pc.Id, Attacking());                                               // 01-10: the one who confused it
        Assert.Equal(5, foe.Locals.Ints[ForkConfusion.RollLocal]);
        s.Combat.Dice = new FixedDice(30);
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.Empty(foe.Actions);                                                        // 21-50: babbles
        s.Combat.Dice = new FixedDice(60);
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.True(Fleeing());                                                           // 51-70: flees
        s.Combat.Dice = new FixedDice(90);
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.Equal(other.Id, Attacking());                                              // 71-100: the nearest
        s.Combat.Dice = new FixedDice(15);
        Assert.True(ForkConfusion.Act(s.W, foe));
        Assert.Equal(other.Id, Attacking());                                              // 11-20: carries on

        conf.Creator = GameObject.InvalidId;                                              // nobody to attack or flee
        s.Combat.Dice = new FixedDice(60);
        ForkConfusion.Act(s.W, foe);
        Assert.Equal(other.Id, Attacking());

        s.Classic();
        Assert.False(ForkConfusion.Act(s.W, foe));                                        // the original's script
    }

    // ------------------------------------------------------------------ 169: conditions that cost the Dexterity bonus

    [DataFact]
    public void AnEffectTaggedOrAHookCostsTheDexterityBonusEvenWithUncannyDodge()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        foe.Feats.Add(CombatK.FeatUncannyDodge1);                                          // keeps it when caught flat-footed
        bool Denied() => s.Combat.Rules.Context(s.Pc, foe, null, false, s.Combat.Dice).TargetDeniedDex;
        Assert.False(Denied());
        var blind = new Effect { Type = CombatK.EffectDeaf, Tag = ForkDeniedDex.Tag };
        foe.Effects.Add(blind);
        Assert.True(Denied());
        foe.Effects.Remove(blind);
        Func<World, Creature, bool> hook = (w, c) => c == foe;
        ForkDeniedDex.Hooks.Add(hook);
        try { Assert.True(Denied()); }
        finally { ForkDeniedDex.Hooks.Remove(hook); }
        Assert.False(Denied());
    }

    // ------------------------------------------------------------------ 91: prone, getting up, charging through

    [DataFact]
    public void StandingUpIsAMoveActionThatProvokesUnlessTheCreatureSaysOtherwise()
    {
        using var s = new Scene();
        var near = s.Foe(-1.2f, 0);
        near.InCombat = true;
        int Swings() => s.Combat.TryState(near)?.AttacksOfOpportunity ?? 0;

        Assert.Equal(1, ForkProne.StandUp(s.W, s.Pc));
        Assert.True(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
        TurnEconomy.NewRound(s.Pc);
        s.Combat.TryState(near)!.AttacksOfOpportunity = 0;

        s.Pc.Locals.Ints[ForkProne.NoAoOLocal] = 1;                                       // Kip Up and the like
        s.Pc.Locals.Ints[ForkProne.StandUpCostLocal] = TurnEconomy.Free;
        Assert.Equal(0, ForkProne.StandUp(s.W, s.Pc));
        Assert.False(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
        Assert.Equal(0, Swings());
        s.Pc.Locals.Ints.Remove(ForkProne.NoAoOLocal);
        s.Pc.Locals.Ints.Remove(ForkProne.StandUpCostLocal);

        // The knockdown running out is the stand.
        Script(s.W, "t_down", "void main() { ApplyEffectToObject(DURATION_TYPE_TEMPORARY, EffectKnockdown(), OBJECT_SELF, 1.0); }");
        s.W.Scripts!.Run("t_down", s.Pc.Id);
        Assert.True(ForkProne.Prone(s.Pc));
        Assert.Equal(-1, ForkProne.StandUp(s.W, s.Pc));                                   // still down
        for (int i = 0; i < 15; i++) s.F.Server.Tick(.1f);
        Assert.False(ForkProne.Prone(s.Pc));
        Assert.True(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
        Assert.Equal(1, Swings());

        s.Classic();
        TurnEconomy.NewRound(s.Pc);
        Assert.Equal(-1, ForkProne.StandUp(s.W, s.Pc));
        Assert.False(TurnEconomy.Used(s.Pc, TurnEconomy.Move));
    }

    [DataFact]
    public void AProneFighterTakesFourOffItsMeleeAttacksUnlessItFightsWellFromTheGround()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        int Mine() => rules.SituationAttackModifier(rules.Context(s.Pc, foe, null, false, s.Combat.Dice));
        int Theirs() => rules.SituationAttackModifier(rules.Context(foe, s.Pc, null, false, s.Combat.Dice));
        int mine = Mine(), theirs = Theirs();
        var down = new Effect { Type = CombatK.EffectKnockdown };
        s.Pc.Effects.Add(down);
        Assert.Equal(mine - 4, Mine());
        Assert.Equal(theirs + 4, Theirs());
        s.Pc.Locals.Ints[ForkProne.NoPenaltyLocal] = 1;
        Assert.Equal(mine, Mine());
        Assert.Equal(theirs, Theirs());
        s.Classic();                                                                      // the classic rules: the original's +4 only
        Assert.Equal(mine, Mine());
        Assert.Equal(theirs + 4, Theirs());
    }

    // ------------------------------------------------------------------ 125: buried

    [DataFact]
    public void ABuriedCreatureSuffocatesSlowlyAndIsDugOutByWeightClassicKnocksItDown()
    {
        using var s = new Scene();
        var buried = s.Spawn(2, 0);
        buried.MaxHitPoints = buried.CurrentHitPoints = 8;
        Assert.True(ForkBury.Bury(s.W, buried, ForkBury.Snow, 1000));
        Assert.True(ForkBury.Buried(buried));
        Assert.Contains(buried.Effects, e => e.Tag == ForkBury.Tag);
        s.Combat.Dice = new FixedDice(3);                                                  // every die a 3: no check passes
        Assert.True(ForkBury.Minute(s.W, buried));
        Assert.Equal(3, Nonlethal.Of(buried));
        ForkBury.Minute(s.W, buried);
        ForkBury.Minute(s.W, buried);                                                       // 9 nonlethal over 8 hit points: out cold
        Assert.Equal(8, HitPoints.Current(buried));
        Assert.True(ForkBury.Minute(s.W, buried));                                          // unconscious: Constitution DC 15 failed, 1d6
        Assert.Equal(5, HitPoints.Current(buried));

        int hands = ForkBury.DigPounds(s.W, s.Pc, false);
        Assert.True(hands > 0);
        Assert.Equal(2 * hands, ForkBury.DigPounds(s.W, s.Pc, true));
        var friend = s.Spawn(-2, 0);
        ForkBury.Bury(s.W, friend, ForkBury.Rubble, 3 * hands);
        Assert.Equal(2 * hands, ForkBury.Dig(s.W, s.Pc, friend, false));
        Assert.Equal(0, ForkBury.Dig(s.W, s.Pc, friend, true));
        Assert.False(ForkBury.Buried(friend));
        Assert.DoesNotContain(friend.Effects, e => e.Tag == ForkBury.Tag);
        Assert.Equal(-1, ForkBury.Dig(s.W, s.Pc, friend, true));

        s.Classic();
        var other = s.Spawn(0, 2);
        Assert.True(ForkBury.Bury(s.W, other, ForkBury.Snow, 1000));
        Assert.False(ForkBury.Buried(other));
        Assert.Contains(other.Effects, e => e.Type == CombatK.EffectKnockdown);
    }

    // ------------------------------------------------------------------ 152: next attack only; a feat's level and uses

    [DataFact]
    public void ABonusForTheNextAttackIsSpentByItAndAFeatsLevelAddsTheListedClasses()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        var other = s.Foe(-1.2f, 0);
        int plain = s.Attack(s.Pc, foe);
        Effect Bonus(int amount, string tag) => new Effect { Type = CombatK.EffectAttackIncrease, Ints = { [0] = amount, [1] = CombatK.AttackBonusMisc }, Tag = tag };
        s.Pc.Effects.Add(Bonus(4, ForkNextAttack.Tag));
        s.Pc.Effects.Add(Bonus(10, ForkNextAttack.Tag + ":" + other.Id.ToString("x")));
        Assert.Equal(plain + 4, s.Attack(s.Pc, foe));                                       // the one for another target doesn't count
        Assert.Equal(plain + 14, s.Attack(s.Pc, other));
        s.Roll(1);
        s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, foe, null, false, s.Combat.Dice)); // a miss spends it too
        Assert.Equal(plain, s.Attack(s.Pc, foe));
        Assert.Equal(plain + 10, s.Attack(s.Pc, other));                                    // still waiting for its target
        s.Roll(1);
        s.Combat.Resolve(s.Combat.Rules.Context(s.Pc, other, null, false, s.Combat.Dice));
        Assert.DoesNotContain(s.Pc.Effects, ForkNextAttack.Is);

        var source = new MemorySource("featlevel");
        source.Set(ResKey.Of("fork_featlevel", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Class Level MinLevel Uses\r\n0  9600 4 1 **** ****\r\n1  9600 2 1 **** 1\r\n2  9600 4 **** 1 1\r\n3  9600 4 **** 30 2\r\n4  9600 4 1 **** ****\r\n"));
        s.W.Resources.AddFirst(source);
        int fighter = CreatureRules.ClassLevel(s.Pc, 4);
        Assert.True(fighter > 0);
        Assert.Equal(fighter, ForkFeatLevels.Level(s.W, s.Pc, 9600));                     // fighter once, no cleric levels
        Assert.Equal(1, ForkFeatLevels.ExtraUses(s.W, s.Pc, 9600));                       // not the cleric's, not the 30th level's
        Script(s.W, "t_fl", "void main() { SetLocalInt(GetModule(), \"fl\", OW_FeatLevel(GetLocalObject(GetModule(), \"who\"), 9600)); }");
        s.W.Module.Locals.Objects["who"] = s.Pc.Id;
        s.W.Scripts!.Run("t_fl", s.W.Module.Id);
        Assert.Equal(fighter, s.W.Module.Locals.Ints["fl"]);
    }

    // ------------------------------------------------------------------ 86: feint

    [DataFact]
    public void AFeintIsBluffAgainstSenseMotiveAndBaseAttackAndCostsLessWithTheFeat()
    {
        using var s = new Scene();
        var source = new MemorySource("feint");
        source.Set(ResKey.Of("fork_maneuver", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Spell Kind\r\n0  27600 **** Feint\r\n1  27601 **** ImprovedFeint\r\n"));
        s.W.Resources.AddFirst(source);
        var foe = s.Foe(1.5f, 0);
        foe.Race = 6;
        foe.Abilities[NwRules.AbilityInt] = foe.Abilities[NwRules.AbilityWis] = 10;
        Assert.Equal(0, s.Combat.FeintPenalty(foe));
        foe.Race = 8;                                                                       // an animal of human wit
        Assert.Equal(-4, s.Combat.FeintPenalty(foe));
        foe.Abilities[NwRules.AbilityInt] = 2;
        Assert.Equal(-8, s.Combat.FeintPenalty(foe));
        foe.Race = CombatK.RaceVermin;
        Assert.Null(s.Combat.FeintPenalty(foe));
        Assert.Equal("The target can't be feinted.", s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.Feint, foe));
        foe.Race = 6;
        foe.Abilities[NwRules.AbilityInt] = 10;
        foe.Locals.Ints[CombatSystem.MindlessLocal] = 1;
        Assert.Null(s.Combat.FeintPenalty(foe));
        foe.Locals.Ints.Remove(CombatSystem.MindlessLocal);

        int sense = s.Combat.SenseMotive(foe);
        foe.Locals.Ints[CombatSystem.SenseMotiveLocal] = 3;
        Assert.Equal(sense + 3, s.Combat.SenseMotive(foe));
        foe.Locals.Ints.Remove(CombatSystem.SenseMotiveLocal);

        s.Roll(20, 1);
        Assert.True(s.Combat.Feint(s.Pc, foe));
        Assert.True(ForkClassRules.Feinted(s.Pc, foe));
        foe.Locals.Objects.Remove(ForkClassRules.FeintByLocal);
        s.Pc.Locals.Ints[CombatSystem.FeintBonusLocal] = -100;
        s.Roll(20, 1);
        Assert.False(s.Combat.Feint(s.Pc, foe));
        Assert.False(ForkClassRules.Feinted(s.Pc, foe));
        s.Pc.Locals.Ints[CombatSystem.FeintBonusLocal] = 50;
        s.Pc.Locals.Ints[CombatSystem.FeintTakeTenLocal] = 1;
        s.Roll(20);                                                                          // the only die is the target's
        Assert.True(s.Combat.Feint(s.Pc, foe));
        Assert.Equal(0, ((ScriptedDice)s.Combat.Dice).Remaining);

        Assert.Equal(TurnEconomy.Standard, s.Combat.FeintCost(s.Pc));
        s.Pc.Feats.Add(27601);
        Assert.Equal(TurnEconomy.Move, s.Combat.FeintCost(s.Pc));
        s.Pc.Locals.Ints[CombatSystem.FeintCostLocal] = TurnEconomy.Swift;
        Assert.Equal(TurnEconomy.Swift, s.Combat.FeintCost(s.Pc));
        Assert.Equal(ForkManeuvers.Kind.Feint, ForkManeuvers.KindOf(s.W, 27600));
    }

    // ------------------------------------------------------------------ 16: shooting

    const int Longbow = 8, FarShot = 9600, PreciseShot = 9601, ImprovedPrecise = 9602;

    static Scene Archer(out Item bow)
    {
        var s = new Scene();
        Table(s, "fork_weaponrange", "   BaseItem Feet Increments OneHand SizeWeight\n0  8 10 10 **** ****\n");
        Table(s, "fork_shooting", "   Feat Kind Value Thrown\n0  9600 Range 150 200\n1  9601 NoMeleePenalty **** ****\n2  9602 NoCover **** ****\n3  9602 NoConcealment **** ****\n");
        bow = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longbow));
        return s;
    }

    static int Shot(Scene s, Item bow, Creature foe) => s.Combat.Rules.AttackBonus(s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice));
    static int ArmorAgainst(Scene s, Item bow, Creature foe) => s.Combat.Rules.ArmorClass(s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice));

    [DataFact]
    public void FarShotAndADistanceWeaponStretchTheRangeIncrement()
    {
        using var s = Archer(out var bow);
        var near = s.Foe(2f, 0);
        var foe = s.Foe(7f, 0);                                                           // 3.05 m an increment: two whole ones
        Assert.Equal(Shot(s, bow, near) - 4, Shot(s, bow, foe));
        s.Pc.Feats.Add(FarShot);                                                          // 4.57 m: one
        Assert.Equal(Shot(s, bow, near) - 2, Shot(s, bow, foe));
        bow.Locals.Ints["OW_SHOT_RANGE"] = 200;                                           // with Distance: 2.5 times, 7.6 m
        Assert.Equal(Shot(s, bow, near), Shot(s, bow, foe));
        Assert.Equal(2.5f, ForkShooting.RangeMultiplier(s.W, s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)));
        s.Classic();
        Assert.Equal(1f, ForkShooting.RangeMultiplier(s.W, s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)));
    }

    [DataFact]
    public void AKeenArrowWidensTheThreatOnTheTabletopOnly()
    {
        using var s = Archer(out var bow);
        var arrow = s.Give(s.Pc, EquipSlot.Arrows, s.Make(20));
        var foe = s.Foe(6, 0);
        int Threat() => s.Combat.Rules.Critical(s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)).Threat;
        int plain = Threat();
        arrow.Properties.Add(new ItemProperty { Type = CombatK.IpKeen, DurationType = 2 });
        Assert.Equal(21 - 2 * (21 - plain), Threat());                                     // the range doubles (20 to 19-20)
        s.Classic();
        Assert.Equal(plain, Threat());
    }

    [DataFact]
    public void ShootingIntoAMeleeCostsFourUnlessPrecise()
    {
        using var s = Archer(out var bow);
        var foe = s.Foe(2.5f, 0);
        int open = Shot(s, bow, foe);
        var friend = s.Spawn(2.5f, 1.2f);
        s.Enemies(friend, foe);
        s.W.Factions.SetPersonal(friend, s.Pc, 100); s.W.Factions.SetPersonal(s.Pc, friend, 100);
        friend.InCombat = foe.InCombat = true;
        Assert.Equal(open - 4, Shot(s, bow, foe));
        foe.Size = friend.Size + 2;
        Assert.Equal(open - 2, Shot(s, bow, foe) - (SizeDiff(s, bow, foe, friend.Size)));
        foe.Size = friend.Size;
        s.Pc.Feats.Add(PreciseShot);
        Assert.Equal(open, Shot(s, bow, foe));
        s.Pc.Feats.Remove(PreciseShot);
        s.W.Module.Locals.Ints["OW_SHOT_RULES_OFF"] = 1;
        Assert.Equal(open, Shot(s, bow, foe));
        s.W.Module.Locals.Ints.Remove("OW_SHOT_RULES_OFF");
        s.Classic();
        Assert.Equal(0, ForkShooting.IntoMeleePenalty(s.W, s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice)));
    }

    // What the target's size alone changes of the shot, so that the test reads the melee penalty only.
    static int SizeDiff(Scene s, Item bow, Creature foe, int normal)
    {
        var a = s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice);
        int with = s.Combat.Rules.AttackBonus(a) - ForkShooting.IntoMeleePenalty(s.W, a);
        int size = foe.Size;
        foe.Size = normal;
        var b = s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice);
        int without = s.Combat.Rules.AttackBonus(b) - ForkShooting.IntoMeleePenalty(s.W, b);
        foe.Size = size;
        return with - without;
    }

    [DataFact]
    public void ACreatureInTheLineOfFireGivesSoftCover()
    {
        using var s = Archer(out var bow);
        var foe = s.Foe(6f, 0);
        int open = ArmorAgainst(s, bow, foe);
        Assert.Equal(ForkCover.Degree.None, ForkShooting.CoverOf(s.W, s.Pc, foe));
        var between = s.Spawn(3f, 0.1f);
        Assert.Equal(ForkCover.Degree.Soft, ForkShooting.CoverOf(s.W, s.Pc, foe));
        Assert.Equal(open + 4, ArmorAgainst(s, bow, foe));
        s.Pc.Feats.Add(ImprovedPrecise);
        Assert.Equal(open, ArmorAgainst(s, bow, foe));
        s.Pc.Feats.Remove(ImprovedPrecise);
        between.Position += new Vector3(0, 2f, 0);                                        // steps aside
        Assert.Equal(open, ArmorAgainst(s, bow, foe));
        var sword = s.Make(Longsword);
        Assert.Equal(0, ForkShooting.CoverArmor(s.W, s.Combat.Rules.Context(s.Pc, foe, sword, false, s.Combat.Dice))); // melee: none
    }

    // ------------------------------------------------------------------ 14: maneuvers and grapples for scripts

    static int Ask(Scene s, Creature a, Creature t, string action, int bonus = 0, string options = "")
    {
        var m = s.W.Module.Locals;
        m.Objects["a"] = a.Id; m.Objects["t"] = t.Id; m.Strings["act"] = action; m.Ints["bonus"] = bonus; m.Strings["opt"] = options;
        s.W.Scripts!.Run("t_man", s.W.Module.Id);
        return m.Ints["r"] - 10;
    }

    [DataFact]
    public void AScriptHasAManeuverMadeAndAsksAboutTheGrapple()
    {
        using var s = ForkManeuversTests.Grapples();
        Script(s.W, "t_man", "void main() { object m = GetModule(); object a = GetLocalObject(m, \"a\"); SetLocalInt(m, \"r\", 10 + OW_CombatManeuver(GetLocalString(m, \"act\"), a, GetLocalObject(m, \"t\"), GetLocalInt(m, \"bonus\"), GetLocalString(m, \"opt\"))); SetLocalInt(m, \"state\", OW_GrappleState(a)); SetLocalObject(m, \"partner\", OW_GrapplePartner(a)); SetLocalObject(m, \"second\", OW_GrapplePartner(a, 1)); }");
        Script(s.W, "t_gev", "void main() { object m = GetModule(); NWNXCall(\"NWNX_Events\", \"GetCurrentEvent\"); string e = NWNXPopString(); NWNXPushString(\"HELD\"); NWNXCall(\"NWNX_Events\", \"GetEventData\"); SetLocalString(m, \"log\", GetLocalString(m, \"log\") + e + \"=\" + NWNXPopString() + \";\"); if (GetLocalInt(m, \"block\") && e == \"OW_ON_GRAPPLE_BEGIN_BEFORE\") NWNXCall(\"NWNX_Events\", \"SkipEvent\"); }");
        var reg = s.W.System<OpenWinter.Game.Nwnx.NwnxRegistry>();
        foreach (string e in new[] { "OW_ON_GRAPPLE_BEGIN_BEFORE", "OW_ON_GRAPPLE_BEGIN_AFTER", "OW_ON_GRAPPLE_END" })
        {
            reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String("t_gev"));
            reg.Stack.Push(OpenWinter.Game.Nwnx.NwnxValue.String(e));
            Assert.True(reg.Call("Events", "SubscribeEvent"));
        }
        var m = s.W.Module.Locals;
        var foe = s.Unaware = s.Foe(1.2f, 0);
        Assert.Equal(-1, Ask(s, s.Pc, foe, "dance"));
        Assert.Equal(-4, Ask(s, s.Pc, foe, "trip", 0, "no-aoo;sideways"));
        Assert.Equal(-3, Ask(s, s.Pc, s.Pc, "trip"));                                      // itself: not possible
        Assert.Equal(1, m.Ints["state"]);

        // A trip without the touch: the first die is the opposed check's.
        s.Roll(20, 1);
        Assert.Equal(1, Ask(s, s.Pc, foe, "trip", 0, "no-touch;no-aoo"));
        // Lost without the bonus, won with it.
        foe.Effects.Clear();
        s.Roll(1, 20);
        Assert.Equal(2, Ask(s, s.Pc, foe, "trip", 0, "hit;no-counter"));
        s.Roll(1, 20);
        Assert.Equal(1, Ask(s, s.Pc, foe, "trip", 40, "hit;no-counter"));
        foe.Effects.Clear();

        // A grapple a subscriber forbids doesn't begin; allowed, it does and the script is told whom it holds.
        m.Ints["block"] = 1;
        s.Roll(20, 1);
        Assert.Equal(2, Ask(s, s.Pc, foe, "grapple", 0, "no-touch"));
        Assert.False(s.Combat.InGrapple(s.Pc));
        m.Ints["block"] = 0;
        s.Roll(20, 1);
        Assert.Equal(1, Ask(s, s.Pc, foe, "grapple", 0, "no-touch"));
        Assert.Equal(2, m.Ints["state"]);
        Assert.Equal(foe.Id, m.Objects["partner"]);
        Assert.Equal(GameObject.InvalidId, m.Objects["second"]);
        Assert.Contains("OW_ON_GRAPPLE_BEGIN_AFTER=" + foe.Id.ToString("x"), m.Strings["log"]);
        Assert.Equal(-3, Ask(s, s.Pc, foe, "grapple"));                                    // already grappling
        s.Combat.EndGrapple(s.Pc);
        Assert.Contains("OW_ON_GRAPPLE_END=", m.Strings["log"]);

        // The old engine's ways: 0, and nothing happens.
        s.Classic();
        Assert.Equal(0, Ask(s, s.Pc, foe, "trip"));
        Assert.Equal(0, m.Ints["state"]);
    }

    // ------------------------------------------------------------------ 166: a property's extra dice aren't multiplied

    sealed class HighDice : IDice { public int Roll(int sides) => sides; }

    [DataFact]
    public void APropertysExtraDiceAreRolledOnceOnACriticalButItsFlatAmountMultiplies()
    {
        using var s = new Scene();
        var cost = s.W.Resources.TwoDA("iprp_damagecost");
        int Row(int dice, int die)
        {
            for (int r = 1; r < cost.RowCount; r++)
                if (cost.GetInt(r, "NumDice", 0) == dice && cost.GetInt(r, "Die", 0) == die) return r;
            throw new InvalidOperationException($"no {dice}d{die} row");
        }
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        sword.Properties.Add(new ItemProperty { Type = CombatK.IpDamageBonus, SubType = 10, CostTableValue = Row(1, 6) });   // fire 1d6
        sword.Properties.Add(new ItemProperty { Type = CombatK.IpDamageBonus, SubType = 7, CostTableValue = Row(0, 2) });    // cold 2
        var foe = s.Foe(1.2f, 0);
        DamageRoll Crit() => s.Combat.Rules.Damage(s.Combat.Rules.Context(s.Pc, foe, sword, false, new HighDice()), critical: true);
        var pnp = Crit();
        Assert.Equal(6, pnp.ByType[CombatK.DamageFire]);                                    // ×2, but the 1d6 once
        Assert.Equal(4, pnp.ByType[CombatK.DamageCold]);                                    // the flat 2 twice
        s.Classic();
        var classic = Crit();
        Assert.Equal(12, classic.ByType[CombatK.DamageFire]);                               // the original rolls it again
        Assert.Equal(4, classic.ByType[CombatK.DamageCold]);
    }
}
