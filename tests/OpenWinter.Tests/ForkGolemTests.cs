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
}
