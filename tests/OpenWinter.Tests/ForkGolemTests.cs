using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 438 and 440: golems' own damage reduction (OW_DR), spell immunity (OW_SPELL_IMMUNE) and the phylactery golem.</summary>
public class ForkGolemTests
{
    const BlowTraits Adamantine = BlowTraits.Adamantine, Blunt = BlowTraits.Bludgeoning, Slash = BlowTraits.Slashing, Evil = BlowTraits.Evil, Magic = BlowTraits.Magic;

    static (World W, Creature Golem) Make(bool classic = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var area = new Area { ResRef = "golem", Tag = "golem" };
        w.Register(area);
        w.Areas.Add(area);
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        c.Race = 6;
        c.MaxHitPoints = c.CurrentHitPoints = 200;
        c.Faction = FactionTable.Merchant;
        w.Register(c);
        CreatureRules.EnsureInit(w, c);
        c.Size = 3;
        w.AddToArea(c, area, new Vector3(5, 2, 0), 0);
        return (w, c);
    }

    static int Through(World w, Creature target, BlowTraits traits) =>
        HitPoints.Defend(w, target, GameObject.InvalidId, new Dictionary<int, int> { [CombatK.DamageSlashing] = 20 }, 0, false, false, null, null, false, traits).GetValueOrDefault(CombatK.DamageSlashing);

    [DataFact]
    public void ACreaturesOwnReductionIsOvercomeByWhatItSays()
    {
        var (w, g) = Make();
        g.Locals.Strings[ForkReduction.InnateLocal] = "10/adamantine+bludgeoning";
        Assert.Equal(10, Through(w, g, Adamantine | Slash));                    // both are needed
        Assert.Equal(10, Through(w, g, Blunt));
        Assert.Equal(20, Through(w, g, Adamantine | Blunt));
        g.Locals.Strings[ForkReduction.InnateLocal] = "15/piercing|slashing;10/evil";
        Assert.Equal(20, Through(w, g, Slash | Evil));
        Assert.Equal(5, Through(w, g, Blunt | Evil));                           // the 10 is overcome, the 15 is not
        Assert.Equal(5, Through(w, g, Magic | Blunt));
        g.Locals.Strings[ForkReduction.InnateLocal] = "10/-";
        Assert.Equal(10, Through(w, g, Adamantine | Magic | Slash));
        var (c, g2) = Make(classic: true);
        g2.Locals.Strings[ForkReduction.InnateLocal] = "10/adamantine";
        Assert.Equal(20, Through(c, g2, Blunt));                                // the classic rules leave it out
    }

    [DataFact]
    public void ASpellImmuneCreatureShrugsOffEverySpellButTheListedOnes()
    {
        var (w, g) = Make();
        Assert.False(SpellDefense.MagicImmune(w, g, null, 1));
        g.Locals.Ints[SpellDefense.SpellImmuneLocal] = 1;
        Assert.True(SpellDefense.MagicImmune(w, g, null, 1));
        g.Locals.Strings[SpellDefense.SpellImmuneExceptLocal] = "5, 1";
        Assert.False(SpellDefense.MagicImmune(w, g, null, 1));
        Assert.True(SpellDefense.MagicImmune(w, g, null, 2));
        var (c, g2) = Make(classic: true);
        g2.Locals.Ints[SpellDefense.SpellImmuneLocal] = 1;
        Assert.False(SpellDefense.MagicImmune(c, g2, null, 2));
    }

    [DataFact]
    public void APhylacteryGolemHasItsTenSpellsOnceADayAtHalfLevelDifficulty()
    {
        var (w, g) = Make();
        g.Locals.Strings[ForkGrisgol.SpellsLocal] = "1,2,3,x,999999";
        Assert.Equal(3, ForkGrisgol.Prepare(w, g));
        Assert.Equal(0, ForkGrisgol.Prepare(w, g));                              // not twice
        Assert.Equal(3, g.SpellAbilities.Count(a => a.CasterLevel == 20 && a.Ready));
        g.LastSpell = new SpellCastInfo { SpellId = 1, SpellLike = true, SaveDC = -1 };
        int innate = w.Resources.TwoDA("spells").GetInt(1, "Innate");
        Assert.Equal(10 + innate / 2, CreatureRules.SpellSaveDC(w, g));
    }

    [DataFact]
    public void AFistOnAPhylacteryGolemRaisesDustParalysesAndBurns()
    {
        var (w, g) = Make();
        g.Locals.Ints[ForkGrisgol.Local] = 1;
        var foe = w.Creatures.FromTemplate(new GffStruct());
        foe.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        foe.Race = 6;
        foe.MaxHitPoints = foe.CurrentHitPoints = 200;
        w.Register(foe);
        CreatureRules.EnsureInit(w, foe);
        w.AddToArea(foe, g.Area!, g.Position + new Vector3(1, 0, 0), 0);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1);      // every save fails
        int hp = foe.CurrentHitPoints;
        ForkGrisgol.Defend(w, new AttackContext { World = w, Attacker = foe, Target = g, Dice = combat.Dice }, 5);
        Assert.True(foe.CurrentHitPoints < hp);                                  // the negative energy
        Assert.Contains(foe.Effects, e => e.Tag == ForkGrisgol.ParalysisTag);
        Assert.Contains(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_ABILITY_DECREASE"]);
    }

    static Creature Foe(World w, Creature g, float x)
    {
        var foe = w.Creatures.FromTemplate(new GffStruct());
        foe.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        foe.Race = 6;
        foe.MaxHitPoints = foe.CurrentHitPoints = 200;
        w.Register(foe);
        CreatureRules.EnsureInit(w, foe);
        w.AddToArea(foe, g.Area!, g.Position + new Vector3(x, 0, 0), 0);
        return foe;
    }

    [DataFact]
    public void AnAlchemicalGolemBreathesBurstsAndBurnsWhoTouchesIt()
    {
        var (w, g) = Make();
        var src = new MemorySource("breath");
        src.Set(ResKey.Of("fork_breath", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(string.Join("\r\n", "2DA V2.0", "",
            "   Label Local Shape LenMin Dice DamageTypes DC Cooldown CooldownPlus ThenSave ThenDC ThenAbility ThenDamage",
            "0 alch OW_ALCH Cone 15 5d6 Acid 21 1d4 1 Fort Con Con 2",
            "1 rupt OW_ALCH Burst 5 5d6 Acid 21 **** **** Fort Con Con 2", "")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        g.Locals.Ints["OW_ALCH"] = 1;
        g.Locals.Ints[ForkGolems.Local] = 1;
        g.Locals.Strings[ForkGolems.AcidTouch] = "2d6";
        g.Locals.Strings[ForkGolems.RuptureBreath] = "rupt";
        g.Locals.Ints[ForkGolems.Rupture] = 10;
        g.Locals.Strings[ForkGolems.DeathBreath] = "rupt";
        var near = Foe(w, g, 1);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1);
        int hp = near.CurrentHitPoints;
        int hit = combat.Breath(g, "alch", near);
        Assert.True(hit >= 1);
        Assert.True(near.CurrentHitPoints < hp);
        Assert.Contains(near.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_ABILITY_DECREASE"]);   // the fumes
        Assert.Equal(CombatSystem.BreathCooling, combat.Breath(g, "alch", near));
        // a blow of 10 or more bursts the skin
        hp = near.CurrentHitPoints;
        ForkGolems.Defend(w, new AttackContext { World = w, Attacker = near, Target = g, Dice = combat.Dice }, 12);
        Assert.True(near.CurrentHitPoints < hp);
        // a hand on it
        hp = near.CurrentHitPoints;
        ForkGolems.Defend(w, new AttackContext { World = w, Attacker = near, Target = g, Dice = combat.Dice }, 3);
        Assert.True(near.CurrentHitPoints < hp);
    }

    [DataFact]
    public void ARopeGolemFallsIntoAHeapOnceADayAndGetsUp()
    {
        var (w, g) = Make();
        g.Locals.Ints[ForkGolems.DisassembleLocal] = 1;
        var golems = w.System<ForkGolems>();
        Assert.Equal(ForkGolems.Done, golems.Disassemble(g));
        Assert.False(CombatSystem.CanAttack(g));
        Assert.True(golems.Assemble(g));
        Assert.True(CombatSystem.CanAttack(g));
        Assert.Equal(ForkGolems.Used, golems.Disassemble(g));
    }

    [DataFact]
    public void AGolemsBlowCostsAbilityAndItsBreathBlinds()
    {
        var (w, g) = Make();
        var src = new MemorySource("breath2");
        src.Set(ResKey.Of("fork_breath", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(string.Join("\r\n", "2DA V2.0", "",
            "   Label Local Shape LenMin DC ThenSave ThenDC ThenEffect ThenDamage", "0 mud OW_MUD Cone 15 17 Reflex 17 Blind 1d3", "")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        g.Locals.Ints["OW_MUD"] = 1;
        g.Locals.Strings[ForkGolems.HitAbility] = "Cha:1d6:Will:16";
        var foe = Foe(w, g, 1);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 1, 1, 1, 1, 1, 1, 1, 1, 1);
        Assert.True(combat.Breath(g, "mud", foe) >= 1);
        Assert.Contains(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_BLINDNESS"]);
        ForkGolems.OnHit(w, new AttackContext { World = w, Attacker = g, Target = foe, Dice = combat.Dice }, 5);
        Assert.Contains(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_ABILITY_DECREASE"]);
    }

    [DataFact]
    public void ALineBreathWithAFixedCooldownAndAPetrifyingBreathWork()
    {
        var (w, g) = Make();
        var src = new MemorySource("breath3");
        src.Set(ResKey.Of("fork_breath", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(string.Join("\r\n", "2DA V2.0", "",
            "   Label Local Shape LenMin Dice DamageTypes Save DC Cooldown ThenEffect",
            "0 stonebr OW_STONEBR Cone 30 **** **** Fort 27 1d4 Petrify",
            "1 roachsp OW_ROACHSP Line 30 3d4 Acid Reflex 14 5 ****", "")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        g.Locals.Ints["OW_STONEBR"] = 1;
        g.Locals.Ints["OW_ROACHSP"] = 1;
        var foe = Foe(w, g, 1);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 1, 1, 1, 1, 1, 1, 1, 1, 1);
        Assert.True(combat.Breath(g, "stonebr", foe) >= 1);
        Assert.Contains(foe.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_PETRIFY"]);
        Assert.True(combat.Breath(g, "roachsp", foe) >= 1);
        Assert.Equal(CombatSystem.BreathCooling, combat.Breath(g, "roachsp", foe));            // five rounds, fixed
    }

    [DataFact]
    public void APrismaticGolemsTouchIsOneOfEightColoursAndItsBodyDazzlesTheWeak()
    {
        var (w, g) = Make();
        g.Locals.Ints[ForkGolems.PrismTouch] = 20;
        var foe = Foe(w, g, 1);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1);
        int hp = foe.CurrentHitPoints;
        int colour = ForkGolems.Prism(w, g, foe, combat.Dice);
        Assert.InRange(colour, 1, 8);
        Assert.True(colour == 6 ? foe.Effects.Any(e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_CONFUSED"]) : foe.CurrentHitPoints < hp);
    }

    [DataFact]
    public void ASpellOfADescriptorSpeedsOrMendsTheGolemAndADescriptorExceptionLetsItThrough()
    {
        var (w, g) = Make();
        const int Light = 67, Shadow = 41, Other = 54;
        var fx = new MemorySource("desc440");
        fx.Set(ResKey.Of(ForkGrisgol.FxTable, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "  Spell Kind Dice Type Rounds Descriptor",
            "0 **** HASTE 2d4 **** **** Light", "1 **** HEAL LEVEL **** **** Shadow", "")));
        fx.Set(ResKey.Of(ForkSpellDescriptors.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "  Spell Descriptor",
            $"0 {Light} Light", $"1 {Shadow} Shadow,Darkness", "")));
        w.Resources.AddFirst(fx); w.Resources.ClearCaches();
        g.Locals.Ints[SpellDefense.SpellImmuneLocal] = 1;
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 1, 1, 1);
        Assert.True(ForkSpellDescriptors.Has(w, null, Shadow, "Shadow"));
        Assert.False(ForkSpellDescriptors.Has(w, null, Other, "Shadow"));
        Assert.True(SpellDefense.MagicImmune(w, g, null, Light));                           // taken over: it is not cast on the golem
        Assert.Contains(g.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_HASTE"]);
        g.CurrentHitPoints = g.MaxHitPoints - 20;
        int hp = g.CurrentHitPoints;
        Assert.True(SpellDefense.MagicImmune(w, g, null, Shadow));
        Assert.Equal(hp + Math.Max(1, OpenWinter.Game.Spells.SpellTable.Innate(w, Shadow)), g.CurrentHitPoints);   // a point a level
        Assert.True(SpellDefense.MagicImmune(w, g, null, Other));                           // anything else is shrugged off
        var rope = new MemorySource("rope440");
        rope.Set(ResKey.Of(ForkGrisgol.FxTable, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "  Spell Kind Dice Type Rounds Descriptor", "0 54 PARALYZE **** **** 1 ****", "")));
        w.Resources.AddFirst(rope); w.Resources.ClearCaches();
        Assert.True(SpellDefense.MagicImmune(w, g, null, 54));                              // Rope Trick-like: held one round
        Assert.Contains(g.Effects, e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_PARALYZE"]);
        g.Locals.Strings[ForkSpellDescriptors.ImmuneLocal] = "Shadow";                      // (the row still takes a shadow spell over first)
        Assert.True(ForkSpellDescriptors.Excepts(w, g, null, Shadow));
        Assert.False(ForkSpellDescriptors.Excepts(w, g, null, Other));
    }

    [DataFact]
    public void ASpellWithAnImmunityEffectRowHurtsOrHidesTheGolemAndItsScrollsMadden()
    {
        var (w, g) = Make();
        var src = new MemorySource("grisgol438");
        src.Set(ResKey.Of(ForkGrisgol.FxTable, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "  Spell Kind Dice Type Rounds",
            "0 7 DAMAGE 2d6 Magical ****", "1 8 INVISIBLE **** **** 5", "")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        g.Locals.Ints[SpellDefense.SpellImmuneLocal] = 1;
        int hp = g.CurrentHitPoints;
        Assert.True(SpellDefense.MagicImmune(w, g, null, 7));                      // taken over: Erase hurts it
        Assert.InRange(hp - g.CurrentHitPoints, 2, 12);
        Assert.True(SpellDefense.MagicImmune(w, g, null, 8));
        Assert.Contains(g.Effects, e => e.SpellId == 8);                           // Secret Page: invisible
        // The scrolls: a reader that fails the save loses Intelligence, a point more each week, and a cure ends it.
        var reader = w.Creatures.FromTemplate(new GffStruct());
        reader.Classes.Add(new CreatureClass { Class = 4, Level = 1 });
        reader.MaxHitPoints = reader.CurrentHitPoints = 20; reader.Abilities[3] = 10;
        w.Register(reader); CreatureRules.EnsureInit(w, reader);
        w.AddToArea(reader, g.Area!, new Vector3(6, 2, 0), 0);
        w.System<OpenWinter.Game.Combat.CombatSystem>().Dice = new ScriptedDice(1, 1, 1, 1);   // a 20 would save whatever the DC: fixed dice, not the random ones
        Assert.True(ForkMadness.Read(w, reader, 99));                               // DC 99: no save holds
        Assert.Equal(1, ForkMadness.Drained(w, reader));
        Assert.Equal(9, CreatureRules.AbilityScore(w, reader, NwRules.AbilityInt));
        Assert.False(ForkMadness.Read(w, reader, 99));                              // already cursed
        reader.Locals.Ints[ForkMadness.DayLocal] -= 15;                              // two weeks and a day later
        Assert.Equal(3, ForkMadness.Drained(w, reader));
        ForkMadness.Refresh(w, reader);
        Assert.Equal(7, CreatureRules.AbilityScore(w, reader, NwRules.AbilityInt));
        Assert.True(ForkMadness.Cure(w, reader));
        Assert.Equal(10, CreatureRules.AbilityScore(w, reader, NwRules.AbilityInt));
    }

    // ---- request 469, items 1-5 (J6, ApiLevel 123) ----

    static void RockTable(World w)
    {
        var src = new MemorySource("rockshot");
        src.Set(ResKey.Of("fork_breath", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(string.Join("\n", "2DA V2.0", "",
            "   Label Local Shape LenMin Width Dice StrMod Save DC Cooldown Ammo AimDC Reload BigHD BigDice",
            "0 rockshot OW_ROCKSHOT Hurl 200 5 6d6 1 Reflex 15 1 3d4 15 **** **** ****", "")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void ASiegeGolemHurlsARockAtASquareForItsDiceAndStrengthAndHasAmmoForOnlySoMany()
    {
        var (w, g) = Make();
        RockTable(w);
        g.Locals.Ints["OW_ROCKSHOT"] = 1;
        g.Abilities[0] = 30;                                                         // +10
        var foe = Foe(w, g, 30);
        var bystander = Foe(w, g, 33);                                                // 10 feet from the target: out of its square
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 2, 2, 2, 20, 3, 3, 3, 3, 3, 3, 1);        // 3d4 = 6 rocks, the check (20), 6d6 = 18, the save fails
        int hp = foe.CurrentHitPoints;
        Assert.Equal(1, combat.Breath(g, "rockshot", foe));
        Assert.Equal(hp - 28, foe.CurrentHitPoints);                                  // 6d6 + Strength 10
        Assert.Equal(200, bystander.CurrentHitPoints);
        Assert.Equal(5, g.Locals.Ints["OW_AMMO_rockshot"]);
        Assert.Equal(CombatSystem.BreathCooling, combat.Breath(g, "rockshot", foe));  // one a round
        g.Locals.Floats.Clear();
        g.Locals.Ints["OW_AMMO_rockshot"] = 0;
        Assert.Equal(CombatSystem.BreathNoAmmo, combat.Breath(g, "rockshot", foe));
    }

    [DataFact]
    public void ARockThatMissesItsCheckFallsAwayFromTheTargetAndAHalfDamageSaveHalves()
    {
        var (w, g) = Make();
        RockTable(w);
        g.Locals.Ints["OW_ROCKSHOT"] = 1;
        var foe = Foe(w, g, 30);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 1, 1, 1, 1, 5);                              // rocks 3, the check fails (1), the direction d8 = 5
        Assert.Equal(0, combat.Breath(g, "rockshot", foe));                            // it lands 15 feet away from the foe
        Assert.Equal(200, foe.CurrentHitPoints);
        g.Locals.Floats.Clear();
        combat.Dice = new ScriptedDice(1, 20, 4, 4, 4, 4, 4, 4, 20, 20, 20);                 // the check passes, 6d6 = 24, the save passes: half
        Assert.Equal(1, combat.Breath(g, "rockshot", foe));
        Assert.Equal(188, foe.CurrentHitPoints);                                    // 24 halved
        var (cw, cg) = Make(classic: true);
        RockTable(cw);
        cg.Locals.Ints["OW_ROCKSHOT"] = 1;
        Assert.Equal(CombatSystem.BreathClassic, cw.System<CombatSystem>().Breath(cg, "rockshot", Foe(cw, cg, 30)));
    }

    [DataFact]
    public void ASoiledWoundCostsTheNegativeEnergyDamageNextRound()
    {
        var (w, g) = Make();
        g.Locals.Strings[ForkGolems.SoiledWound] = "2d4";
        var foe = Foe(w, g, 1);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 3, 4);                                       // 2d4 = 7
        ForkGolems.OnHit(w, new AttackContext { World = w, Attacker = g, Target = foe, Dice = combat.Dice }, 9);
        Assert.Equal(200, foe.CurrentHitPoints);                                       // nothing yet
        for (int i = 0; i < 14; i++) w.Step(0.5f);                                     // past a round
        Assert.Equal(193, foe.CurrentHitPoints);
        var undead = Foe(w, g, 2); undead.Race = CombatK.RaceUndead;
        ForkGolems.OnHit(w, new AttackContext { World = w, Attacker = g, Target = undead, Dice = combat.Dice }, 9);
        for (int i = 0; i < 14; i++) w.Step(0.5f);
        Assert.Equal(200, undead.CurrentHitPoints);                                    // the dead and constructs take none
        var (cw, cg) = Make(classic: true);
        cg.Locals.Strings[ForkGolems.SoiledWound] = "2d4";
        var cfoe = Foe(cw, cg, 1);
        ForkGolems.OnHit(cw, new AttackContext { World = cw, Attacker = cg, Target = cfoe, Dice = cw.System<CombatSystem>().Dice }, 9);
        for (int i = 0; i < 14; i++) cw.Step(0.5f);
        Assert.Equal(200, cfoe.CurrentHitPoints);
    }

    [DataFact]
    public void FireHealsAThirdAndBreaksASlowWhenTheRowSaysSo()
    {
        var (w, g) = Make();
        const int Feat = 20;
        var src = new MemorySource("ironwyrm");
        src.Set(ResKey.Of(ForkEnergyHeal.Table, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes($"2DA V2.0\n\n   Feat Type Mult CureSlow\n0  {Feat} {CombatK.DamageFire} 0.3334 1\n"));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        g.Feats.Add(Feat);
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_SLOW"], SubType = k.Magical, Creator = g.Id }, k.Temporary, g, 60f);
        Assert.Contains(g.Effects, e => e.Type == k["EFFECT_TYPE_SLOW"]);
        g.CurrentHitPoints = 100;
        HitPoints.Damage(w, g, GameObject.InvalidId, 52, CombatK.DamageFire);
        Assert.Equal(117, g.CurrentHitPoints);                                         // 52 / 3 = 17 healed, none lost
        Assert.DoesNotContain(g.Effects, e => e.Type == k["EFFECT_TYPE_SLOW"]);
        HitPoints.Damage(w, g, GameObject.InvalidId, 2, CombatK.DamageFire);
        Assert.Equal(117, g.CurrentHitPoints);                                         // 2 / 3 rounds down to nothing
        HitPoints.Damage(w, g, GameObject.InvalidId, 9, CombatK.DamageCold);
        Assert.Equal(108, g.CurrentHitPoints);                                         // not fire: it hurts
    }

    // ---- request 469 (3): the cadaver golem's Absorb Flesh (ApiLevel 125) ----

    static void AbsorbTable(World w)
    {
        var src = new MemorySource("absorb");
        src.Set(ResKey.Of("fork_absorb", ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "",
            "   Part Skills Feat NeedClass NeedFeat NeedRace",
            "0 hand 10,11 20 4 **** ****",
            "1 leg 12 21 99 **** ****",
            "2 eye **** 22 **** **** ****", "")));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
    }

    [DataFact]
    public void AbsorbedFleshGivesTheOwnersSkillsPaidForOutOfOthersAnAbilityOneAtATimeAndHealing()
    {
        var (w, g) = Make();
        AbsorbTable(w);
        g.Locals.Ints[ForkAbsorb.GolemLocal] = 1;
        g.Skills[5] = 6; g.Skills[6] = 3;
        int total = g.Skills.Sum(), cap = g.TotalLevel + 3;
        var body = Foe(w, g, 2);
        body.Skills[10] = 4; body.Skills[11] = 100; body.Classes[0].Class = 4;           // 100 ranks: the golem's own Hit Dice + 3 stops it
        g.MaxHitPoints = 200; g.CurrentHitPoints = 100;
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 3, 4);                        // 2d8 = 7, +5
        Assert.Equal(ForkAbsorb.Done, ForkAbsorb.Absorb(w, g, body, "hand", true));
        Assert.Equal(4, g.Skills[10]);                                                    // what the owner had
        Assert.Equal(Math.Min(cap, 9), g.Skills[11]);                                     // paid for with the ranks it had: 9 in all, and no more than HD + 3
        Assert.True(g.Skills.Sum() <= total);                                             // the total never grows
        Assert.Contains(20, g.Feats);                                                     // the owner was of class 4
        Assert.Equal(112, g.CurrentHitPoints);
        Assert.True(body.IsDestroyed);                                                    // it can't be eaten twice
        // a second part: the ability needs a class the owner doesn't have, so it keeps the first; with one the owner has and the new one asked for, it swaps
        var other = Foe(w, g, 3);
        Assert.Equal(ForkAbsorb.Done, ForkAbsorb.Absorb(w, g, other, "leg", true));
        Assert.Contains(20, g.Feats); Assert.DoesNotContain(21, g.Feats);
        var third = Foe(w, g, 4);
        Assert.Equal(ForkAbsorb.Done, ForkAbsorb.Absorb(w, g, third, "eye", false));      // the script keeps the old one
        Assert.Contains(20, g.Feats); Assert.DoesNotContain(22, g.Feats);
        var fourth = Foe(w, g, 5);
        Assert.Equal(ForkAbsorb.Done, ForkAbsorb.Absorb(w, g, fourth, "eye", true));
        Assert.DoesNotContain(20, g.Feats); Assert.Contains(22, g.Feats);                 // one at a time
    }

    [DataFact]
    public void AbsorbingRefusesWhatIsNotABodyNotAGolemOrUnderTheClassicRules()
    {
        var (w, g) = Make();
        AbsorbTable(w);
        var body = Foe(w, g, 2);
        Assert.Equal(ForkAbsorb.NotAbsorber, ForkAbsorb.Absorb(w, g, body, "hand", true));
        g.Locals.Ints[ForkAbsorb.GolemLocal] = 1;
        Assert.Equal(ForkAbsorb.NoRow, ForkAbsorb.Absorb(w, g, body, "tail", true));
        var dead = Foe(w, g, 3); dead.Race = CombatK.RaceUndead;
        Assert.Equal(ForkAbsorb.NotBody, ForkAbsorb.Absorb(w, g, dead, "hand", true));
        Assert.Equal(ForkAbsorb.NotBody, ForkAbsorb.Absorb(w, g, g, "hand", true));
        var (cw, cg) = Make(classic: true);
        AbsorbTable(cw);
        cg.Locals.Ints[ForkAbsorb.GolemLocal] = 1;
        Assert.Equal(ForkAbsorb.Classic, ForkAbsorb.Absorb(cw, cg, Foe(cw, cg, 2), "hand", true));
    }

    [DataFact]
    public void AFxRowWithALocalIsOnlyForCreaturesWithItAndBeatsTheRowWithoutOneForTheSameSpell()
    {
        var (w, g) = Make();
        const int Mud = 54;
        var src = new MemorySource("fxlocal");
        src.Set(ResKey.Of(ForkGrisgol.FxTable, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "  Spell Kind Dice Type Rounds Descriptor Local",
            $"0 {Mud} HEAL FULL **** **** **** ****",                      // for every creature that has spell immunity
            $"1 {Mud} SLOW 2d6 **** **** **** OW_DRAKESTONE", "")));       // the drakestone golem answers it its own way
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        var k = EffectConstants.Of(w);
        w.System<CombatSystem>().Dice = new ScriptedDice(1, 3, 3);
        g.Locals.Ints[SpellDefense.SpellImmuneLocal] = 1;
        g.CurrentHitPoints = g.MaxHitPoints - 30;
        Assert.True(SpellDefense.MagicImmune(w, g, null, Mud));                              // no variable: the general row, it heals
        Assert.Equal(g.MaxHitPoints, g.CurrentHitPoints);
        Assert.DoesNotContain(g.Effects, e => e.Type == k["EFFECT_TYPE_SLOW"]);
        g.CurrentHitPoints = g.MaxHitPoints - 30;
        g.Locals.Ints["OW_DRAKESTONE"] = 1;
        Assert.True(SpellDefense.MagicImmune(w, g, null, Mud));                              // with it: the row of its own, it is slowed and not healed
        Assert.Contains(g.Effects, e => e.Type == k["EFFECT_TYPE_SLOW"]);
        Assert.Equal(g.MaxHitPoints - 30, g.CurrentHitPoints);
        // a table with only a Local row: a creature without the variable is not touched by it (and shrugs the spell off)
        var only = new MemorySource("fxonly");
        only.Set(ResKey.Of(ForkGrisgol.FxTable, ResType.TwoDA), System.Text.Encoding.UTF8.GetBytes(string.Join("\n", "2DA V2.0", "", "  Spell Kind Dice Type Rounds Descriptor Local", $"0 {Mud} HEAL FULL **** **** **** OW_DRAKESTONE", "")));
        w.Resources.AddFirst(only); w.Resources.ClearCaches();
        g.Locals.Ints["OW_DRAKESTONE"] = 0;
        g.CurrentHitPoints = g.MaxHitPoints - 30;
        Assert.True(SpellDefense.MagicImmune(w, g, null, Mud));
        Assert.Equal(g.MaxHitPoints - 30, g.CurrentHitPoints);
    }

    [DataFact]
    public void AbsorbingTakesOnlyHumanoidsAliveOrNewlyDeadLoseSkillsOfTheScriptsChoiceFirstAndTakesARound()
    {
        var (w, g) = Make();
        AbsorbTable(w);
        g.Locals.Ints[ForkAbsorb.GolemLocal] = 1;
        g.Skills[5] = 9; g.Skills[6] = 3; g.Skills[7] = 4;
        var vermin = Foe(w, g, 2); vermin.Race = CombatK.RaceVermin;
        Assert.Equal(ForkAbsorb.NotBody, ForkAbsorb.Absorb(w, g, vermin, "hand", true));        // not a humanoid
        var old = Foe(w, g, 3);
        HitPoints.Damage(w, old, GameObject.InvalidId, 9999, CombatK.DamageMagical);
        Assert.True(old.IsDead);
        old.Locals.Floats[HitPoints.DiedAt] = (float)w.GameTime - 700f;                          // dead longer than ten minutes
        Assert.Equal(ForkAbsorb.NotBody, ForkAbsorb.Absorb(w, g, old, "hand", true));
        var fresh = Foe(w, g, 4);
        fresh.Skills[10] = 3;
        HitPoints.Damage(w, fresh, GameObject.InvalidId, 9999, CombatK.DamageMagical);
        Assert.True(fresh.IsDead);
        Assert.Equal(ForkAbsorb.Done, ForkAbsorb.Absorb(w, g, fresh, "hand", true, "7"));        // it chose to give up skill 7
        Assert.Equal(3, g.Skills[10]);
        Assert.Equal(1, g.Skills[7]);                                                           // the three ranks came from the one it named, not from the highest (skill 5)
        Assert.Equal(9, g.Skills[5]);
        Assert.IsType<WaitAction>(g.Actions[^1]);                                               // a full round: nothing else for six seconds
    }

    [DataFact]
    public void ARockStaysOnItsSquareOnceItHitAndEachEarlierMissAddsTwoToTheNextCheck()
    {
        var (w, g) = Make();
        var src = new MemorySource("rockaim");
        int bab = CreatureRules.BaseAttackBonus(w, g);
        int intMod = CreatureRules.AbilityScore(w, g, NwRules.AbilityInt) > 0 ? CreatureRules.AbilityModifier(w, g, NwRules.AbilityInt) : 0;
        int dc = 10 + bab + intMod + 2;                                                      // a 10 misses by 2: and hits once it has missed one time
        src.Set(ResKey.Of("fork_breath", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(string.Join("\n", "2DA V2.0", "",
            "   Label Local Shape LenMin Width Dice StrMod Save DC Cooldown Ammo AimDC",
            $"0 rockshot OW_ROCKSHOT Hurl 200 5 6d6 0 Reflex 15 **** **** {dc}", "")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        g.Locals.Ints["OW_ROCKSHOT"] = 1;
        var foe = Foe(w, g, 30);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 10, 1, 7, 3, 3, 3, 3, 3, 3, 1);                   // the check 10 misses, the direction 1
        Assert.Equal(0, combat.Breath(g, "rockshot", foe));
        Assert.Equal(200, foe.CurrentHitPoints);
        Assert.Equal(1, g.Locals.Ints[CombatSystem.HurlMisses + "rockshot"]);
        g.Locals.Floats.Clear();
        combat.Dice = new ScriptedDice(1, 10, 3, 3, 3, 3, 3, 3, 1);                          // the same 10, and one miss behind it: +2, it lands
        Assert.Equal(1, combat.Breath(g, "rockshot", foe));
        Assert.Equal(182, foe.CurrentHitPoints);
        g.Locals.Floats.Clear();
        combat.Dice = new ScriptedDice(1, 1, 3, 3, 3, 3, 3, 3, 1);                           // a 1 would miss, but it is on the square now and stays on it
        Assert.Equal(1, combat.Breath(g, "rockshot", foe));
        Assert.Equal(166, foe.CurrentHitPoints);                                          // no check was rolled: the 1 went into the damage dice (1+3x5)
        g.Locals.Floats.Clear();
        var other = Foe(w, g, 60);                                                            // another target: aimed again, the check is rolled again
        combat.Dice = new ScriptedDice(1, 1, 1);
        Assert.Equal(0, combat.Breath(g, "rockshot", other));
        Assert.Equal(200, other.CurrentHitPoints);
    }

    [DataFact]
    public void ARockBreaksWhatIsInItsSquareLoadsForTwoMoveActionsAndTheHugeOnesThrow6d8()
    {
        var (w, g) = Make();
        var src = new MemorySource("rockbig");
        src.Set(ResKey.Of("fork_breath", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(string.Join("\n", "2DA V2.0", "",
            "   Label Local Shape LenMin Width Dice StrMod Save DC Cooldown AimDC Reload BigHD BigDice",
            "0 rockshot OW_ROCKSHOT Hurl 200 5 6d6 0 Reflex 15 1 5 2 1 6d8", "")));
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        g.Locals.Ints["OW_ROCKSHOT"] = 1;
        var foe = Foe(w, g, 30);
        var crate = new Placeable { HitPoints = 100, CurrentHitPoints = 100 };
        w.AddToArea(crate, g.Area!, g.Position + new Vector3(30, 0, 0), 0);
        var combat = w.System<CombatSystem>();
        combat.Dice = new ScriptedDice(1, 20, 8, 8, 8, 8, 8, 8, 1);                           // 6d8, all eights: 48 (the Hit Dice are enough for the big dice)
        Assert.Equal(1, combat.Breath(g, "rockshot", foe));
        Assert.Equal(152, foe.CurrentHitPoints);
        Assert.True(crate.CurrentHitPoints < 100);                                            // "creatures and objects"
        Assert.IsType<WaitAction>(g.Actions[^1]);                                             // two move actions to load it again
        Assert.Equal(CombatSystem.BreathCooling, combat.Breath(g, "rockshot", foe));
    }
}
