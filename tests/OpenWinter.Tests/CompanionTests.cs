using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Dragonkith: Sorcerous Knack's one lasting choice, Share Spells, and marks that last until a rest.</summary>
public class CompanionTests
{
    const int MageArmor = 102, MagicMissile = 107, Fireball = 58;

    [DataFact]
    public void TheKnackIsOneSpellForGoodAndNeedsTheCharismaForIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        // the character's final Charisma, whatever its race adds or takes
        void Charisma(int score) => pc.Abilities[NwRules.AbilityCha] += score - CreatureRules.AbilityScore(w, pc, NwRules.AbilityCha);
        Charisma(11);
        int armorLevel = w.Resources.TwoDA("spells").GetInt(MageArmor, "Wiz_Sorc", -1);
        Assert.Equal(1, armorLevel);
        Assert.Null(ForkCompanion.KnackRefusal(w, pc, MageArmor));                          // 11 = 10 + 1
        Assert.Contains("Charisma 13", ForkCompanion.KnackRefusal(w, pc, Fireball));        // a 3rd level spell
        ForkCompanion.KnackChosen(pc, MageArmor);
        Charisma(18);
        Assert.Null(ForkCompanion.KnackRefusal(w, pc, MageArmor));
        Assert.Contains("can't change", ForkCompanion.KnackRefusal(w, pc, MagicMissile));

        var source = new MemorySource("fork knack");
        source.Set(ResKey.Of("fork_knack", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n   Feat Class\r\n0  {ForkCompanion.FeatKnack} 4\r\n"));
        w.Resources.AddFirst(source);
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = 4, Level = 7 });
        pc.Classes.Add(new CreatureClass { Class = 10, Level = 5 });
        Assert.Equal(7, ForkCompanion.KnackCasterLevel(w, pc));                             // that class's level, not the total
    }

    [DataFact]
    public void ASelfSpellReachesTheTouchingDragonAndEndsWhenTheyPart()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        w.EnableScripts();
        var dragon = w.Creatures.FromBlueprint("x0_wyrmling_red")!;
        w.AddToArea(dragon, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        pc.Locals.Objects[ForkCompanion.DragonLocal] = dragon.Id;
        void CastOnSelf()
        {
            pc.Actions.Clear();
            pc.Actions.Add(new CastSpellAction { Spell = MageArmor, Cheat = true, Instant = true, Target = pc.Id, CasterLevel = 5 });
            for (int i = 0; i < 90; i++) f.Server.Tick(1f / GameServer.TickRate);
        }
        bool Has(Creature c) => c.Effects.Any(e => e.SpellId == MageArmor);

        CastOnSelf();
        Assert.True(Has(pc));
        Assert.False(Has(dragon));                                                          // no Share Spells yet
        pc.Feats.Add(ForkCompanion.FeatShareSpells);
        CastOnSelf();
        Assert.True(Has(dragon));
        ForkCompanion.CheckShared(w, dragon);
        Assert.True(Has(dragon));                                                           // still close
        dragon.Position = pc.Position + new Vector3(40, 0, 0);                              // over 100 feet
        ForkCompanion.CheckShared(w, dragon);
        Assert.False(Has(dragon));
        Assert.True(Has(pc));
        dragon.Position = pc.Position + new Vector3(1, 0, 0);
        ForkCompanion.CheckShared(w, dragon);
        Assert.False(Has(dragon));                                                          // coming back doesn't restore it

        dragon.Position = pc.Position + new Vector3(10, 0, 0);                              // not touching
        CastOnSelf();
        Assert.False(Has(dragon));
    }

    [DataFact]
    public void TabletopRulesTakeTheKnackAndTheResistanceFromTheDragon()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityCha] += 18 - CreatureRules.AbilityScore(w, pc, NwRules.AbilityCha);
        const int Red = 6, White = 10;                                                       // ZH_DK_COLOR: colour number plus one
        var source = new MemorySource("fork dragon");
        source.Set(ResKey.Of("fork_knacklist", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n   Color Spell\r\n0  {Red - 1} {Fireball}\r\n1  {White - 1} {MageArmor}\r\n"));
        source.Set(ResKey.Of("fork_resist", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Class Type MinLevel Amount Companion\r\n0  27060 4 16 1 5 1\r\n"));
        w.Resources.AddFirst(source);
        pc.Classes.Clear(); pc.Classes.Add(new CreatureClass { Class = 4, Level = 6 });
        pc.Feats.Add(27060);                                                                // picked "acid"
        const int Acid = 16, Cold = 32, Fire = 256;                                         // DAMAGE_TYPE_*

        pc.Locals.Ints[ForkCompanion.ColorLocal] = Red;
        Assert.Contains("doesn't know", ForkCompanion.KnackRefusal(w, pc, MageArmor));
        Assert.Null(ForkCompanion.KnackRefusal(w, pc, Fireball));
        Assert.Equal(5, ForkClassRules.FeatResistance(w, pc, Fire));                        // a red dragon: fire, not the acid picked
        Assert.Equal(0, ForkClassRules.FeatResistance(w, pc, Acid));
        pc.Locals.Ints[ForkCompanion.ColorLocal] = White;
        Assert.Equal(5, ForkClassRules.FeatResistance(w, pc, Cold));
        pc.Locals.Ints[ForkCompanion.TrialLocal] = 1;                                       // not accepted yet
        Assert.Equal(0, ForkClassRules.FeatResistance(w, pc, Cold));
        Assert.Contains("accepted", ForkCompanion.KnackRefusal(w, pc, Fireball));
        pc.Locals.Ints.Remove(ForkCompanion.TrialLocal);
        pc.Locals.Ints[ForkCompanion.ColorLocal] = 14;                                      // sapphire: sonic
        Assert.Equal(2048, ForkCompanion.BreathType(pc));
        pc.Locals.Ints[ForkCompanion.ColorLocal] = 12;                                      // crystal: light, no energy type
        Assert.Equal(0, ForkClassRules.FeatResistance(w, pc, Cold));
        pc.Locals.Ints.Remove(ForkCompanion.ColorLocal);
        Assert.Equal(0, ForkClassRules.FeatResistance(w, pc, Cold));                        // no dragon, no resistance

        Assert.Empty(OpenWinter.Game.Requests.AbilityRequests.SubOptions(w, ForkCompanion.FeatKnack, pc));   // not chosen yet
        ForkCompanion.KnackChosen(pc, Fireball);
        Assert.Equal(Fireball, ForkCompanion.KnackSpell(pc));

        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(5, ForkClassRules.FeatResistance(w, pc, Acid));                        // classic: the element picked
    }

    [DataFact]
    public void TabletopSharingGoesBothWaysAndCanBeTurnedOff()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        w.EnableScripts();
        var dragon = w.Creatures.FromBlueprint("x0_wyrmling_red")!;
        w.AddToArea(dragon, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        pc.Locals.Objects[ForkCompanion.DragonLocal] = dragon.Id;
        dragon.Locals.Objects[ForkCompanion.OwnerLocal] = pc.Id;
        pc.Feats.Add(ForkCompanion.FeatShareSpells);
        void OnSelf(Creature who)
        {
            who.Actions.Clear();
            who.Actions.Add(new CastSpellAction { Spell = MageArmor, Cheat = true, Instant = true, Target = who.Id, CasterLevel = 5 });
            for (int i = 0; i < 90; i++) f.Server.Tick(1f / GameServer.TickRate);
        }
        void Clear() { pc.Effects.RemoveAll(e => e.SpellId == MageArmor); dragon.Effects.RemoveAll(e => e.SpellId == MageArmor); }
        bool Has(Creature c) => c.Effects.Any(e => e.SpellId == MageArmor);

        OnSelf(dragon);
        Assert.True(Has(pc));                                                               // the dragon's spell reaches its friend
        Clear();
        pc.Locals.Ints[ForkCompanion.ShareOffLocal] = 1;
        OnSelf(pc);
        Assert.False(Has(dragon));                                                          // turned off
        pc.Locals.Ints.Remove(ForkCompanion.ShareOffLocal);
        Clear();
        pc.Locals.Ints[ForkCompanion.ColdLocal] = 1;
        OnSelf(pc);
        Assert.False(Has(dragon));                                                          // a cold dragon takes no share
        pc.Locals.Ints.Remove(ForkCompanion.ColdLocal);
        Clear();
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        OnSelf(dragon);
        Assert.False(Has(pc));                                                              // classic: one way only
    }

    [DataFact]
    public void ABondedDragonsBreathComesBackAfterAFewRoundsAtTheTable()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        var dragon = w.Creatures.FromBlueprint("x0_wyrmling_red")!;
        w.AddToArea(dragon, pc.Area!, pc.Position + new Vector3(3, 0, 0), 0);
        CreatureRules.EnsureInit(w, dragon);                                                // abilities load on first use
        var ability = dragon.SpellAbilities[0];
        void Spend() { foreach (var a in dragon.SpellAbilities) a.Ready = false; ForkCompanion.BreathSpent(w, dragon); }
        void Run(float seconds) { for (int i = 0; i < seconds * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate); }

        Spend();                                                                            // not bonded: nothing changes
        Run(25);
        Assert.False(ability.Ready);
        dragon.Locals.Objects[ForkCompanion.OwnerLocal] = pc.Id;
        Spend();
        Run(5);                                                                             // less than one round
        Assert.False(ability.Ready);
        Run(20);                                                                            // past four rounds
        Assert.True(ability.Ready);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Spend();
        Run(25);
        Assert.False(ability.Ready);                                                        // classic: uses a day
    }

    [DataFact]
    public void BlindsensePinpointsAHiddenCreatureWithoutSeeingIt()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        var dragon = w.Creatures.FromBlueprint("x0_wyrmling_red")!;
        w.AddToArea(dragon, pc.Area!, pc.Position + new Vector3(5, 0, 0), 0);
        CreatureRules.EnsureInit(w, pc);
        pc.Effects.Add(new OpenWinter.Game.Scripting.Effect { Type = CombatK.EffectInvisibility });
        void Look() { dragon.Society.MustRecheck.Add(pc.Id); for (int i = 0; i < 6 * GameServer.TickRate; i++) f.Server.Tick(1f / GameServer.TickRate); }
        dragon.Locals.Ints["OW_BLINDSENSE"] = 60;
        Look();
        Assert.Contains(pc.Id, dragon.Society.Heard);                                       // it knows where
        Assert.False(CombatVision.CanSee(w, dragon, pc));                                   // but still can't see
    }

    [DataFact]
    public void NobodyCanReachACreatureUnderTheGround()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        w.EnableScripts();
        var dragon = w.Creatures.FromBlueprint("x0_wyrmling_red")!;
        w.AddToArea(dragon, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0);
        CreatureRules.EnsureInit(w, dragon);
        dragon.Locals.Ints[CreatureRules.BurrowingLocal] = 1;
        var attack = new AttackAction { Target = dragon.Id };
        Assert.Equal(ActionStatus.Failed, attack.Step(w, pc, 0.05f));
        dragon.Locals.Ints.Remove(CreatureRules.BurrowingLocal);
        Assert.NotEqual(ActionStatus.Failed, new AttackAction { Target = dragon.Id }.Step(w, pc, 0.05f));
    }

    [DataFact]
    public void ACastBreathStartsItsOwnRecharge()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World; var pc = session.Creature!;
        w.EnableScripts();
        var dragon = w.Creatures.FromBlueprint("x0_wyrmling_red")!;
        w.AddToArea(dragon, pc.Area!, pc.Position + new Vector3(3, 0, 0), 0);
        dragon.Locals.Objects[ForkCompanion.OwnerLocal] = pc.Id;
        CreatureRules.EnsureInit(w, dragon);
        int breath = dragon.SpellAbilities[0].Spell;
        dragon.Actions.Clear();
        // at a spot: a creature only casts at someone it has already seen
        dragon.Actions.Add(new CastSpellAction { Spell = breath, Instant = true, TargetLocation = pc.Location });
        for (int i = 0; i < 60; i++) f.Server.Tick(1f / GameServer.TickRate);                // two seconds
        Assert.Contains(dragon.SpellAbilities, a => !a.Ready);                               // the cast spent a use
        Assert.True(dragon.Locals.Floats.ContainsKey(ForkCompanion.RechargeLocal));          // and started the wait
    }

    [DataFact]
    public void ACreaturesOwnSensesAndSpeedsOverrideItsRace()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var w = f.Server.World;
        var dragon = w.Creatures.FromBlueprint("x0_wyrmling_red")!;
        dragon.Locals.Ints["OW_DARKVISION"] = 600;
        dragon.Locals.Ints["OW_FORCE_RESIST"] = 4;
        dragon.Locals.Ints["OW_SPEED"] = 40;
        dragon.Locals.Ints["OW_SWIM"] = 60;
        dragon.Locals.Ints["OW_WATERBREATH"] = 1;
        Assert.Equal(600, CreatureRules.DarkvisionFeetOf(w, dragon));
        Assert.Equal(4, ForkCompanion.ForceSaveBonus(w, dragon, MagicMissile));           // a force spell
        Assert.Equal(0, ForkCompanion.ForceSaveBonus(w, dragon, Fireball));
        Assert.True(ForkCompanion.IsForceSpell("Bigbys_Crushing_Hand"));
        Assert.True(ForkCompanion.IsForceSpell("Isaacs_Greater_Missile_Storm"));
        Assert.False(ForkCompanion.IsForceSpell("Flame_Arrow"));
        Assert.Equal(40, CreatureRules.RaceSpeedFeet(w, dragon));
        Assert.Equal(60, CreatureRules.SwimSpeed(w, dragon));
        Assert.True(CreatureRules.BreathesWater(w, dragon));
    }

    [DataFact]
    public void ARestClearsTheUntilYouRestMarks()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Kith");
        var pc = session.Creature!;
        pc.Locals.Ints["OW_UNTIL_REST_DK"] = 1;
        pc.Locals.Ints["ZH_DK_APP"] = 376;
        CreatureRules.Rest(f.Server.World, pc);
        Assert.False(pc.Locals.Ints.ContainsKey("OW_UNTIL_REST_DK"));
        Assert.Equal(376, pc.Locals.Ints["ZH_DK_APP"]);
    }
}
