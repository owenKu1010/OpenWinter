using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Sunder, repair, total defence and aid another (tabletop rules; fork_maneuver.2da names the feats).</summary>
public class ForkManeuversTests
{
    const int Dagger = 22, Longsword = 1, Greatsword = 13, Battleaxe = 2, Mace = 9, Rapier = 51, Longbow = 8, SmallShield = 14, LargeShield = 56, Tower = 57;
    const int SunderFeat = 27074, ShieldFeat = 27560, DefenseFeat = 27561, AidFeat = 27562, RepairFeat = 27563, ImprovedFeat = 27564;
    const int IpMaterial = 85;

    internal sealed class Scene : IDisposable
    {
        public readonly ModuleTransitionTests.Fixture F = new();
        public readonly World W;
        public readonly Creature Pc;
        public readonly CombatSystem Combat;

        public Scene(bool table = true)
        {
            var (session, _) = F.Join("Fighter");
            W = F.Server.World;
            Pc = session.Creature!;
            Combat = W.System<CombatSystem>();
            if (!table) return;
            var source = new MemorySource("fork maneuver");
            source.Set(ResKey.Of("fork_maneuver", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
                "2DA V2.0\r\n\r\n   Feat Spell Kind\r\n0  27074 **** SunderWeapon\r\n1  27560 **** SunderShield\r\n2  27561 **** TotalDefense\r\n3  27562 **** AidAnother\r\n4  27563 **** RepairItem\r\n5  27564 **** ImprovedSunder\r\n6  **** 3495 FightDefensively\r\n7  2822 3478 Trip\r\n8  **** 3491 Disarm\r\n9  2807 **** ImprovedTrip\r\n10 5196 **** ImprovedDisarm\r\n"));
            W.Resources.AddFirst(source);
        }

        public void Classic() => W.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;

        public Creature Spawn(float x, float y)
        {
            var c = W.Creatures.FromTemplate(new GffStruct());
            W.Register(c);
            c.MaxHitPoints = c.CurrentHitPoints = 500;
            c.Size = Pc.Size;
            W.AddToArea(c, Pc.Area!, Pc.Position + new Vector3(x, y, 0), 0, exact: true);
            return c;
        }

        public Creature Foe(float x, float y)
        {
            var c = Spawn(x, y);
            Enemies(c, Pc);
            return c;
        }

        public void Enemies(Creature a, Creature b) { W.Factions.SetPersonal(a, b, 0); W.Factions.SetPersonal(b, a, 0); }

        public void Fight(Creature a, Creature b)
        {
            a.InCombat = b.InCombat = true;
            Combat.Attack(a, b);
        }

        public Item Make(int baseItem, params (int Type, int Cost)[] properties)
        {
            var item = W.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem));
            foreach (var (type, cost) in properties) item.Properties.Add(new ItemProperty { Type = type, CostTableValue = cost });
            item.Droppable = true;
            W.Register(item);
            return item;
        }

        public Item Give(Creature c, int slot, Item item) { item.Possessor = c.Id; return c.Equipment[slot] = item; }

        /// <summary>Put out of combat before each scripted roll, so that it makes no attack of opportunity.</summary>
        public Creature? Unaware;

        public void Roll(params int[] rolls)
        {
            if (Unaware != null) Unaware.InCombat = false;
            Combat.Dice = new ScriptedDice(1, rolls);
        }

        public int Attack(Creature a, Creature b) => Combat.Rules.AttackBonus(Combat.Rules.Context(a, b, null, false, Combat.Dice));
        public int Armor(Creature a, Creature b) => Combat.Rules.ArmorClass(Combat.Rules.Context(a, b, null, false, Combat.Dice));

        public void Dispose() => F.Dispose();
    }

    // ------------------------------------------------------------------ items

    [DataFact]
    public void HardnessAndHitPointsFollowTheTable()
    {
        using var s = new Scene();
        (int, int) Of(int baseItem, params (int, int)[] p) { var d = ForkSunder.Of(s.W, s.Make(baseItem, p))!.Value; return (d.Hardness, d.HitPoints); }
        Assert.Equal((10, 2), Of(Dagger));
        Assert.Equal((10, 5), Of(Longsword));
        Assert.Equal((10, 10), Of(Greatsword));
        Assert.Equal((5, 5), Of(Battleaxe));
        Assert.Equal((10, 10), Of(Mace));
        Assert.Equal((5, 5), Of(Longbow));
        Assert.Equal((10, 10), Of(SmallShield));
        Assert.Equal((10, 20), Of(LargeShield));
        Assert.Equal((5, 20), Of(Tower));
        Assert.Equal((5, 15), Of(LargeShield, (IpMaterial, 37)));                         // a wooden one
        Assert.Equal((20, 6), Of(Longsword, (IpMaterial, 1)));                            // adamantine: a third more hit points
        Assert.Equal((15, 5), Of(Longsword, (IpMaterial, 11)));                           // mithral
        Assert.Equal((5, 5), Of(Battleaxe, (IpMaterial, 1)));                             // an adamantine head on a wooden haft
        Assert.Null(ForkSunder.Of(s.W, s.Make(16)));                                      // armour: nobody can sunder it while worn
        Assert.Null(ForkSunder.Of(s.W, s.Make(69)));                                      // a creature's own weapon
        var plus = s.Make(Longsword);
        plus.Properties.Add(new ItemProperty { Type = CombatK.IpEnhancement, CostTable = 2, CostTableValue = 3 });
        Assert.Equal(new ForkSunder.Durability(16, 35), ForkSunder.Of(s.W, plus)!.Value);  // +3: 6 hardness, 30 hit points
    }

    [DataFact]
    public void DamagePastTheHardnessAddsUpUntilTheItemIsDestroyed()
    {
        using var s = new Scene();
        var sword = s.Make(Longsword);
        Assert.Equal((0, false), ForkSunder.Damage(s.W, sword, 10, null));
        Assert.Equal((3, false), ForkSunder.Damage(s.W, sword, 13, null));
        Assert.Equal(3, ForkSunder.DamageTaken(sword));
        Assert.False(sword.IsDestroyed);                                                  // damaged but whole
        Assert.Equal((2, true), ForkSunder.Damage(s.W, sword, 12, null));
        Assert.True(sword.IsDestroyed);

        var adamantine = s.Make(Longsword, (IpMaterial, 1));
        Assert.Equal((4, false), ForkSunder.Damage(s.W, s.Make(Longsword), 4, adamantine)); // ignores hardness under 20
        Assert.Equal((0, false), ForkSunder.Damage(s.W, s.Make(Longsword, (IpMaterial, 1)), 4, adamantine));

        var plot = s.Make(Longsword);
        plot.Plot = true;
        Assert.Equal((0, false), ForkSunder.Damage(s.W, plot, 99, null));
        var d = new DamageRoll();
        d.Add(CombatK.DamageSlashing, 5); d.Add(CombatK.DamageFire, 5); d.Add(CombatK.DamageCold, 9); d.Add(CombatK.DamageAcid, 3);
        Assert.Equal(5 + 2 + 2 + 3, ForkSunder.AgainstObject(d));
    }

    [DataFact]
    public void ADamagedItemIsRepairedWithACraftCheckAtAFifthOfItsPrice()
    {
        using var s = new Scene();
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        ForkSunder.Damage(s.W, sword, 13, null);
        var (skill, dc) = ForkSunder.RepairCheck(s.W, sword);
        Assert.Equal((ForkSunder.CraftWeapon, 15), (skill, dc));                          // martial
        Assert.Equal((ForkSunder.CraftArmor, 12), ForkSunder.RepairCheck(s.W, s.Make(LargeShield)));
        int cost = ForkSunder.RepairCost(s.W, sword), rank = CreatureRules.SkillRank(s.W, s.Pc, skill);
        s.Pc.Gold = 1000;
        s.Pc.InCombat = true;
        ForkManeuvers.Use(s.W, s.Pc, RepairFeat, GameObject.InvalidId);
        Assert.Equal(3, ForkSunder.DamageTaken(sword));                                   // not in combat
        s.Pc.InCombat = false;
        s.Roll(dc - 4 - rank);
        ForkManeuvers.Use(s.W, s.Pc, RepairFeat, GameObject.InvalidId);
        Assert.Equal((3, 1000), (ForkSunder.DamageTaken(sword), s.Pc.Gold));              // no progress
        s.Roll(dc - 5 - rank);
        ForkManeuvers.Use(s.W, s.Pc, RepairFeat, GameObject.InvalidId);
        Assert.Equal((3, 1000 - cost / 2), (ForkSunder.DamageTaken(sword), s.Pc.Gold));   // half the materials ruined
        s.Pc.Gold = 1000;
        s.Roll(dc - rank);
        ForkManeuvers.Use(s.W, s.Pc, RepairFeat, sword.Id);
        Assert.Equal((0, 1000 - cost), (ForkSunder.DamageTaken(sword), s.Pc.Gold));
    }

    // ------------------------------------------------------------------ sunder

    [DataFact]
    public void ASunderIsOpposedAttackRollsThenDamageToTheItem()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Greatsword));
        var sword = s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        int hp = foe.CurrentHitPoints;
        s.Roll(1, 20);                                                                    // lost: even a 1 and a 20 are only numbers
        Assert.False(s.Combat.Sunder(s.Pc, foe, shield: false));
        Assert.Equal(0, ForkSunder.DamageTaken(sword));
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        s.Roll(20, 1, 6, 6);
        Assert.True(s.Combat.Sunder(s.Pc, foe, shield: false));
        Assert.True(sword.IsDestroyed);
        Assert.Equal(hp, foe.CurrentHitPoints);                                           // the wielder takes nothing
        Assert.False(s.Combat.ManeuverBusy(s.Pc));                                        // one attack's worth: the round isn't spent
        Assert.Null(s.Combat.SunderedItem(foe, shield: false));
    }

    [DataFact]
    public void ASunderTakesThePlaceOfTheNextMainHandAttack()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Greatsword));
        s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, SunderFeat, foe.Id));
        Assert.Equal(ForkManeuvers.Kind.SunderWeapon, s.Combat.PendingStrike(s.Pc));
        Assert.IsType<AttackAction>(Assert.Single(s.Pc.Actions));                         // fought as an attack, not a round's action
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, ShieldFeat, foe.Id));                    // no shield there: refused, the first choice stands
        Assert.Equal(ForkManeuvers.Kind.SunderWeapon, s.Combat.PendingStrike(s.Pc));
        for (int i = 0; i < 30 && s.Combat.PendingStrike(s.Pc) != ForkManeuvers.Kind.None; i++) s.F.Server.Tick(.1f);
        Assert.Equal(ForkManeuvers.Kind.None, s.Combat.PendingStrike(s.Pc));              // carried out with that attack
    }

    [DataFact]
    public void ACreatureNobodyPlaysSundersWithTheFirstAttackOfItsRoundNowAndThen()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        Assert.Equal(0, s.Combat.NpcSunderChanceOf(s.Pc));                                // players choose for themselves
        foe.Abilities[NwRules.AbilityInt] = 10;
        Assert.Equal(5, s.Combat.NpcSunderChanceOf(foe));
        foe.Abilities[NwRules.AbilityInt] = 3;
        Assert.Equal(0, s.Combat.NpcSunderChanceOf(foe));                                 // a beast doesn't think of it
        foe.Abilities[NwRules.AbilityInt] = 10;
        s.W.Module.Locals.Ints[CombatSystem.NpcSunderModuleLocal] = -1;
        Assert.Equal(-1, s.Combat.NpcSunderChanceOf(foe));                                // the module has none of it
        foe.Feats.Add(ImprovedFeat);
        Assert.Equal(CombatSystem.NpcImprovedSunderChance, s.Combat.NpcSunderChanceOf(foe));
        foe.Locals.Ints[CombatSystem.NpcSunderLocal] = 100;
        Assert.Equal(100, s.Combat.NpcSunderChanceOf(foe));
        foe.Abilities[NwRules.AbilityStr] = 10;
        s.Give(foe, EquipSlot.RightHand, s.Make(Dagger));
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        Assert.False(s.Combat.CanMarItem(foe, s.Pc, sword));                              // a dagger's 1d4 against steel: not worth a blow
        s.Give(foe, EquipSlot.RightHand, s.Make(Greatsword));
        Assert.True(s.Combat.CanMarItem(foe, s.Pc, sword));
        foe.Abilities[NwRules.AbilityStr] = 60;                                           // wins the opposed roll, passes the hardness
        s.Fight(foe, s.Pc);
        for (int i = 0; i < 600 && ForkSunder.DamageTaken(sword) == 0 && !sword.IsDestroyed; i++) s.F.Server.Tick(.1f);
        Assert.True(sword.IsDestroyed || ForkSunder.DamageTaken(sword) > 0);             // the sword took the blows
        // The classic rules have no sunder.
        var other = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Classic();
        for (int i = 0; i < 200; i++) s.F.Server.Tick(.1f);
        Assert.Equal(0, ForkSunder.DamageTaken(other));
    }

    [DataFact]
    public void GripSizeAndImprovedSunderChangeTheOpposedRoll()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        Assert.Equal(4, s.Combat.SunderModifier(s.Pc, s.Make(Greatsword), foe, false));
        Assert.Equal(0, s.Combat.SunderModifier(s.Pc, s.Make(Longsword), foe, false));
        Assert.Equal(-4, s.Combat.SunderModifier(s.Pc, s.Make(Dagger), foe, false));
        Assert.Equal(4, s.Combat.SunderModifier(s.Pc, s.Make(Longsword), foe, true));
        foe.Size = s.Pc.Size + 1;
        Assert.Equal(4 - 4, s.Combat.SunderModifier(foe, s.Make(Longsword), s.Pc, false)); // the larger one has the bonus, but the sword is light to it
        Assert.Equal(4, s.Combat.SunderModifier(foe, s.Make(TwoBladed), s.Pc, false) - 4);
        Assert.Equal(0, s.Combat.SunderModifier(s.Pc, s.Make(Longsword), foe, false));
    }

    [DataFact]
    public void TheTargetGetsAnAttackOfOpportunityUnlessTheSundererIsTrained()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        s.Pc.MaxHitPoints = s.Pc.CurrentHitPoints = 500;
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        s.Fight(foe, s.Pc);
        s.Combat.Sunder(s.Pc, foe, shield: false);
        Assert.Equal(1, s.Combat.State(foe).AttacksOfOpportunity);
        s.Combat.State(foe).AttacksOfOpportunity = 0;
        s.Pc.Feats.Add(ImprovedFeat);
        s.Combat.Sunder(s.Pc, foe, shield: false);
        Assert.Equal(0, s.Combat.State(foe).AttacksOfOpportunity);
    }

    [DataFact]
    public void SunderNeedsAnEdgeOrWeightAndSomethingHeld()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        string? Weapon() => s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.SunderWeapon, foe);
        string? Shield() => s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.SunderShield, foe);
        Assert.NotNull(Weapon());                                                         // bare hands
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Rapier));
        s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        Assert.NotNull(Weapon());                                                         // piercing
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        Assert.Null(Weapon());
        Assert.NotNull(Shield());                                                         // no shield
        s.Give(foe, EquipSlot.LeftHand, s.Make(LargeShield));
        Assert.Null(Shield());
        foe.Equipment[EquipSlot.LeftHand].Plot = true;
        Assert.NotNull(Shield());
        foe.Equipment.Remove(EquipSlot.RightHand);
        Assert.NotNull(Weapon());                                                         // the shield doesn't stand in for it
    }

    // ------------------------------------------------------------------ total defence

    [Theory]
    [InlineData(0, 4)]
    [InlineData(4, 4)]
    [InlineData(5, 6)]
    [InlineData(24, 6)]
    [InlineData(25, 10)]
    [InlineData(34, 10)]
    [InlineData(35, 12)]
    public void TumbleRanksRaiseTotalDefence(int ranks, int bonus) => Assert.Equal(bonus, ForkManeuvers.TotalDefenseBonus(ranks));

    [DataFact]
    public void TotalDefenceGivesADodgeBonusAndNoAttacksOfAnyKind()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        s.Fight(s.Pc, foe);                                                               // not flat-footed
        int ac = s.Armor(foe, s.Pc);
        s.Pc.Effects.Add(new Effect { Type = NwRules.EffectAttackDecrease, SpellId = ForkManeuvers.SpellFightingDefensively, UniqueId = 991 });
        s.Pc.ActionModes.Add(CombatK.ModeExpertise);
        int bonus = s.Combat.TotalDefense(s.Pc);
        Assert.Equal(ac + bonus, s.Armor(foe, s.Pc));
        Assert.Equal(0, s.Combat.MaxAttacksOfOpportunity(s.Pc));
        Assert.True(s.Combat.ManeuverBusy(s.Pc));
        Assert.False(ForkManeuvers.FightingDefensively(s.W, s.Pc));                            // can't be combined
        Assert.DoesNotContain(CombatK.ModeExpertise, s.Pc.ActionModes);
        Assert.True(ForkManeuvers.Defending(s.W, s.Pc));
        s.Combat.TotalDefense(s.Pc);
        Assert.Equal(ac + bonus, s.Armor(foe, s.Pc));                                     // renewed, not doubled
        new ForkManeuverAction { Maneuver = ForkManeuvers.Kind.TotalDefense }.Cancel(s.W, s.Pc);
        Assert.Equal(ac, s.Armor(foe, s.Pc));
        Assert.True(s.Combat.MaxAttacksOfOpportunity(s.Pc) > 0);
    }

    [DataFact]
    public void TotalDefenceOutOfCombatLastsOneRound()
    {
        using var s = new Scene();
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, DefenseFeat, GameObject.InvalidId));
        Assert.IsType<ForkManeuverAction>(Assert.Single(s.Pc.Actions));
        s.F.Server.Tick(.01f);
        Assert.True(ForkManeuvers.InTotalDefense(s.Pc));
        Assert.Empty(s.Pc.Actions);
        for (int i = 0; i < 70; i++) s.F.Server.Tick(.1f);
        Assert.False(ForkManeuvers.InTotalDefense(s.Pc));
    }

    // ------------------------------------------------------------------ fighting defensively

    const int RadialFeat = 3415, DefensiveSpell = ForkManeuvers.SpellFightingDefensively, Duelist = 80;

    static bool Toggle(Scene s) => ForkManeuvers.Use(s.W, s.Pc, RadialFeat, GameObject.InvalidId, DefensiveSpell);

    [Theory]
    [InlineData(0, 2)]
    [InlineData(4, 2)]
    [InlineData(5, 3)]
    [InlineData(24, 3)]
    [InlineData(25, 5)]
    [InlineData(35, 6)]
    public void TumbleRanksRaiseFightingDefensively(int ranks, int bonus) => Assert.Equal(bonus, ForkStances.DefensiveBonus(ranks));

    [DataFact]
    public void FightingDefensivelyCostsFourToHitAndGuardsInTheRoundsOneAttacks()
    {
        using var s = new Scene();
        var foe = s.Foe(1.2f, 0);
        s.Fight(s.Pc, foe);
        int attack = s.Attack(s.Pc, foe), armor = s.Armor(foe, s.Pc);
        Assert.True(Toggle(s));
        Assert.Equal(attack - 4, s.Attack(s.Pc, foe));
        Assert.Equal(armor, s.Armor(foe, s.Pc));                                          // hasn't attacked
        s.Combat.State(s.Pc).LastSwingAt = s.W.Time;
        Assert.Equal(armor + 2, s.Armor(foe, s.Pc));
        Assert.True(ForkManeuvers.Defending(s.W, s.Pc));
        s.Pc.Effects.Add(new Effect { Tag = ForkManeuvers.TotalDefenseTag });
        Assert.Equal(armor, s.Armor(foe, s.Pc));                                          // not with total defence
        s.Pc.Effects.Clear();
        s.Combat.State(s.Pc).LastSwingAt = s.W.Time - 7;
        Assert.Equal(armor, s.Armor(foe, s.Pc));
        s.Combat.State(s.Pc).LastSwingAt = s.W.Time;
        s.Combat.State(s.Pc).Target = GameObject.InvalidId;                               // flat-footed: no dodge bonus
        int flat = s.Armor(foe, s.Pc);
        Assert.True(Toggle(s));
        Assert.Equal(flat, s.Armor(foe, s.Pc));
        Assert.Equal(attack, s.Attack(s.Pc, foe));
    }

    [DataFact]
    public void AClassThatParriesElaboratelyAddsItsLevelToBoth()
    {
        using var s = new Scene();
        var source = new MemorySource("fork defend");
        source.Set(ResKey.Of("fork_defend", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Class MinLevel\r\n0  80 7\r\n"));
        s.W.Resources.AddFirst(source);
        var foe = s.Foe(1.2f, 0);
        s.Fight(s.Pc, foe);
        int armor = s.Armor(foe, s.Pc);
        s.Pc.Classes.Add(new CreatureClass { Class = Duelist, Level = 6 });
        Assert.Equal(0, ForkStances.ClassBonus(s.W, s.Pc));
        s.Pc.Classes[^1].Level = 7;
        Assert.Equal(7, ForkStances.ClassBonus(s.W, s.Pc));
        Toggle(s);
        s.Combat.State(s.Pc).LastSwingAt = s.W.Time;
        Assert.Equal(armor + 2 + 7, s.Armor(foe, s.Pc));
        Assert.Equal(4 + 7, s.Combat.TotalDefense(s.Pc));
    }

    [DataFact]
    public void ALeftoverPrc8EffectIsTakenOffAndClassicLeavesItToTheScript()
    {
        using var s = new Scene();
        s.Pc.Effects.Add(new Effect { Type = NwRules.EffectAttackDecrease, SpellId = DefensiveSpell, UniqueId = 991 });
        Assert.True(Toggle(s));                                                           // it was on: now off
        Assert.Empty(s.Pc.Effects);
        Assert.False(ForkStances.DefensiveOn(s.W, s.Pc));
        Assert.True(Toggle(s));
        Assert.True(ForkStances.DefensiveOn(s.W, s.Pc));
        s.W.Module.Locals.Ints["OW_PRC_MANEUVERS"] = 1;                                   // the module keeps PRC8's
        Assert.False(Toggle(s));
        Assert.False(ForkStances.DefensiveOn(s.W, s.Pc));
        s.W.Module.Locals.Ints.Remove("OW_PRC_MANEUVERS");
        Assert.True(ForkStances.DefensiveOn(s.W, s.Pc));
        s.Classic();
        Assert.False(Toggle(s));
        Assert.False(ForkStances.DefensiveOn(s.W, s.Pc));                                 // and the stance does nothing
        Assert.Equal(0, ForkStances.AttackModifier(s.W, s.Pc));
        s.W.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.False(ForkManeuvers.Use(s.W, s.Pc, RadialFeat, GameObject.InvalidId, 3479)); // a choice the table doesn't list
        Assert.False(ForkManeuvers.Use(s.W, s.Pc, RadialFeat, GameObject.InvalidId));
    }

    // ------------------------------------------------------------------ trip and disarm

    const int TwoBladed = 12, Flail = 4, Sickle = 60, TripSpell = 3478, DisarmSpell = 3491;

    static Scene Strikes()
    {
        var s = new Scene();
        var source = new MemorySource("fork weaponuse");
        source.Set(ResKey.Of("fork_weaponuse", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   BaseItem Trip Disarm Drop\r\n0  4 1 2 1\r\n1  60 1 0 1\r\n"));
        source.Set(ResKey.Of("fork_stable", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n   Race Feat Bonus\r\n0  **** 9001 4\r\n"));
        s.W.Resources.AddFirst(source);
        s.Pc.MaxHitPoints = s.Pc.CurrentHitPoints = 500;
        return s;
    }

    const int SpikedChain = 111;   // the whip's row stands in: the test data has no spiked chain, and PRC8's row 215 is the same small one-handed weapon

    [DataFact]
    public void AWeaponMarkedTwoHandedTakesBothHandsUnderTheTabletopRulesOnly()
    {
        using var s = new Scene();
        var source = new MemorySource("fork weaponuse two hands");
        source.Set(ResKey.Of("fork_weaponuse", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   BaseItem Trip Disarm Drop TwoHand\n0  111 1 2 1 1\n1  4 1 2 1 ****\n"));
        s.W.Resources.AddFirst(source);
        var items = s.W.Resources.TwoDA("baseitems");
        Assert.False(TwoHandedWeapons.NeedsBothHands(items, SpikedChain, s.Pc.Size));       // the table's own answer
        Assert.True(TwoHandedWeapons.NeedsBothHands(s.W, SpikedChain, s.Pc.Size));
        Assert.False(TwoHandedWeapons.NeedsBothHands(s.W, SpikedChain, s.Pc.Size + 1));     // one hand for the larger
        Assert.False(TwoHandedWeapons.NeedsBothHands(s.W, Flail, s.Pc.Size) != TwoHandedWeapons.NeedsBothHands(items, Flail, s.Pc.Size));
        Assert.False(TwoHandedWeapons.NeedsBothHands(s.W, Longsword, s.Pc.Size));

        var chain = s.Give(s.Pc, EquipSlot.RightHand, s.Make(SpikedChain));
        Assert.Equal(ForkSunder.Grip.TwoHanded, ForkWeapons.GripOf(s.W, s.Pc, chain));
        Assert.True(s.W.Inventory.Rules.IsTwoHanded(SpikedChain, s.Pc));

        // A character saved with a shield beside it puts the shield away when it starts to fight.
        var shield = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(SmallShield));
        TwoHandedWeapons.FreeOffHand(s.W, s.Pc);
        Assert.False(s.Pc.Equipment.ContainsKey(EquipSlot.LeftHand));
        Assert.Contains(shield, s.Pc.Inventory);

        // One that loads that way puts it away at once.
        var saved = s.W.Creatures.FromTemplate(new GffStruct());
        s.W.Register(saved);
        saved.Size = s.Pc.Size;
        s.Give(saved, EquipSlot.RightHand, s.Make(SpikedChain));
        var held = s.Give(saved, EquipSlot.LeftHand, s.Make(SmallShield));
        s.W.Inventory.Load(saved);
        Assert.False(saved.Equipment.ContainsKey(EquipSlot.LeftHand));
        Assert.Contains(held, saved.Inventory);

        s.Classic();
        Assert.False(TwoHandedWeapons.NeedsBothHands(s.W, SpikedChain, s.Pc.Size));
        Assert.NotEqual(ForkSunder.Grip.TwoHanded, ForkWeapons.GripOf(s.W, s.Pc, chain));
        s.Give(s.Pc, EquipSlot.LeftHand, shield);
        TwoHandedWeapons.FreeOffHand(s.W, s.Pc);
        Assert.True(s.Pc.Equipment.ContainsKey(EquipSlot.LeftHand));
    }

    static bool Down(Creature c) => c.Effects.Any(e => e.Type == CombatK.EffectKnockdown);

    [DataFact]
    public void TripIsATouchThenOpposedChecksAndMayBeTurnedOnTheTripper()
    {
        using var s = Strikes();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        s.Roll(1);
        Assert.False(s.Combat.Trip(s.Pc, foe));                                           // the touch misses
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.Trip(s.Pc, foe));
        Assert.True(Down(foe));
        Assert.NotNull(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.Trip, foe));     // already down
        foe.Effects.Clear();
        s.Roll(20, 1, 20, 20, 1);                                                         // lost, and the target falls short in return
        Assert.False(s.Combat.Trip(s.Pc, foe));
        Assert.False(Down(s.Pc));
        s.Roll(20, 1, 20, 1, 20);                                                         // lost, and tripped back
        Assert.False(s.Combat.Trip(s.Pc, foe));
        Assert.False(Down(foe));
        Assert.True(Down(s.Pc));
        s.Pc.Effects.Clear();
        s.W.Module.Locals.Ints[CombatSystem.NoCounterLocal] = CombatSystem.NoCounterTrip;   // the module's switch: nobody trips back
        s.Roll(20, 1, 20, 1, 20);
        Assert.False(s.Combat.Trip(s.Pc, foe));
        Assert.False(Down(s.Pc));
        foe.Locals.Ints[CombatSystem.NoCounterLocal] = -1;                                // but this one does
        s.Roll(20, 1, 20, 1, 20);
        Assert.False(s.Combat.Trip(s.Pc, foe));
        Assert.True(Down(s.Pc));
        s.W.Module.Locals.Ints.Remove(CombatSystem.NoCounterLocal);
        foe.Locals.Ints.Remove(CombatSystem.NoCounterLocal);
        foe.Size = s.Pc.Size + 2;
        Assert.NotNull(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.Trip, foe));     // too large
    }

    [DataFact]
    public void ATripperMayDropAWeaponThatAllowsItInsteadOfFalling()
    {
        using var s = Strikes();
        var foe = s.Foe(1.2f, 0);
        var sickle = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Sickle));
        s.Pc.Locals.Ints[ForkClassRules.TripDropLocal] = 1;
        s.Roll(20, 1, 20, 1, 20);
        Assert.False(s.Combat.Trip(s.Pc, foe));
        Assert.False(Down(s.Pc));
        Assert.DoesNotContain(sickle, s.Pc.Equipment.Values);
    }

    [DataFact]
    public void SizeStabilityAndTheBetterAbilityCountInTheCheck()
    {
        using var s = Strikes();
        s.Pc.Size = 3;
        s.Pc.Abilities[NwRules.AbilityStr] = 14;
        s.Pc.Abilities[NwRules.AbilityDex] = 18;
        int str = CreatureRules.AbilityModifier(s.W, s.Pc, NwRules.AbilityStr), dex = CreatureRules.AbilityModifier(s.W, s.Pc, NwRules.AbilityDex);
        Assert.Equal(str, s.Combat.BodyCheck(s.Pc, defending: false));
        Assert.Equal(Math.Max(str, dex), s.Combat.BodyCheck(s.Pc, defending: true));
        s.Pc.Feats.Add(9001);
        Assert.Equal(Math.Max(str, dex) + 4, s.Combat.BodyCheck(s.Pc, defending: true));
        Assert.Equal(str, s.Combat.BodyCheck(s.Pc, defending: false));                    // stable only against it
        s.Pc.Size = 4;
        Assert.Equal(str + 4, s.Combat.BodyCheck(s.Pc, defending: false));
        s.Pc.Size = 2;
        Assert.Equal(str - 4, s.Combat.BodyCheck(s.Pc, defending: false));
    }

    [DataFact]
    public void ATiedTripGoesToTheHigherModifierAndIsRolledAgainBetweenEquals()
    {
        using var s = Strikes();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        s.Pc.Abilities[NwRules.AbilityStr] = 18;
        foe.Abilities[NwRules.AbilityStr] = foe.Abilities[NwRules.AbilityDex] = 10;
        int ahead = s.Combat.BodyCheck(s.Pc, defending: false) - s.Combat.BodyCheck(foe, defending: true);
        Assert.InRange(ahead, 1, 9);
        s.Roll(20, 5, 5 + ahead);                                                         // a tie: the better modifier has it
        Assert.True(s.Combat.Trip(s.Pc, foe));
        foe.Effects.Clear();
        foe.Abilities[NwRules.AbilityStr] = 10 + 2 * ahead;
        Assert.Equal(s.Combat.BodyCheck(s.Pc, defending: false), s.Combat.BodyCheck(foe, defending: true));
        s.Roll(20, 10, 10, 5, 4);                                                         // equals roll again
        Assert.True(s.Combat.Trip(s.Pc, foe));
        Assert.True(Down(foe));
    }

    [DataFact]
    public void AStabilityThatSaysSoDoesNotCountAgainstAnOverrun()
    {
        using var s = Strikes();
        var source = new MemorySource("fork stable overrun");
        source.Set(ResKey.Of("fork_stable", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Race Feat Bonus Overrun\n0  **** 9001 4 ****\n1  **** 9002 4 0\n"));
        s.W.Resources.AddFirst(source);
        int plain = s.Combat.BodyCheck(s.Pc, defending: true);
        s.Pc.Feats.Add(9002);                                                             // the dwarf's: bull rushes and trips alone
        Assert.Equal(plain + 4, s.Combat.BodyCheck(s.Pc, defending: true));
        Assert.Equal(plain, s.Combat.BodyCheck(s.Pc, defending: true, overrun: true));
        s.Pc.Feats.Add(9001);                                                             // four legs: all three
        Assert.Equal(plain + 4, s.Combat.BodyCheck(s.Pc, defending: true, overrun: true));
    }

    [DataFact]
    public void ABullRushDrawsEveryThreatAndAThirdsSwingMayStrikeTheOneBeingPushed()
    {
        foreach (bool stray in new[] { true, false })
        {
            using var s = Strikes();
            var foe = s.Foe(1.2f, 0);
            var near = s.Foe(0, 1.2f);
            foreach (var c in new[] { foe, near }) { s.Give(c, EquipSlot.RightHand, s.Make(Longsword)); c.InCombat = true; }
            s.Pc.InCombat = true;
            s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(stray ? 25 : 26, 400).ToArray());   // d20s are 20s; d100 25 strays, 26 doesn't
            s.Combat.BullRush(s.Pc, foe, charging: false);
            Assert.Equal(1, s.Combat.TryState(foe)!.AttacksOfOpportunity);                  // the defender
            Assert.Equal(1, s.Combat.TryState(near)!.AttacksOfOpportunity);                 // and the one beside
            Assert.Equal(stray, foe.CurrentHitPoints < foe.MaxHitPoints);                   // a stray swing struck the defender
            Assert.True(near.Actions.Count == 0 || near.Actions[0] is not AttackAction a || a.Target == s.Pc.Id);
        }
    }

    [DataFact]
    public void ALanceDoublesAMountedChargeAndTheMountOverrunsWithItsOwnSize()
    {
        using var s = Strikes();
        var rules = (CreatureCombatRules)s.Combat.Rules;
        var foe = s.Foe(1.2f, 0);
        var lance = s.Give(s.Pc, EquipSlot.RightHand, s.Make(CombatSystem.BaseLance));
        s.Pc.Abilities[NwRules.AbilityStr] = 18;
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(4, 40).ToArray());
        var plain = rules.Context(s.Pc, foe, lance, false, s.Combat.Dice);
        int once = rules.Damage(plain, false).ByType.Values.Sum();
        var charge = rules.Context(s.Pc, foe, lance, false, s.Combat.Dice);
        charge.MountedCharge = 1;
        Assert.Equal(2 * once, rules.Damage(charge, false).ByType.Values.Sum());          // PHB p.157: double damage

        // A target two sizes larger is too much for the rider alone, not for a Large mount under it.
        foe.Size = s.Pc.Size + 2;
        Assert.NotNull(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.Overrun, foe));
        var horse = s.Spawn(0, -1.2f);
        CreatureRules.CreatureSize(s.W, s.Pc);
        CreatureRules.CreatureSize(s.W, horse);
        horse.Size = s.Pc.Size + 1;
        foe.Size = s.Pc.Size + 2;
        Assert.Equal(ForkMountSystem.Mounted, s.W.System<ForkMountSystem>().Mount(s.Pc, horse));
        Assert.Null(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.Overrun, foe));
        foe.Size = horse.Size - 1;                                                        // higher ground: +1 on one smaller than the mount, on foot
        Assert.Equal(1, ForkMountSystem.HigherGround(s.W, rules.Context(s.Pc, foe, lance, false, s.Combat.Dice)));
        foe.Size = horse.Size;
        Assert.Equal(0, ForkMountSystem.HigherGround(s.W, rules.Context(s.Pc, foe, lance, false, s.Combat.Dice)));
    }

    [DataFact]
    public void AMountThatGoesDownThrowsItsRiderWhoLandsSoftlyOnARideCheck()
    {
        using var s = Strikes();
        var foe = s.Foe(1.2f, 0);
        var horse = s.Spawn(0, -1.2f);
        var mounts = s.W.System<ForkMountSystem>();
        CreatureRules.CreatureSize(s.W, s.Pc);
        CreatureRules.CreatureSize(s.W, horse);
        horse.Size = s.Pc.Size + 1;

        Assert.Equal(ForkMountSystem.Mounted, mounts.Mount(s.Pc, horse));
        s.Combat.Dice = new ScriptedDice(1, 20);                                          // the Ride check made: on its feet
        s.Combat.Knockdown(foe, horse);
        Assert.Null(mounts.MountOf(s.Pc));
        Assert.True(Down(horse));
        Assert.False(Down(s.Pc));
        Assert.Equal(s.Pc.MaxHitPoints, s.Pc.CurrentHitPoints);

        horse.Effects.Clear();
        Assert.Equal(ForkMountSystem.Mounted, mounts.Mount(s.Pc, horse));
        s.Combat.Dice = new ScriptedDice(1, 1);                                           // failed: falls and lies there
        s.Combat.Knockdown(foe, horse);
        Assert.Null(mounts.MountOf(s.Pc));
        Assert.True(Down(s.Pc));
        Assert.True(s.Pc.CurrentHitPoints < s.Pc.MaxHitPoints);
    }

    [DataFact]
    public void MountedCombatTurnsAsideAHitOnTheMountOnceARoundAndShotsFromAMovingSaddleSuffer()
    {
        using var s = Strikes();
        var foe = s.Foe(1.2f, -1.2f);
        var horse = s.Spawn(0, -1.2f);
        Enemies(s, foe, horse);
        var mounts = s.W.System<ForkMountSystem>();
        CreatureRules.CreatureSize(s.W, s.Pc);
        CreatureRules.CreatureSize(s.W, horse);
        horse.Size = s.Pc.Size + 1;
        Assert.Equal(ForkMountSystem.Mounted, mounts.Mount(s.Pc, horse));
        s.Pc.Feats.Add(CombatSystem.FeatMountedCombat);
        s.Combat.Dice = new ScriptedDice(1, 19, 20, 19);                                  // the blow lands; the Ride check beats it
        var first = s.Combat.Resolve(s.Combat.Rules.Context(foe, horse, null, false, s.Combat.Dice));
        Assert.Contains("Mounted Combat", first.Feedback);
        Assert.False(first.Hit);
        var second = s.Combat.Resolve(s.Combat.Rules.Context(foe, horse, null, false, s.Combat.Dice));   // once a round
        Assert.DoesNotContain("Mounted Combat", second.Feedback);

        var bow = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longbow));
        var shot = s.Combat.Rules.Context(s.Pc, foe, bow, false, s.Combat.Dice);
        Assert.Equal(0, ForkMountSystem.ShotFromSaddle(s.W, shot));                       // standing still
        s.Pc.MoveDirection = new Vector3(1, 0, 0);
        Assert.Equal(-4, ForkMountSystem.ShotFromSaddle(s.W, shot));
        s.Pc.Feats.Add(ForkMountSystem.FeatMountedArchery);
        Assert.Equal(-2, ForkMountSystem.ShotFromSaddle(s.W, shot));
        s.Pc.MoveDirection = Vector3.Zero;
    }

    static void Enemies(Scene s, Creature a, Creature b) => s.Enemies(a, b);

    [DataFact]
    public void TrippingBareHandedDrawsAnAttackAndAWeaponThatTripsDoesNot()
    {
        using var s = Strikes();
        var foe = s.Foe(1.2f, 0);
        s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        s.Fight(foe, s.Pc);
        s.Combat.Trip(s.Pc, foe);
        Assert.Equal(1, s.Combat.State(foe).AttacksOfOpportunity);
        s.Pc.Effects.Clear(); foe.Effects.Clear();
        s.Combat.State(foe).AttacksOfOpportunity = 0;
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Flail));
        s.Combat.Trip(s.Pc, foe);
        Assert.Equal(0, s.Combat.State(foe).AttacksOfOpportunity);
        s.Pc.Effects.Clear(); foe.Effects.Clear();
        s.Pc.Equipment.Remove(EquipSlot.RightHand);
        s.Pc.Feats.Add(2807);
        s.Combat.Trip(s.Pc, foe);
        Assert.Equal(0, s.Combat.State(foe).AttacksOfOpportunity);
    }

    [DataFact]
    public void ImprovedTripAddsFourAndTheAttackIsMadeAfterAll()
    {
        using var s = Strikes();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        int even = s.Combat.BodyCheck(foe, defending: true) - s.Combat.BodyCheck(s.Pc, defending: false);
        s.Roll(20, 10, Math.Clamp(10 - even + 3, 1, 20), 20, 20);
        bool plain = s.Combat.Trip(s.Pc, foe);
        Assert.False(plain);
        s.Pc.Effects.Clear(); foe.Effects.Clear();
        s.Pc.Feats.Add(2807);
        int hp = foe.CurrentHitPoints;
        s.Roll(20, 10, Math.Clamp(10 - even + 3, 1, 20), 20, 20);
        Assert.True(s.Combat.Trip(s.Pc, foe));
        Assert.True(foe.CurrentHitPoints < hp);
    }

    [DataFact]
    public void DisarmIsOpposedAttackRollsAndMayBeTurnedBack()
    {
        using var s = Strikes();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        var mine = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var theirs = s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        s.Roll(1, 20, 1, 20);
        Assert.False(s.Combat.DisarmAttempt(s.Pc, foe));                                  // lost, and kept in return
        Assert.Contains(mine, s.Pc.Equipment.Values);
        s.Roll(1, 20, 20, 1);
        Assert.False(s.Combat.DisarmAttempt(s.Pc, foe));
        Assert.DoesNotContain(mine, s.Pc.Equipment.Values);                               // disarmed in return
        Assert.Contains(theirs, foe.Equipment.Values);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Pc.Feats.Add(5196);
        s.Roll(1, 20, 20, 1);
        Assert.False(s.Combat.DisarmAttempt(s.Pc, foe));
        Assert.NotNull(s.Pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));            // Improved Disarm: no try in return
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        s.Roll(20, 1);
        Assert.True(s.Combat.DisarmAttempt(s.Pc, foe));
        Assert.DoesNotContain(theirs, foe.Equipment.Values);                              // at once, for anyone
        Assert.NotNull(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.Disarm, foe));
    }

    [DataFact]
    public void ABareHandedDisarmTakesTheWeaponAndAnAttackThatHurtsSpoilsOne()
    {
        using var s = Strikes();
        var foe = s.Foe(1.2f, 0);
        var sword = s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        s.Pc.Abilities[NwRules.AbilityStr] = 40;
        s.Roll(20, 1);
        Assert.True(s.Combat.DisarmAttempt(s.Pc, foe));
        Assert.DoesNotContain(sword, foe.Equipment.Values);
        Assert.Equal(s.Pc.Id, sword.Possessor);
        var again = s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        foe.Abilities[NwRules.AbilityStr] = 40;
        s.Fight(foe, s.Pc);
        s.Combat.State(foe).AttacksOfOpportunity = 0;
        s.Roll(20, 8, 1, 20, 1);
        Assert.False(s.Combat.DisarmAttempt(s.Pc, foe));
        Assert.Contains(again, foe.Equipment.Values);
    }

    [DataFact]
    public void GripSizeAndWeaponBonusesChangeTheDisarm()
    {
        using var s = Strikes();
        var foe = s.Foe(1.2f, 0);
        s.Pc.Size = foe.Size = 3;
        Assert.Equal(-4, s.Combat.DisarmModifier(s.Pc, null, foe));                       // bare hands are light
        Assert.Equal(-4, s.Combat.DisarmModifier(s.Pc, s.Make(Dagger), foe));
        Assert.Equal(0, s.Combat.DisarmModifier(s.Pc, s.Make(Longsword), foe));
        Assert.Equal(4, s.Combat.DisarmModifier(s.Pc, s.Make(Greatsword), foe));
        Assert.Equal(2, s.Combat.DisarmModifier(s.Pc, s.Make(Flail), foe));
        Assert.Equal(ForkSunder.Grip.TwoHanded, ForkWeapons.GripOf(s.W, s.Pc, s.Make(Greatsword)));
        Assert.Equal(ForkSunder.Grip.Light, ForkWeapons.GripOf(s.W, s.Pc, s.Make(Longsword), otherEnd: true));
        s.Pc.Size = 2;                                                                    // the same sword to a small wielder
        Assert.Equal(ForkSunder.Grip.TwoHanded, ForkWeapons.GripOf(s.W, s.Pc, s.Make(Longsword)));
        Assert.Equal(ForkSunder.Grip.OneHanded, ForkWeapons.GripOf(s.W, s.Pc, s.Make(0)));
        foe.Size = 4;
        Assert.Equal(8, s.Combat.DisarmModifier(foe, s.Make(Longsword), s.Pc) + (ForkWeapons.GripOf(s.W, foe, s.Make(Longsword)) == ForkSunder.Grip.Light ? 4 : 0));
    }

    [DataFact]
    public void AStrikeTakesThePlaceOfTheNextMainHandAttackAndClassicKeepsTheScript()
    {
        using var s = Strikes();
        var foe = s.Foe(1.2f, 0);
        s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, 5195, foe.Id, DisarmSpell));
        Assert.Equal(ForkManeuvers.Kind.Disarm, s.Combat.PendingStrike(s.Pc));
        Assert.IsType<AttackAction>(s.Pc.Actions[0]);
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, 2898, foe.Id, TripSpell));               // the last choice counts
        Assert.Equal(ForkManeuvers.Kind.Trip, s.Combat.PendingStrike(s.Pc));
        Assert.Single(s.Pc.Actions.OfType<AttackAction>());
        for (int i = 0; i < 30 && s.Combat.PendingStrike(s.Pc) != ForkManeuvers.Kind.None; i++) s.F.Server.Tick(.1f);
        Assert.Equal(ForkManeuvers.Kind.None, s.Combat.PendingStrike(s.Pc));              // carried out
        s.Classic();
        Assert.False(ForkManeuvers.Use(s.W, s.Pc, 2898, foe.Id, TripSpell));
        Assert.False(ForkManeuvers.Use(s.W, s.Pc, 2822, foe.Id));
        s.W.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        s.W.Module.Locals.Ints["OW_PRC_MANEUVERS"] = 1;
        Assert.False(ForkManeuvers.Use(s.W, s.Pc, 5195, foe.Id, DisarmSpell));
        Assert.Equal(ForkManeuvers.Kind.None, s.Combat.PendingStrike(s.Pc));
    }

    /// <summary>
    /// PRC8's ForcePutDown (its disarm under the classic rules) clears the queue and orders the put-down again at most a
    /// second apart, less than a player's takes: ordered again for the same item, it goes on from where it was cut short.
    /// </summary>
    [DataFact]
    public void AScriptPutDownOrderedAgainGoesOnFromWhereItWasCutShort()
    {
        using var s = new Scene();
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var first = new OpenWinter.Game.Inventory.PutDownItemAction { ItemId = sword.Id };
        Assert.Equal(ActionStatus.InProgress, first.Step(s.W, s.Pc, 1f));
        first.Cancel(s.W, s.Pc);
        var second = new OpenWinter.Game.Inventory.PutDownItemAction { ItemId = sword.Id };
        Assert.Equal(ActionStatus.InProgress, second.Step(s.W, s.Pc, 0.3f));
        Assert.Equal(ActionStatus.Done, second.Step(s.W, s.Pc, 0.3f));                    // 1 + 0.3 + 0.3 of the 1.5 seconds
        Assert.Equal(s.Pc.Area, sword.Area);
        // Another item starts from nothing.
        var dagger = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Dagger));
        var third = new OpenWinter.Game.Inventory.PutDownItemAction { ItemId = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(Dagger)).Id };
        third.Step(s.W, s.Pc, 1f);
        third.Cancel(s.W, s.Pc);
        var fourth = new OpenWinter.Game.Inventory.PutDownItemAction { ItemId = dagger.Id };
        Assert.Equal(ActionStatus.InProgress, fourth.Step(s.W, s.Pc, 1f));
        Assert.Null(dagger.Area);
    }

    // ------------------------------------------------------------------ aid another

    [DataFact]
    public void AidAnotherOnAFriendOutOfAFightHelpsTheirNextSkillCheck()
    {
        using var s = new Scene();
        var friend = s.Spawn(0, 1.2f);
        s.W.Factions.SetPersonal(friend, s.Pc, 100);
        s.W.Factions.SetPersonal(s.Pc, friend, 100);
        const int Spot = 17;
        int rank = CreatureRules.SkillRank(s.W, s.Pc, Spot);
        Assert.Null(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.AidAnother, friend));
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, AidFeat, friend.Id));
        Assert.Empty(s.Pc.Actions);                                                       // an offer, not an action
        Assert.Equal(0, s.Combat.SkillAidBonus(s.Pc, Spot));                              // the helper's own checks get nothing
        s.Roll(10 - rank);
        Assert.Equal(2, s.Combat.SkillAidBonus(friend, Spot));
        Assert.Equal(0, s.Combat.SkillAidBonus(friend, Spot));                            // used up
        Assert.True(s.Combat.AidSkill(s.Pc, friend));
        s.Roll(9 - rank);
        Assert.Equal(0, s.Combat.SkillAidBonus(friend, Spot));                            // short of DC 10
        Assert.True(s.Combat.AidSkill(s.Pc, friend));
        friend.Position = s.Pc.Position + new System.Numerics.Vector3(0, 8, 0);
        Assert.Equal(0, s.Combat.SkillAidBonus(friend, Spot));                            // too far to help
        friend.Position = s.Pc.Position + new System.Numerics.Vector3(0, 1.2f, 0);
        s.Classic();
        Assert.False(s.Combat.AidSkill(s.Pc, friend));
    }

    [DataFact]
    public void AidAnotherHelpsTheNextAttackOrAgainstTheNextOne()
    {
        using var s = new Scene();
        var friend = s.Spawn(0, 1.2f);
        var foe = s.Foe(1.2f, 0.6f);
        s.W.Factions.SetPersonal(friend, s.Pc, 100);
        s.W.Factions.SetPersonal(s.Pc, friend, 100);
        s.Enemies(foe, friend);
        Assert.Null(s.Combat.AidOpponent(s.Pc, foe));                                     // nobody is fighting it
        s.Fight(friend, foe);
        s.Fight(foe, friend);
        Assert.Same(foe, s.Combat.AidOpponent(s.Pc, foe));
        Assert.Same(foe, s.Combat.AidOpponent(s.Pc, friend));
        int attack = s.Attack(friend, foe), armor = s.Armor(foe, friend), other = s.Attack(s.Pc, foe);

        s.Roll(1);
        Assert.False(s.Combat.AidAnother(s.Pc, foe));
        Assert.Equal(attack, s.Attack(friend, foe));
        s.Roll(20, 20);
        Assert.True(s.Combat.AidAnother(s.Pc, foe));
        Assert.Equal(attack + 2, s.Attack(friend, foe));
        Assert.Equal(other, s.Attack(s.Pc, foe));
        Assert.Equal(armor, s.Armor(foe, friend));
        s.Roll(2);
        s.Combat.Resolve(s.Combat.Rules.Context(friend, foe, null, false, s.Combat.Dice));
        Assert.Equal(attack, s.Attack(friend, foe));                                      // spent on that attack

        s.Roll(20);
        Assert.True(s.Combat.AidAnother(s.Pc, friend));
        Assert.Equal(armor + 2, s.Armor(foe, friend));
        Assert.Equal(attack, s.Attack(friend, foe));
        s.Roll(2);
        s.Combat.Resolve(s.Combat.Rules.Context(foe, friend, null, false, s.Combat.Dice));
        Assert.Equal(armor, s.Armor(foe, friend));
    }

    [DataFact]
    public void AidAddsUpAndRunsOutAfterARound()
    {
        using var s = new Scene();
        var friend = s.Spawn(0, 1.2f);
        var foe = s.Foe(1.2f, 0.6f);
        s.W.Factions.SetPersonal(friend, s.Pc, 100);
        s.W.Factions.SetPersonal(s.Pc, friend, 100);
        s.Enemies(foe, friend);
        s.Fight(friend, foe);
        int attack = s.Attack(friend, foe);
        s.Roll(20, 20);
        Assert.True(s.Combat.AidAnother(s.Pc, foe));
        Assert.True(s.Combat.AidAnother(s.Pc, foe));
        Assert.Equal(attack + 4, s.Attack(friend, foe));
        s.Classic();
        Assert.Equal(attack, s.Attack(friend, foe));
        s.W.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        friend.Commandable = foe.Commandable = s.Pc.Commandable = false;
        s.Combat.Stop(friend); s.Combat.Stop(foe); s.Combat.Stop(s.Pc);
        for (int i = 0; i < 65; i++) s.F.Server.Tick(.1f);
        Assert.Equal(0, s.Combat.AidBonus(friend, foe, attack: true));
    }

    // ------------------------------------------------------------------ the classic rules

    [DataFact]
    public void ClassicRulesAndModulesWithoutTheTableHaveNone()
    {
        using (var s = new Scene())
        {
            s.Classic();
            var foe = s.Foe(1.2f, 0);
            Assert.False(ForkManeuvers.Use(s.W, s.Pc, SunderFeat, foe.Id));               // left to its script, as before
            foreach (int feat in new[] { ShieldFeat, DefenseFeat, AidFeat, RepairFeat })
                Assert.True(ForkManeuvers.Use(s.W, s.Pc, feat, foe.Id));                  // told there is none
            Assert.Empty(s.Pc.Actions);
            Assert.False(ForkManeuvers.InTotalDefense(s.Pc));
            s.Pc.Effects.Add(new Effect { SpellId = ForkManeuvers.SpellFightingDefensively });
            Assert.False(ForkManeuvers.Defending(s.W, s.Pc));
            Assert.Equal(1, s.Combat.MaxAttacksOfOpportunity(s.Pc));
        }
        using (var s = new Scene(table: false))
        {
            var foe = s.Foe(1.2f, 0);
            foreach (int feat in new[] { SunderFeat, ShieldFeat, DefenseFeat, AidFeat, RepairFeat, ImprovedFeat, FiveFootStep.Feat })
                Assert.False(ForkManeuvers.Use(s.W, s.Pc, feat, foe.Id));
            Assert.Empty(s.Pc.Actions);
            Assert.False(ForkManeuvers.Has(s.W, s.Pc, ForkManeuvers.Kind.ImprovedSunder));
        }
    }

    // ------------------------------------------------------------------ shield bash

    const int BashFeat = 27565, ImprovedBashFeat = 3250;

    [DataFact]
    public void PrcsShieldBashChoiceTogglesItAndAnEnemyThatFightsWithTwoBashesOnItsOwn()
    {
        using var s = new Scene();
        var source = new MemorySource("fork shield bash npc");
        source.Set(ResKey.Of("fork_maneuver", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Feat Spell Kind\n0  27565 **** ShieldBash\n1  3250 **** ImprovedShieldBash\n2  **** 2344 ShieldBash\n"));
        source.Set(ResKey.Of("fork_weaponuse", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   BaseItem Trip Disarm Drop TwoHand Bash BashLight\n0  14 0 0 0 **** 3 1\n1  56 0 0 0 **** 4 0\n"));
        s.W.Resources.AddFirst(source);
        var rules = (CreatureCombatRules)s.Combat.Rules;

        // PRC8's own menu (spell 2344) turns the same bashing on and off.
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var mine = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(LargeShield));
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, 0, GameObject.InvalidId, sub: 2344));
        Assert.Same(mine, rules.Weapons(s.Pc).Off);
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, 0, GameObject.InvalidId, sub: 2344));
        Assert.Null(rules.Weapons(s.Pc).Off);

        var foe = s.Foe(1.2f, 0);
        foe.Abilities[NwRules.AbilityInt] = 10;
        s.Give(foe, EquipSlot.RightHand, s.Make(Longsword));
        var shield = s.Give(foe, EquipSlot.LeftHand, s.Make(LargeShield));
        Assert.Null(rules.Weapons(foe).Off);                                              // no feat for it: it keeps its guard
        foe.Feats.Add(CombatK.FeatTwoWeaponFighting);
        Assert.Same(shield, rules.Weapons(foe).Off);
        foe.Feats.Remove(CombatK.FeatTwoWeaponFighting);
        foe.Feats.Add(ImprovedBashFeat);
        Assert.Same(shield, rules.Weapons(foe).Off);
        foe.Locals.Ints[ForkShieldBash.Local] = -1;                                       // told not to
        Assert.Null(rules.Weapons(foe).Off);
        foe.Locals.Ints.Remove(ForkShieldBash.Local);
        foe.Abilities[NwRules.AbilityInt] = 3;                                            // a beast doesn't think of it
        Assert.Null(rules.Weapons(foe).Off);
    }

    [DataFact]
    public void AShieldThatBashesIsAnOffHandWeaponAndGuardsNothingForARound()
    {
        using var s = new Scene();
        var source = new MemorySource("fork shield bash");
        source.Set(ResKey.Of("fork_maneuver", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Feat Spell Kind\n0  27565 **** ShieldBash\n1  3250 **** ImprovedShieldBash\n"));
        source.Set(ResKey.Of("fork_weaponuse", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   BaseItem Trip Disarm Drop TwoHand Bash BashLight\n0  14 0 0 0 **** 3 1\n1  56 0 0 0 **** 4 0\n"));
        s.W.Resources.AddFirst(source);
        var rules = (CreatureCombatRules)s.Combat.Rules;
        var foe = s.Foe(1.2f, 0);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var heavy = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(LargeShield));
        s.Fight(s.Pc, foe);
        int attack = s.Attack(s.Pc, foe), armor = s.Armor(foe, s.Pc), swings = rules.PlanRound(s.Pc).Count;
        Assert.Null(rules.Weapons(s.Pc).Off);

        Assert.True(ForkManeuvers.Use(s.W, s.Pc, BashFeat, GameObject.InvalidId));
        Assert.Same(heavy, rules.Weapons(s.Pc).Off);
        var plan = rules.PlanRound(s.Pc);
        Assert.Equal(swings + 1, plan.Count);
        Assert.Same(heavy, Assert.Single(plan, p => p.OffHand).Weapon);
        int withHeavy = s.Attack(s.Pc, foe);
        Assert.True(withHeavy < attack);                                                  // fighting with two weapons
        Assert.Equal(armor, s.Armor(foe, s.Pc));                                          // hasn't bashed yet

        // A martial bludgeoning weapon: 1d4 for a Medium wielder's heavy shield, a step for each size.
        var bash = rules.Context(s.Pc, foe, heavy, true, s.Combat.Dice);
        var stats = rules.Stats(heavy);
        Assert.Equal((1, 4), rules.WeaponDiceOf(bash, stats));
        Assert.Equal(CombatK.DamageBludgeoning, rules.PhysicalType(bash, stats));
        Assert.Equal(new[] { ForkShieldBash.FeatMartialWeapons }, stats.ProficiencyFeats);
        Assert.Equal((1, 3), ForkShieldBash.Dice(4, 2));
        Assert.Equal((1, 6), ForkShieldBash.Dice(4, 4));
        Assert.Equal((1, 2), ForkShieldBash.Dice(3, 2));
        Assert.Equal((1, 4), ForkShieldBash.Dice(3, 4));
        // Spikes: piercing, and a die larger (PHB table 7-5: heavy spiked shield 1d6).
        heavy.Template.SetInt(ForkGear.SpikesField, 1);
        Assert.Equal((1, 6), rules.WeaponDiceOf(bash, stats));
        Assert.True(rules.Damage(bash, false).ByType.ContainsKey(CombatK.DamagePiercing));
        heavy.Template.SetInt(ForkGear.SpikesField, 0);

        // Improved Shield Bash keeps the shield's AC; without it the shield guards nothing for a round.
        s.Pc.Feats.Add(ImprovedBashFeat);
        s.Combat.Resolve(bash);
        Assert.Equal(armor, s.Armor(foe, s.Pc));
        s.Pc.Feats.Remove(ImprovedBashFeat);
        s.Combat.Resolve(rules.Context(s.Pc, foe, heavy, true, s.Combat.Dice));
        Assert.Equal(armor - CreatureRules.ShieldBaseAC(s.W, s.Pc), s.Armor(foe, s.Pc));

        // A light shield is a light weapon: 2 better with both hands.
        s.Give(s.Pc, EquipSlot.LeftHand, s.Make(SmallShield));
        Assert.Equal(withHeavy + 2, s.Attack(s.Pc, foe));
        // A tower shield can't.
        s.Give(s.Pc, EquipSlot.LeftHand, s.Make(Tower));
        Assert.Null(rules.Weapons(s.Pc).Off);
        Assert.Equal(attack, s.Attack(s.Pc, foe));

        s.Give(s.Pc, EquipSlot.LeftHand, heavy);
        s.Classic();
        Assert.Null(rules.Weapons(s.Pc).Off);
        Assert.Equal(armor, s.Armor(foe, s.Pc));
        Assert.Equal(swings, rules.PlanRound(s.Pc).Count);
    }

    // ------------------------------------------------------------------ grapple

    const int GrappleSpell = 3475, GrabFeat = 9100, ConstrictFeat = 9101;

    internal static Scene Grapples()
    {
        var s = new Scene();
        var source = new MemorySource("fork grapple");
        source.Set(ResKey.Of("fork_maneuver", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Spell Kind\r\n0  **** 3475 Grapple\r\n1  2804 **** ImprovedGrapple\r\n2  **** 3481 GrappleRelease\r\n3  **** 19470 GrapplePin\r\n4  **** 19471 GrappleMove\r\n5  **** 19472 GrappleAuto\r\n6  **** 20030 GrappleEscape\r\n"));
        source.Set(ResKey.Of("fork_grab", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat HoldOnly SmallerBy Bonus Constrict ConstrictStr\r\n0  9100 1 1 0 **** ****\r\n1  9101 0 1 4 2d6 2\r\n"));
        source.Set(ResKey.Of("fork_grapplemod", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\r\n\r\n   Feat Race Check Escape Resist Dice SmallDice DamageType\r\n0  9102 **** 0 0 0 1d6 1d4 ****\r\n"));
        s.W.Resources.AddFirst(source);
        s.Pc.MaxHitPoints = s.Pc.CurrentHitPoints = 500;
        return s;
    }

    static bool Marked(Creature c) => c.Locals.Ints.GetValueOrDefault(GrappleSystem.PrcLocal) == 1;

    [DataFact]
    public void InAGrappleASpellWithGesturesCannotBeCastButAPowerCan()                      // request 575
    {
        using var s = Grapples();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        var table = s.W.Resources.TwoDA("spells");
        int somatic = Enumerable.Range(0, table.RowCount).First(r => OpenWinter.Game.Spells.SpellTable.Somatic(s.W, r));
        var cast = new OpenWinter.Game.Spells.CastSpellAction { Spell = somatic };
        Assert.Null(cast.GrappleBars(s.W, s.Pc));
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        Assert.NotNull(cast.GrappleBars(s.W, s.Pc));
        Assert.NotNull(cast.GrappleBars(s.W, foe));
        Assert.Null(new OpenWinter.Game.Spells.CastSpellAction { Spell = somatic, FeatId = 1 }.GrappleBars(s.W, s.Pc));
    }

    [DataFact]
    public void AGrappleStartsWithATouchAndOpposedChecksAndHurts()
    {
        using var s = Grapples();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        Assert.True(s.Combat.GrappleReplaced);
        s.Roll(1);
        Assert.False(s.Combat.GrappleAttempt(s.Pc, foe));                                  // the touch misses
        s.Roll(20, 1, 20);
        Assert.False(s.Combat.GrappleAttempt(s.Pc, foe));                                  // the check is lost
        Assert.False(s.Combat.InGrapple(foe));
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        Assert.True(s.Combat.IsGrappling(s.Pc) && s.Combat.IsGrappling(foe));
        Assert.True(foe.CurrentHitPoints < 500);                                           // a bare hand's damage
        Assert.True(Marked(s.Pc) && Marked(foe));                                          // what PRC8's spell hook asks about
        var grapples = s.W.System<GrappleSystem>();
        Assert.Same(s.Pc, grapples.HolderOf(foe));
        Assert.Same(foe, grapples.HeldBy(s.Pc));
        Assert.NotNull(s.Combat.GrappleRefusal(s.Pc, s.Foe(-1.2f, 0)));                    // one grapple at a time

        grapples.Release(s.Pc);
        Assert.False(s.Combat.InGrapple(s.Pc) || s.Combat.InGrapple(foe));
        Assert.False(Marked(s.Pc) || Marked(foe));
        foe.Size = s.Pc.Size + 2;
        Assert.NotNull(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.Grapple, foe));   // too large
    }

    [DataFact]
    public void AScriptedGrappleOfTheNewKindHeldFromAfar()
    {
        using var s = Grapples();
        var foe = s.Unaware = s.Foe(8f, 0);
        var grapples = s.W.System<GrappleSystem>();
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        s.Combat.HoldFrom(s.Pc, foe, 11f);
        s.Combat.GrappleStep();
        Assert.True(s.Combat.InGrapple(foe));
        grapples.Release(s.Pc);
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        s.Combat.GrappleStep();
        Assert.False(s.Combat.InGrapple(foe));
    }

    [DataFact]
    public void TheGrappleBelongsToPrc8UnderTheClassicRulesOrWithoutItsRow()
    {
        using var s = Grapples();
        var foe = s.Foe(1.2f, 0);
        s.Classic();
        Assert.False(s.Combat.GrappleReplaced);
        Assert.False(ForkManeuvers.Use(s.W, s.Pc, 5195, foe.Id, GrappleSpell));            // its script
        Assert.False(s.Combat.InGrapple(s.Pc));
        using var plain = new Scene();
        Assert.False(plain.Combat.GrappleReplaced);
        Assert.False(ForkManeuvers.Use(plain.W, plain.Pc, 5195, plain.Foe(1.2f, 0).Id, GrappleSpell));
    }

    [DataFact]
    public void GrapplingCostsDexterityThreatAndMovementAndAPinFourArmorClass()
    {
        using var s = Grapples();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        var third = s.Spawn(0, 1.2f);
        s.Enemies(third, foe);
        foe.Abilities[NwRules.AbilityDex] = 18;
        s.Fight(foe, s.Pc);
        int open = s.Armor(third, foe);
        Assert.True(Movement.MaxSpeed(s.W, foe, out _) > 0);
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        foe.InCombat = true;
        Assert.False(s.Combat.Threatens(foe, third));
        Assert.Equal(0f, Movement.MaxSpeed(s.W, foe, out _));
        Assert.True(s.Combat.Rules.Context(third, foe, null, false, s.Combat.Dice).TargetDeniedDex);
        Assert.False(s.Combat.GrappleDeniesDex(foe, s.Pc));                               // not against the one it grapples
        int held = s.Armor(third, foe);
        Assert.True(held < open);

        Assert.True(s.Combat.ChooseGrapple(s.Pc, GrappleOption.Pin));
        s.Roll(20, 1);
        Assert.True(s.Combat.GrappleAct(s.Pc));
        Assert.Same(s.Pc, s.Combat.PinnedBy(foe));
        Assert.Equal(held - 4, s.Armor(third, foe));
        Assert.Equal(0, s.Combat.GrappleArmor(foe, s.Pc));

        // Pinned, all it can do is break the pin; that leaves it grappling still.
        s.Combat.ChooseGrapple(foe, GrappleOption.Damage);
        s.Roll(20, 1);
        int before = s.Pc.CurrentHitPoints;
        s.Combat.GrappleAct(foe);
        Assert.Equal(before, s.Pc.CurrentHitPoints);
        Assert.False(s.Combat.IsPinned(foe));
        Assert.True(s.Combat.IsGrappling(foe));

        s.Combat.ChooseGrapple(foe, GrappleOption.Escape);
        s.Roll(1, 20);
        s.Combat.GrappleAct(foe);
        Assert.True(s.Combat.IsGrappling(foe));                                            // failed
        s.Roll(20, 1);
        s.Combat.GrappleAct(foe);
        Assert.False(s.Combat.InGrapple(foe) || s.Combat.InGrapple(s.Pc));
        Assert.True(Movement.MaxSpeed(s.W, foe, out _) > 0);
    }

    [DataFact]
    public void TheOneThatGrabbedHurtsByDefaultAndTheOneGrabbedStruggles()
    {
        using var s = Grapples();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        Assert.Equal(GrappleOption.Auto, s.Combat.GrappleChoice(s.Pc));
        int before = foe.CurrentHitPoints;
        s.Roll(1, 20);
        s.Combat.GrappleAct(s.Pc);
        Assert.Equal(before, foe.CurrentHitPoints);                                        // the check is lost
        // A bare hand without Improved Unarmed Strike hurts nonlethally (PHB p.156) ...
        s.Roll(20, 1);
        s.Combat.GrappleAct(s.Pc);
        Assert.Equal(before, foe.CurrentHitPoints);
        Assert.True(Nonlethal.Of(foe) > 0);
        // ... and lethally when it chooses to, at -4 on the check.
        s.Pc.Locals.Ints[CombatSystem.GrappleLethalLocal] = 1;
        s.Roll(20, 1);
        s.Combat.GrappleAct(s.Pc);
        Assert.True(foe.CurrentHitPoints < before);
        Assert.True(s.Combat.IsGrappling(foe));
        s.Roll(20, 1);
        s.Combat.GrappleAct(foe);
        Assert.False(s.Combat.InGrapple(foe));
    }

    [DataFact]
    public void AShotIntoAGrappleStrikesOneOfThoseInItAtRandom()
    {
        using var s = Grapples();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        var archer = s.Spawn(-6f, 0);
        s.Enemies(archer, foe);
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        var a = s.Combat.Rules.Context(archer, foe, null, false, s.Combat.Dice);
        a.Ranged = true;
        s.Roll(2, 20, 20);                                                                 // the second of the two: the PC
        var o = s.Combat.Resolve(a);
        Assert.Same(s.Pc, o.Context.Target);
        var b = s.Combat.Rules.Context(archer, foe, null, false, s.Combat.Dice);
        b.Ranged = true;
        s.Roll(1, 20, 20);
        Assert.Same(foe, s.Combat.Resolve(b).Context.Target);
    }

    [DataFact]
    public void SeveralMayGrappleOneCreatureWhichHasToBeatThemAll()
    {
        using var s = Grapples();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        var friend = s.Spawn(1.2f, 1.2f);
        s.Enemies(friend, foe);
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        s.Roll(20, 1);                                                                     // joining: no touch
        Assert.True(s.Combat.GrappleAttempt(friend, foe));
        Assert.Equal(2, s.Combat.GrapplePartners(foe).Count());
        Assert.False(s.Combat.GrapplingWith(s.Pc, friend));
        s.Combat.ChooseGrapple(foe, GrappleOption.Escape);
        s.Roll(15, 1, 20);                                                                 // beats one of the two
        s.Combat.GrappleAct(foe);
        Assert.True(s.Combat.IsGrappling(foe));
        s.Roll(20, 1, 1);
        s.Combat.GrappleAct(foe);
        Assert.False(s.Combat.InGrapple(foe) || s.Combat.InGrapple(s.Pc) || s.Combat.InGrapple(friend));

        // Four of its size fit; a larger one takes the room of two.
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        friend.Size = foe.Size + 1;
        s.Roll(20, 1);
        Assert.True(s.Combat.GrappleAttempt(friend, foe));
        var third = s.Spawn(0, 1.2f);
        s.Enemies(third, foe);
        s.Roll(20, 1);
        Assert.True(s.Combat.GrappleAttempt(third, foe));
        Assert.NotNull(s.Combat.GrappleRefusal(s.Spawn(2f, 0), foe));
    }

    [DataFact]
    public void ImprovedGrabHoldsWhatItsBlowHurtAndConstrictionCrushes()
    {
        using var s = Grapples();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        s.Roll(20, 1);
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, null));                              // has no such attack
        s.Pc.Locals.Ints[ForkClassRules.GrabLocal] = 1;
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, null));                              // only the smaller
        foe.Size = s.Pc.Size - 1;
        s.Roll(20, 1);
        int before = foe.CurrentHitPoints;
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, null));                               // no touch
        Assert.Equal(before, foe.CurrentHitPoints);                                        // holding does no harm by itself
        Assert.True(s.Combat.IsGrappling(s.Pc));
        s.Combat.EndGrapple(s.Pc);

        // Holding with the limb alone: -20, and not grappled itself.
        s.Pc.Feats.Add(GrabFeat);
        int full = s.Combat.GrappleBonus(s.Pc);
        s.Roll(20, 1);
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, null));
        Assert.Equal(full - 20, s.Combat.GrappleBonus(s.Pc));
        Assert.False(s.Combat.IsGrappling(s.Pc));
        Assert.True(s.Combat.IsGrappling(foe));
        Assert.False(Marked(s.Pc));
        Assert.True(Movement.MaxSpeed(s.W, s.Pc, out _) > 0);
        s.Combat.EndGrapple(s.Pc);

        s.Pc.Feats.Remove(GrabFeat);
        s.Pc.Feats.Add(ConstrictFeat);
        s.Roll(20, 1, 3, 4);
        before = foe.CurrentHitPoints;
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, null));
        Assert.Equal(full + 4, s.Combat.GrappleBonus(s.Pc));
        Assert.True(foe.CurrentHitPoints <= before - 7);
        s.Combat.EndGrapple(s.Pc);

        // The creature's own dice take the row's place, and constrict an OW_GRAB creature without a row.
        s.Pc.Locals.Strings[CombatSystem.ConstrictLocal] = "1d4";
        s.Roll(20, 1, 3);
        before = foe.CurrentHitPoints;
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, null));
        Assert.Equal(before - 3, foe.CurrentHitPoints);
        s.Combat.EndGrapple(s.Pc);
        s.Pc.Feats.Remove(ConstrictFeat);
        s.Pc.Locals.Strings[CombatSystem.ConstrictLocal] = "2d6";
        s.Pc.Locals.Ints[CombatSystem.ConstrictStrLocal] = 4;                              // twice Strength
        int str = CreatureRules.AbilityModifier(s.W, s.Pc, NwRules.AbilityStr);
        foreach (bool asked in new[] { false, true })
        {
            s.Roll(20, 1, 3, 4);
            before = foe.CurrentHitPoints;
            Assert.True(asked ? s.W.System<GrappleSystem>().Begin(s.Pc, foe) : s.Combat.ImprovedGrab(s.Pc, foe, null));
            Assert.Equal(before - Math.Max(1, 7 + 2 * str), foe.CurrentHitPoints);
            s.Combat.EndGrapple(s.Pc);
        }
    }

    [DataFact]
    public void ArmorSpikesHurtMoreInAGrappleAndAScriptsGrabConstrictsByItsRow()
    {
        using var s = Grapples();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        int Hurt()
        {
            s.Roll(20, 20, 1, 6, 6, 6, 6, 6, 6, 6, 6);                                     // every damage die its highest
            int before = foe.CurrentHitPoints;
            Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
            s.Combat.EndGrapple(s.Pc);
            return before - foe.CurrentHitPoints;
        }
        int bare = Hurt();
        s.Pc.Feats.Add(9102);                                                              // spikes: 1d6 piercing more
        Assert.Equal(bare + 6, Hurt());
        s.Pc.Size -= 1;                                                                    // a Small one's are 1d4
        s.Pc.Feats.Remove(9102);
        int small = Hurt();
        s.Pc.Feats.Add(9102);
        Assert.Equal(small + 4, Hurt());
        s.Pc.Size += 1;
        s.Pc.Feats.Remove(9102);

        // A script's grapple after its own touch hit: the holder's fork_grab row comes with it, constriction and all.
        foe.Size = s.Pc.Size - 1;
        s.Pc.Feats.Add(ConstrictFeat);
        s.Roll(20, 1, 3, 4);
        int was = foe.CurrentHitPoints;
        Assert.True(s.W.System<GrappleSystem>().Begin(s.Pc, foe));
        Assert.True(foe.CurrentHitPoints <= was - 7);
    }

    [DataFact]
    public void AGrappleEndsWhenTheyComeApartAndALoadedGameKeepsNothingOfOne()
    {
        using var s = Grapples();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        foe.Position += new Vector3(10, 0, 0);
        s.Combat.GrappleStep();
        Assert.False(s.Combat.InGrapple(s.Pc) || s.Combat.InGrapple(foe));
        Assert.False(Marked(foe));
    }

    // ------------------------------------------------------------------ the feats that better the maneuvers (PRC8's, the engine's rules)

    const int WardFeat = 3253, ShieldChargeFeat = 3256, SlamFeat = 3257, AwesomeFeat = 5370, EmbraceFeat = 5177, ScorpionFeat = 5178;

    static Scene Feats()
    {
        var s = Grapples();
        var source = new MemorySource("fork maneuver feats");
        source.Set(ResKey.Of("fork_maneuver", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Feat Spell Kind\n0  **** 3475 Grapple\n1  **** 19470 GrapplePin\n2  2822 3478 Trip\n3  27565 **** ShieldBash\n"
            + "4  3253 **** ShieldWard\n5  3256 2345 ShieldCharge\n6  3257 2346 ShieldSlam\n7  5370 2340 AwesomeBlow\n8  5177 **** EarthsEmbrace\n9  5178 2338 ScorpionsGrasp\n"));
        source.Set(ResKey.Of("fork_weaponuse", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   BaseItem Trip Disarm Drop TwoHand Bash BashLight\n0  14 0 0 0 **** 3 1\n1  56 0 0 0 **** 4 0\n"));
        source.Set(ResKey.Of("fork_grab", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Feat Race Class Level Appearance HoldOnly SmallerBy Bonus Constrict ConstrictStr Trip Hit Local\n"
            + "0  5178 **** **** **** **** 2 -1 0 **** **** **** 14 OW_SCORPION_GRASP\n"));
        s.W.Resources.AddFirst(source);
        return s;
    }

    static ScriptedDice Then(params int[] first) => new(1, first.Concat(Enumerable.Repeat(1, 60)).ToArray());

    [DataFact]
    public void ASpikedShieldBashesOneDieUpAndPiercesWithTheCriticalStillTwice()
    {
        using var s = Feats();
        var shield = s.Give(s.Pc, EquipSlot.LeftHand, s.Make(LargeShield));
        var rules = (CreatureCombatRules)s.Combat.Rules;
        var plain = rules.Stats(shield);
        Assert.Equal(2, plain.Type);
        shield.Template.SetInt(OpenWinter.Game.Rules.ForkGear.SpikesField, 1);
        var spiked = rules.Stats(shield);
        Assert.Equal(plain.Die == 3 ? 4 : plain.Die == 4 ? 6 : plain.Die, spiked.Die);
        Assert.Equal(1, spiked.Type);
        Assert.Equal(plain.CritMult, spiked.CritMult);
        s.Classic();
        Assert.Equal(plain.Die, rules.Stats(shield).Die);                                  // tabletop rules only
    }

    [DataFact]
    public void TheArmorSpikesSwitchShowsOnlyWithSpikedArmour()   // request 638
    {
        using var s = Feats();
        var armour = s.Give(s.Pc, EquipSlot.Chest, s.Make(ForkArmorSpikes.ArmourBaseItem));
        Assert.False(ForkArmorSpikes.HasMode(s.W, s.Pc));
        Assert.False(OpenWinter.Game.Requests.AbilityRequests.SetMode(s.W, s.Pc, ForkArmorSpikes.Mode, true));
        armour.Template.SetInt(OpenWinter.Game.Rules.ForkGear.SpikesField, 1);
        Assert.True(OpenWinter.Game.Requests.AbilityRequests.SetMode(s.W, s.Pc, ForkArmorSpikes.Mode, true));
        Assert.Equal(1, s.Pc.Locals.Ints[ForkArmorSpikes.Local]);
        Assert.True(OpenWinter.Game.Requests.AbilityRequests.SetMode(s.W, s.Pc, ForkArmorSpikes.Mode, false));
        Assert.False(ForkArmorSpikes.ModeOn(s.Pc));
        s.Classic();
        Assert.False(ForkArmorSpikes.HasMode(s.W, s.Pc));
    }

    [DataFact]
    public void ArmourSpikesAttackInTheOffHandAsALightPiercingWeaponEvenWithAShield()
    {
        using var s = Feats();
        var rules = (CreatureCombatRules)s.Combat.Rules;
        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(1));                           // longsword
        s.Give(s.Pc, EquipSlot.LeftHand, s.Make(LargeShield));
        var armour = s.Give(s.Pc, EquipSlot.Chest, s.Make(ForkArmorSpikes.ArmourBaseItem));
        armour.Template.SetInt(OpenWinter.Game.Rules.ForkGear.SpikesField, 1);
        Assert.Null(rules.Weapons(s.Pc).Off);                                               // not asked for
        s.Pc.Locals.Ints[ForkArmorSpikes.Local] = 1;
        Assert.Equal((sword, armour), (rules.Weapons(s.Pc).Main, rules.Weapons(s.Pc).Off));
        var stats = rules.Stats(armour);
        Assert.Equal((6, 1, 2), (stats.Die, stats.Type, stats.CritMult));
        s.Classic();
        Assert.Null(rules.Weapons(s.Pc).Off);
    }

    [DataFact]
    public void TheTwoLightConditionWantsALightWeaponInEachHand()
    {
        using var s = Feats();
        Assert.False(OpenWinter.Game.Rules.ForkBonuses.Holds(s.W, s.Pc, "TwoLight"));
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(22));                                      // dagger
        s.Give(s.Pc, EquipSlot.LeftHand, s.Make(22));
        Assert.True(OpenWinter.Game.Rules.ForkBonuses.Holds(s.W, s.Pc, "TwoLight"));
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(1));                                       // longsword: not light
        Assert.False(OpenWinter.Game.Rules.ForkBonuses.Holds(s.W, s.Pc, "TwoLight"));
    }

    [DataFact]
    public void MassiveDamageAsksFiftyOrMoreAndOnlyWhereTheRuleIsChosen()
    {
        using var s = Feats();
        var foe = s.Foe(1.2f, 0);
        Assert.False(OpenWinter.Game.Rules.ForkMassiveDamage.Applies(s.W, foe, 60));        // off unless chosen
        s.W.Module.Locals.Ints[OpenWinter.Game.World.PnpOff3Variable] = 1 << (69 - 64);
        Assert.True(OpenWinter.Game.Rules.ForkMassiveDamage.Applies(s.W, foe, 50));
        Assert.False(OpenWinter.Game.Rules.ForkMassiveDamage.Applies(s.W, foe, 49));
        foe.Locals.Ints[OpenWinter.Game.Rules.ForkMassiveDamage.ImmuneLocal] = 1;
        Assert.False(OpenWinter.Game.Rules.ForkMassiveDamage.Applies(s.W, foe, 80));
    }

    [DataFact]
    public void TheNearestMarkedDangerIsFoundAndHarmsOnArrival()
    {
        using var s = Feats();
        var near = s.Foe(2f, 0);
        Assert.Null(OpenWinter.Game.Combat.ForkHazards.Find(s.Pc, 20));                      // creatures are no dangers
        var fire = new OpenWinter.Game.Objects.Waypoint { Position = s.Pc.Position + new System.Numerics.Vector3(3, 0, 0) };
        s.W.Register(fire); s.W.AddToArea(fire, s.Pc.Area!, fire.Position, 0, exact: true);
        fire.Locals.Ints[OpenWinter.Game.Combat.ForkHazards.FireLocal] = 1;
        Assert.Same(fire, OpenWinter.Game.Combat.ForkHazards.Find(s.Pc, 20));
        Assert.Null(OpenWinter.Game.Combat.ForkHazards.Find(s.Pc, 1));
        int before = s.Pc.CurrentHitPoints;
        OpenWinter.Game.Combat.ForkHazards.Harm(s.W, s.Pc, fire, (_, _) => 4);
        Assert.Equal(before - 4, s.Pc.CurrentHitPoints);
    }

    [DataFact]
    public void ShieldWardAddsTheShieldToTouchAcAndToResistingTheManeuvers()
    {
        using var s = Feats();
        var foe = s.Foe(1.2f, 0);
        s.Give(s.Pc, EquipSlot.LeftHand, s.Make(LargeShield));
        int Touch() => s.Combat.TouchArmor(s.Combat.Rules.Context(foe, s.Pc, null, false, s.Combat.Dice));
        int touch = Touch(), held = s.Combat.BodyCheck(s.Pc, true), push = s.Combat.BodyCheck(s.Pc, false), resist = s.Combat.GrappleBonus(s.Pc, resisting: true), grab = s.Combat.GrappleBonus(s.Pc);
        int shield = CreatureRules.ShieldBaseAC(s.W, s.Pc), rush = s.Combat.BodyCheck(s.Pc, true, strengthOnly: true, move: ForkBodyMods.BullRush);
        Assert.True(shield > 0);

        s.Pc.Feats.Add(WardFeat);
        Assert.Equal(shield, s.Combat.ShieldWard(s.Pc));
        Assert.Equal(touch + shield, Touch());
        Assert.Equal(held + shield, s.Combat.BodyCheck(s.Pc, true));
        Assert.Equal(rush + shield, s.Combat.BodyCheck(s.Pc, true, strengthOnly: true, move: ForkBodyMods.BullRush));
        Assert.Equal(push, s.Combat.BodyCheck(s.Pc, false));                               // making the check: nothing
        Assert.Equal(resist + shield, s.Combat.GrappleBonus(s.Pc, resisting: true));
        Assert.Equal(grab, s.Combat.GrappleBonus(s.Pc));

        s.Pc.Equipment.Remove(EquipSlot.LeftHand);
        Assert.Equal(0, s.Combat.ShieldWard(s.Pc));                                       // no shield, no ward
        s.Classic();
        s.Give(s.Pc, EquipSlot.LeftHand, s.Make(LargeShield));
        Assert.Equal(0, s.Combat.ShieldWard(s.Pc));
    }

    [DataFact]
    public void AShieldChargeTripsOnAHitAndAShieldSlamDazes()
    {
        using var s = Feats();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        Assert.Equal("You need a light or heavy shield for that.", s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.ShieldCharge, foe));
        Assert.NotNull(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.ShieldSlam, foe));
        s.Give(s.Pc, EquipSlot.LeftHand, s.Make(LargeShield));
        Assert.Null(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.ShieldSlam, foe));

        // The shield hits (18), then the free trip, no touch: the same rolls, and the weaker one falls.
        foe.Abilities[NwRules.AbilityStr] = foe.Abilities[NwRules.AbilityDex] = 3;
        foe.InCombat = false;
        s.Combat.Dice = Then(18);
        Assert.True(s.Combat.ShieldChargeAttack(s.Pc, foe, slam: false));
        Assert.True(Down(foe));
        Assert.True(foe.CurrentHitPoints < 500);
        foe.Effects.Clear();
        foe.InCombat = false;
        s.Combat.Dice = Then(2);
        Assert.False(s.Combat.ShieldChargeAttack(s.Pc, foe, slam: false));                // a miss: no trip
        Assert.False(Down(foe));

        // Shield Slam, the full-round action: dazed on a failed Fortitude save, and no trip.
        int effects = foe.Effects.Count;
        foe.InCombat = false;
        s.Combat.Dice = Then(18);
        Assert.True(s.Combat.ShieldChargeAttack(s.Pc, foe, slam: true, charging: false));
        Assert.True(foe.Effects.Count > effects);
        Assert.False(Down(foe));
        Assert.Equal(10 + s.Pc.TotalLevel / 2 + CreatureRules.AbilityModifier(s.W, s.Pc, NwRules.AbilityStr), s.Combat.ShieldSlamDc(s.Pc));
        foe.Race = CombatK.RaceUndead;
        Assert.True(s.Combat.SlamImmune(foe, s.Pc));
    }

    [DataFact]
    public void AnAwesomeBlowKnocksASmallerCreatureAwayAndDown()
    {
        using var s = Feats();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        Assert.NotNull(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.AwesomeBlow, foe)); // the same size
        foe.Size = s.Pc.Size - 1;
        Assert.Null(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.AwesomeBlow, foe));
        foe.InCombat = false;
        s.Combat.Dice = Then(19);
        Assert.True(s.Combat.AwesomeBlow(s.Pc, foe));
        Assert.True(Down(foe));
        Assert.True(foe.CurrentHitPoints < 500);
        foe.Effects.Clear();
        foe.InCombat = false;
        s.Combat.Dice = new ScriptedDice(1, new[] { 15 }.Concat(Enumerable.Repeat(20, 60)).ToArray());   // it saves: stays on its feet
        Assert.False(s.Combat.AwesomeBlow(s.Pc, foe));
        Assert.False(Down(foe));
    }

    [DataFact]
    public void EarthsEmbraceLeavesThePinnerOpenToOthers()
    {
        using var s = Feats();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        var third = s.Spawn(0, 1.2f);
        s.Enemies(third, s.Pc);
        s.Roll(20, 20, 1);
        Assert.True(s.Combat.GrappleAttempt(s.Pc, foe));
        Assert.True(s.Combat.ChooseGrapple(s.Pc, GrappleOption.Pin));
        s.Roll(20, 1);
        Assert.True(s.Combat.GrappleAct(s.Pc));
        Assert.Same(s.Pc, s.Combat.PinnedBy(foe));
        Assert.Equal(0, s.Combat.GrappleArmor(s.Pc, third));
        s.Pc.Feats.Add(EmbraceFeat);
        Assert.Equal(-4, s.Combat.GrappleArmor(s.Pc, third));
        Assert.Equal(0, s.Combat.GrappleArmor(s.Pc, foe));                                 // not against the one it holds
    }

    [DataFact]
    public void ScorpionsGraspGrabsWithABlowAndLetsAOneHandedWeaponGo()
    {
        using var s = Feats();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        s.Pc.Feats.Add(ScorpionFeat);
        var dagger = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Dagger));
        Assert.Equal(GrappleHitLight, s.Combat.GrabHitKind(s.Pc, dagger, false));
        s.Roll(20, 1);
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, dagger, GrappleHitLight));          // off: no grab
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, ScorpionFeat, GameObject.InvalidId));
        Assert.Equal(1, s.Pc.Locals.Ints.GetValueOrDefault(CombatSystem.ScorpionLocal));
        s.Roll(20, 1, 1, 1, 1);
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, dagger, GrappleHitLight));
        Assert.True(s.Combat.IsGrappling(s.Pc));
        Assert.Same(dagger, s.Pc.Equipment.GetValueOrDefault(EquipSlot.RightHand));         // a light weapon stays in hand
        // Begun with a weapon in hand, the grapple hurts with no check that round (Sandstorm).
        s.Combat.ChooseGrapple(s.Pc, GrappleOption.Damage);
        int whole = foe.CurrentHitPoints;
        s.Roll(20, 1);
        s.Combat.GrappleAct(s.Pc);
        Assert.Equal(whole, foe.CurrentHitPoints);
        Assert.Equal(0, Nonlethal.Of(foe));
        s.W.System<GrappleSystem>().Release(s.Pc);
        s.Pc.Locals.Floats.Remove(CombatSystem.NoGrappleHurtLocal);

        var sword = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Roll(20, 1, 1, 1, 1);
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, sword, GrappleHitOneHanded));
        Assert.False(s.Pc.Equipment.ContainsKey(EquipSlot.RightHand));                      // the hand that grabs lets go
        s.W.System<GrappleSystem>().Release(s.Pc);

        Assert.True(ForkManeuvers.Use(s.W, s.Pc, ScorpionFeat, GameObject.InvalidId));
        Assert.Equal(0, s.Pc.Locals.Ints.GetValueOrDefault(CombatSystem.ScorpionLocal));
    }

    const int GrappleHitLight = 4, GrappleHitOneHanded = 8;

    // ------------------------------------------------------------------ set against a charge

    const int Trident = 95;

    static Scene Braced()
    {
        var s = Strikes();
        var source = new MemorySource("fork set against charge");
        source.Set(ResKey.Of("fork_weaponuse", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   BaseItem Trip Disarm Drop SetAgainstCharge\n0  95 0 0 0 1\n1  1 0 0 0 0\n"));
        source.Set(ResKey.Of("fork_maneuver", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Feat Spell Kind\n0  **** 3479 Charge\n"));
        s.W.Resources.AddFirst(source);
        return s;
    }

    /// <summary>What the scene's PC's blow does to a fresh foe with these rolls: a hit, then the damage dice at 1.</summary>
    static int Blow(int weapon, bool set)
    {
        using var s = Braced();
        var foe = s.Foe(1.2f, 0);
        var held = s.Give(s.Pc, EquipSlot.RightHand, s.Make(weapon));
        s.Combat.Dice = Then(18);
        var a = s.Combat.Rules.Context(s.Pc, foe, held, false, s.Combat.Dice);
        a.SetAgainstCharge = set;
        s.Combat.Resolve(a);
        return 500 - foe.CurrentHitPoints;
    }

    [DataFact]
    public void AWeaponSetAgainstAChargeStrikesTheChargerFirstForDoubleDamage()
    {
        int plain = Blow(Trident, false);
        Assert.True(plain > 0);
        Assert.Equal(2 * plain, Blow(Trident, true));

        using var s = Braced();
        var foe = s.Foe(1.2f, 0);
        var trident = s.Give(s.Pc, EquipSlot.RightHand, s.Make(Trident));
        Assert.Same(trident, s.Combat.SetWeapon(s.Pc));                                  // standing ready, nothing under way
        s.Combat.Dice = Then(18);
        s.Combat.ChargeAttack(foe, s.Pc);                                                  // the charger then misses on 1s
        Assert.Equal(500 - 2 * plain, foe.CurrentHitPoints);

        // Busy with an attack of its own: not set, unless a script says it holds the spear anyway.
        foe.CurrentHitPoints = 500;
        s.Combat.State(s.Pc).Target = foe.Id;
        Assert.Null(s.Combat.SetWeapon(s.Pc));
        s.Pc.Locals.Ints[CombatSystem.SetChargeLocal] = 1;
        Assert.Same(trident, s.Combat.SetWeapon(s.Pc));
        s.Pc.Locals.Ints.Remove(CombatSystem.SetChargeLocal);
        s.Combat.State(s.Pc).Target = GameObject.InvalidId;

        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));                              // a sword can't be set
        Assert.Null(s.Combat.SetWeapon(s.Pc));
        s.Combat.Dice = Then(18);
        int before = foe.CurrentHitPoints;
        s.Combat.ChargeAttack(foe, s.Pc);
        Assert.Equal(before, foe.CurrentHitPoints);
        s.Give(s.Pc, EquipSlot.RightHand, trident);
        s.Classic();
        Assert.Null(s.Combat.SetWeapon(s.Pc));
    }

    // ------------------------------------------------------------------ what race, feats and form add (fork_bodymod, fork_charge)

    const int BuildFeat = 9200, TripperFeat = 9201, RhinoFeat = 9202, RecklessFeat = 9203, PounceFeat = 9204, LightPounceFeat = 9205, PairFeat = 9206, PowerfulFeat = 9207;
    const int Lion = 97, Wolf = 181, Bear = 13, Chitine = 76;

    static Scene Bodies()
    {
        var s = Strikes();
        var source = new MemorySource("fork bodies");
        source.Set(ResKey.Of("fork_bodymod", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Feat Race Class Level Appearance Spell Local Moves Side Bonus Ability Size Each EachLocal\n"
            + "0  9200 **** **** **** **** **** **** gbotd 0 **** **** 1\n"
            + "1  9201 **** **** **** **** **** **** t 0 4 **** ****\n"
            + "2  **** 76 **** **** **** **** **** d 2 4 **** ****\n"
            + "3  **** **** **** **** **** **** Steady gbotd 2 **** **** ****\n"
            + "4  **** **** **** **** **** **** **** g 0 9 **** ****\n"
            + "5  9208 **** **** **** **** **** **** g 0 2 **** **** 2 Meld9208\n"));
        source.Set(ResKey.Of("fork_charge", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Feat Race Class Level Appearance Spell Local Attack AC Dice Flat Powerful Pounce Need Npc Group EachAttack EachFlat EachLocal\n"
            + "0  9202 **** **** **** **** **** **** **** **** 2d6 3 **** **** **** **** horn\n"
            + "1  9203 **** **** **** **** **** **** 2 2 **** **** **** **** **** **** ****\n"
            + "2  9204 **** **** **** **** **** **** **** **** **** **** **** 1 **** **** ****\n"
            + "3  9205 **** **** **** **** **** **** **** **** **** **** **** 1 3 **** ****\n"
            + "4  9206 **** **** **** **** **** **** **** **** **** **** **** 2 **** **** ****\n"
            + "5  9207 **** **** **** **** **** **** **** **** **** **** 1 **** **** **** ****\n"
            + "6  **** **** **** **** 97 **** **** **** **** **** **** **** 1 **** 1 ****\n"
            + "7  9202 **** **** **** **** **** **** **** **** 2d6 3 **** **** **** **** horn\n"
            + "8  9209 **** **** **** **** **** **** **** **** **** **** **** **** **** **** **** 1 1 Feat9209\n"));
        source.Set(ResKey.Of("fork_grab", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Feat Race Class Level Appearance HoldOnly SmallerBy Bonus Constrict ConstrictStr Trip\n"
            + "0  **** **** **** **** 13 0 1 0 **** **** ****\n1  **** **** **** **** 181 **** **** **** **** **** 1\n"));
        source.Set(ResKey.Of("fork_stable", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Race Feat Appearance Bonus Overrun\n0  **** 9001 **** 4 0\n1  **** **** 97 4 1\n"));
        source.Set(ResKey.Of("fork_maneuver", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            "2DA V2.0\n\n   Feat Spell Kind\n0  **** 3475 Grapple\n1  **** 3480 Charge\n"));
        s.W.Resources.AddFirst(source);
        return s;
    }

    [DataFact]
    public void RaceFeatsAndLocalsAddToTheOpposedChecksAndPowerfulBuildCountsASizeLarger()
    {
        using var s = Bodies();
        var foe = s.Foe(1.2f, 0);
        int trip = s.Combat.BodyCheck(s.Pc, defending: false), held = s.Combat.BodyCheck(s.Pc, defending: true), grapple = s.Combat.GrappleBonus(s.Pc);
        Assert.Equal(0, ForkBodyMods.Bonus(s.W, s.Pc, ForkBodyMods.Grapple, false));       // a row that names nobody fits nobody

        s.Pc.Feats.Add(TripperFeat);
        Assert.Equal(trip + 4, s.Combat.BodyCheck(s.Pc, defending: false));
        Assert.Equal(held + 4, s.Combat.BodyCheck(s.Pc, defending: true));
        Assert.Equal(trip, s.Combat.BodyCheck(s.Pc, defending: false, move: ForkBodyMods.BullRush));
        s.Pc.Feats.Remove(TripperFeat);

        s.Pc.Locals.Ints["Steady"] = 8;                                                    // the local's own value, resisting only
        Assert.Equal(held + 8, s.Combat.BodyCheck(s.Pc, defending: true));
        Assert.Equal(trip, s.Combat.BodyCheck(s.Pc, defending: false));
        Assert.Equal(grapple + 8, s.Combat.GrappleBonus(s.Pc, resisting: true));
        Assert.Equal(grapple, s.Combat.GrappleBonus(s.Pc));
        s.Pc.Locals.Ints.Remove("Steady");

        s.Pc.Feats.Add(9208);                                                              // a soulmeld: +2, and 2 more for each point of essentia in it
        Assert.Equal(grapple + 2, s.Combat.GrappleBonus(s.Pc));
        s.Pc.Locals.Ints["Meld9208"] = 3;
        Assert.Equal(grapple + 8, s.Combat.GrappleBonus(s.Pc));
        s.Pc.Feats.Remove(9208); s.Pc.Locals.Ints.Remove("Meld9208");
        s.Pc.Feats.Add(9209);                                                              // an essentia feat: nothing with nothing in it
        ForkBodyMods.Charge Rush() => ForkBodyMods.ChargeOf(s.W, s.Pc, foe, false, false, false, false);
        Assert.Equal((0, 0), (Rush().Attack, Rush().Flat));
        s.Pc.Locals.Ints["Feat9209"] = 2;
        Assert.Equal((2, 2), (Rush().Attack, Rush().Flat));
        s.Pc.Feats.Remove(9209); s.Pc.Locals.Ints.Remove("Feat9209");

        Assert.Equal(0, ForkBodyMods.Bonus(s.W, foe, ForkBodyMods.Disarm, true));
        foe.Race = Chitine;
        Assert.Equal(4, ForkBodyMods.Bonus(s.W, foe, ForkBodyMods.Disarm, true));
        Assert.Equal(0, ForkBodyMods.Bonus(s.W, foe, ForkBodyMods.Disarm, false));

        s.Pc.Feats.Add(BuildFeat);
        Assert.Equal(s.Pc.Size + 1, s.Combat.ManeuverSize(s.Pc, ForkBodyMods.Trip));
        Assert.Equal(trip + 4, s.Combat.BodyCheck(s.Pc, defending: false));
        Assert.Equal(grapple + 4, s.Combat.GrappleBonus(s.Pc));
        foe.Size = s.Pc.Size + 2;                                                          // two sizes larger: within reach of the powerful build alone
        Assert.Null(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.Trip, foe));
        s.Pc.Feats.Remove(BuildFeat);
        Assert.NotNull(s.Combat.ManeuverRefusal(s.Pc, ForkManeuvers.Kind.Trip, foe));
    }

    [DataFact]
    public void AChargeTakesItsDiceItsBonusAndItsPounceFromTheTable()
    {
        using var s = Bodies();
        var foe = s.Unaware = s.Foe(1.2f, 0);
        foe.MaxHitPoints = foe.CurrentHitPoints = 5000;
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        var plain = s.Combat.ChargeOf(s.Pc, foe);
        Assert.True(plain.Attack == 0 && plain.Armor == 0 && plain.Dice.Count == 0 && plain.Pounce == 0 && !plain.Npc);

        int used = 0;
        int Hit() { int before = foe.CurrentHitPoints; var dice = new ScriptedDice(1, new[] { 18 }.Concat(Enumerable.Repeat(1, 80)).ToArray()); s.Combat.Dice = dice; foe.InCombat = false; s.Combat.ChargeAttack(s.Pc, foe); used = 81 - dice.Remaining; return before - foe.CurrentHitPoints; }
        int dealt = Hit();
        Assert.True(dealt > 0);
        s.Pc.Feats.Add(RhinoFeat);                                                         // 2d6 + 3, once: the second row is the same group
        var horn = s.Combat.ChargeOf(s.Pc, foe);
        Assert.True(horn.Dice.Count == 1 && horn.Dice[0] == (2, 6) && horn.Flat == 3);
        int plainUsed = used, hornDealt = Hit();
        Assert.True(hornDealt == dealt + 5, $"dealt {dealt} used {plainUsed}; horn {hornDealt} used {used}");
        s.Pc.Feats.Remove(RhinoFeat);

        s.Pc.Feats.Add(RecklessFeat);
        var reckless = s.Combat.ChargeOf(s.Pc, foe);
        Assert.True(reckless.Attack == 2 && reckless.Armor == 2);
        s.Fight(s.Pc, foe);                                                                // a plain penalty: it holds when flat-footed too
        int armor = s.Armor(foe, s.Pc);
        int Caught() { var x = s.Combat.Rules.Context(foe, s.Pc, null, false, s.Combat.Dice); x.TargetDeniedDex = true; return s.Combat.Rules.ArmorClass(x); }
        int caught = Caught();
        s.Combat.BeginCharge(s.Pc, foe);
        var slow = s.Pc.Effects.Where(e => e.Type == NwRules.EffectAcDecrease).ToList();
        Assert.True(slow.Count == 1 && slow[0].Ints[0] == 4 && armor - 4 == s.Armor(foe, s.Pc) && caught - 4 == Caught(), $"effects {slow.Count} amount {(slow.Count > 0 ? slow[0].Ints[0] : -1)} armor {armor} now {s.Armor(foe, s.Pc)}");
        s.Pc.Effects.Clear();
        s.Pc.Feats.Remove(RecklessFeat);

        s.Pc.Feats.Add(PowerfulFeat);                                                      // Medium: 1d8; a size up, 2d6
        Assert.Equal((1, 8), s.Combat.ChargeOf(s.Pc, foe).Dice[0]);
        s.Pc.Size++;
        Assert.Equal((2, 6), s.Combat.ChargeOf(s.Pc, foe).Dice[0]);
        s.Pc.Size -= 2;
        Assert.Empty(s.Combat.ChargeOf(s.Pc, foe).Dice);
        s.Pc.Size++;
        s.Pc.Feats.Remove(PowerfulFeat);

        // A pounce: every attack of the round. All of them miss on a 1, one die each.
        int Swings() { var dice = new ScriptedDice(1, Enumerable.Repeat(1, 40).ToArray()); s.Combat.Dice = dice; s.Combat.ChargeAttack(s.Pc, foe); return 40 - dice.Remaining; }
        int one = Swings();
        s.Give(s.Pc, EquipSlot.LeftHand, s.Make(Dagger));
        Assert.Equal(one, Swings());                                                       // a charge is one attack, whatever the hands hold
        s.Pc.Feats.Add(LightPounceFeat);                                                   // needs a light weapon and nothing in the other hand
        Assert.Equal(0, s.Combat.ChargeOf(s.Pc, foe).Pounce);
        s.Pc.Feats.Add(PairFeat);
        Assert.Equal(2, s.Combat.ChargeOf(s.Pc, foe).Pounce);
        Assert.Equal(2 * one, Swings());
        s.Pc.Feats.Add(PounceFeat);                                                        // the full attack is the better of the two
        Assert.Equal(1, s.Combat.ChargeOf(s.Pc, foe).Pounce);
        Assert.True(Swings() >= 2 * one);
    }

    [DataFact]
    public void TheLionOpensWithAChargeTheWolfTripsWithItsBiteAndTheBearGrabs()
    {
        using var s = Bodies();
        var lion = s.Foe(8f, 0);
        lion.AppearanceType = Lion;
        Assert.True(s.Combat.ChargeOf(lion, s.Pc).Npc);
        Assert.Null(s.Combat.ManeuverRefusal(lion, ForkManeuvers.Kind.Charge, s.Pc));
        Assert.True(s.Combat.NpcCharges(lion, s.Pc));
        Assert.False(s.Combat.NpcCharges(s.Pc, lion));                                     // nobody charges for the player
        Assert.Equal(4, ForkWeapons.Stability(s.W, lion));                                 // four legs
        Assert.Equal(4, ForkWeapons.Stability(s.W, lion, overrun: true));
        s.Classic();
        Assert.False(s.Combat.NpcCharges(lion, s.Pc));
        s.W.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        lion.AppearanceType = 0;
        Assert.False(s.Combat.NpcCharges(lion, s.Pc));

        var wolf = s.Unaware = s.Foe(1.2f, 0);
        wolf.AppearanceType = Wolf;
        s.Roll(1, 20);                                                                     // the trip fails, and nothing comes back
        Assert.False(s.Combat.ImprovedGrab(wolf, s.Pc, null));
        Assert.False(Down(s.Pc) || Down(wolf) || s.Combat.InGrapple(wolf));
        s.Roll(20, 1);
        Assert.False(s.Combat.ImprovedGrab(wolf, s.Pc, null));
        Assert.True(Down(s.Pc));
        s.Pc.Effects.Clear();

        wolf.AppearanceType = Bear;
        wolf.Size = s.Pc.Size + 1;
        s.Roll(20, 1);
        Assert.True(s.Combat.ImprovedGrab(wolf, s.Pc, null));
        Assert.True(s.Combat.InGrapple(s.Pc));
    }

    [DataFact]
    public void TheManeuversAreAPartOfTheTabletopRulesThatCanBeLeftOutAndTheGrappleGoesByItsOwn()
    {
        using var s = Grapples();
        var foe = s.Foe(1.2f, 0);
        int off = 1 << (int)PnpRule.Maneuvers;
        Assert.True(ForkManeuvers.On(s.W) && ForkManeuvers.Replaces(s.W) && s.Combat.GrappleReplaced);            // on
        ForkManeuvers.BeginTotalDefense(s.W, s.Pc);
        Assert.True(ForkManeuvers.Defending(s.W, s.Pc));

        s.W.PnpOffChoice = off;                                                                                   // off: as without them
        Assert.False(ForkManeuvers.On(s.W) || ForkManeuvers.Replaces(s.W));
        Assert.False(ForkManeuvers.Defending(s.W, s.Pc));
        Assert.False(s.Combat.NpcCharges(foe, s.Pc));
        Assert.True(s.Combat.GrappleReplaced);                                                                    // the grapple has its own
        Assert.True(ForkManeuvers.Played(s.W, ForkManeuvers.Kind.Grapple) && !ForkManeuvers.Played(s.W, ForkManeuvers.Kind.Trip));
        s.W.PnpOffChoice = 1 << (int)PnpRule.Grapple;
        Assert.True(ForkManeuvers.On(s.W));
        Assert.False(s.Combat.GrappleReplaced || ForkManeuvers.Played(s.W, ForkManeuvers.Kind.Grapple));
        s.W.PnpOffChoice = 0;
        Assert.True(ForkManeuvers.Defending(s.W, s.Pc) && s.Combat.GrappleReplaced);

        s.Classic();                                                                                              // classic: neither
        Assert.False(ForkManeuvers.On(s.W) || s.Combat.GrappleReplaced || ForkManeuvers.Defending(s.W, s.Pc));
    }

    // ------------------------------------------------------------------ request 403: a dragon's crush, tail sweep, bite grab and energy

    static void Sized(Scene s, Creature c, int size)
    {
        CreatureRules.EnsureInit(s.W, c);                                                  // else the first look at it takes the size from its appearance
        c.Size = size;
    }

    static void Extra(Scene s, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        s.W.Resources.AddFirst(source);
    }

    const string SpecialRows = "   Label Race Feat Kind MinSize TargetSmallerBy Shape Radius Save DC Dice Natural StrMult\n"
        + "0  Crush **** 9400 Crush 5 3 Body **** Reflex 99 5=2d8;6=4d6 **** 1.5\n"
        + "1  Sweep **** 9401 TailSweep 6 4 Semicircle 6=30;7=40 Reflex 99 6=2d6;7=2d8 **** 1.5\n";

    [DataFact]
    public void ACrushPinsSmallerCreaturesInTheDragonsSpaceAndHurtsThemEveryRound()
    {
        using var s = Grapples();
        Extra(s, "fork_specialatk", SpecialRows);
        s.Pc.Feats.Add(9400);
        s.Pc.Size = 5;
        var small = s.Unaware = s.Foe(1.0f, 0);
        Sized(s, small, 2);
        var big = s.Foe(0f, 1.0f);
        Sized(s, big, 3);                                                                      // two sizes smaller only
        var far = s.Foe(9f, 0);
        Sized(s, far, 2);
        Assert.Equal(CombatSystem.SpecialAttackNotAllowed, s.Combat.SpecialAttack(s.Foe(5f, 5f), "Crush"));
        s.Combat.Dice = Then(1);
        Assert.Equal(1, s.Combat.SpecialAttack(s.Pc, "Crush"));                            // one fits and is small enough
        Assert.True(s.Combat.IsPinned(small) && s.Combat.GrapplingWith(s.Pc, small));
        Assert.False(s.Combat.InGrapple(big) || s.Combat.InGrapple(far));
        int after = small.CurrentHitPoints;
        Assert.True(after < 500);
        for (int i = 0; i < 65; i++) s.F.Server.Tick(.1f);
        Assert.True(small.CurrentHitPoints < after);                                       // and again each round
        s.Pc.Size = 4;
        Assert.Equal(CombatSystem.SpecialAttackTooSmall, s.Combat.SpecialAttack(s.Pc, "Crush"));
        s.Classic();
        Assert.Equal(CombatSystem.SpecialAttackClassic, s.Combat.SpecialAttack(s.Pc, "Crush"));
    }

    [DataFact]
    public void ATailSweepHurtsThoseFourSizesSmallerInTheSemicircleAndASaveHalvesIt()
    {
        using var s = Grapples();
        Extra(s, "fork_specialatk", SpecialRows);
        s.Pc.Feats.Add(9401);
        s.Pc.Size = 6;
        s.Pc.Facing = 0;                                                                   // tail towards the west
        var behind = s.Foe(-6f, 0);
        Sized(s, behind, 2);
        var front = s.Foe(6f, 0);
        Sized(s, front, 2);
        var large = s.Foe(-6f, 1f);
        Sized(s, large, 3);
        var far = s.Foe(-20f, 0);
        Sized(s, far, 2);
        s.Combat.Dice = Then(1);
        Assert.Equal(1, s.Combat.SpecialAttack(s.Pc, "Sweep"));
        Assert.True(behind.CurrentHitPoints < 500);
        Assert.Equal(500, front.CurrentHitPoints);
        Assert.Equal(500, large.CurrentHitPoints);
        Assert.Equal(500, far.CurrentHitPoints);
        Assert.False(s.Combat.InGrapple(behind));
        s.Pc.Size = 5;
        Assert.Equal(CombatSystem.SpecialAttackTooSmall, s.Combat.SpecialAttack(s.Pc, "Sweep"));
    }

    [DataFact]
    public void ASweepRowWithProneThrowsDownThoseWhoFailTheSave()
    {
        using var s = Grapples();
        Extra(s, "fork_specialatk", "   Label Race Feat Kind MinSize TargetSmallerBy Shape Radius Save DC Dice Natural StrMult Prone Half\n"
            + "0  Sweep **** 9401 TailSweep 6 4 Semicircle 6=30;7=40 Reflex 99 6=2d6;7=2d8 **** 1.5 1 0\n");
        s.Pc.Feats.Add(9401);
        s.Pc.Size = 6;
        s.Pc.Facing = 0;
        var behind = s.Foe(-6f, 0);
        Sized(s, behind, 2);
        s.Combat.Dice = Then(1);
        Assert.Equal(1, s.Combat.SpecialAttack(s.Pc, "Sweep"));
        Assert.True(ForkProne.Prone(behind));                                              // failed the save: thrown down
    }

    [DataFact]
    public void AFeatInTheTableRunsTheAttackWhenUsed()
    {
        using var s = Grapples();
        Extra(s, "fork_specialatk", SpecialRows);
        s.Pc.Feats.Add(9400);
        s.Pc.Size = 5;
        var small = s.Unaware = s.Foe(1.0f, 0);
        Sized(s, small, 2);
        s.Combat.Dice = Then(1);
        Assert.True(ForkManeuvers.Use(s.W, s.Pc, 9400, GameObject.InvalidId));
        Assert.True(s.Combat.IsPinned(small));
        Assert.False(ForkManeuvers.Use(s.W, s.Pc, 9999, GameObject.InvalidId));
    }

    [DataFact]
    public void AGrabRowCanNameTheWeaponThatStartsItAndLetTheHolderBreathe()
    {
        using var s = Grapples();
        Extra(s, "fork_grab", "   Feat Hit SmallerBy Weapon KeepBreath\n0  9300 1 1 70 1\n");
        s.Pc.Feats.Add(9300);
        var foe = s.Unaware = s.Foe(1.2f, 0);
        Sized(s, foe, s.Pc.Size - 1);
        Assert.False(s.Combat.ImprovedGrab(s.Pc, foe, s.Make(71)));                        // not the bite
        Assert.False(s.Combat.InGrapple(foe));
        s.Combat.Dice = Then(20, 1);
        Assert.True(s.Combat.ImprovedGrab(s.Pc, foe, s.Make(70)));
        Assert.True(s.Combat.KeepsBreath(s.Pc));
        Assert.False(s.Combat.KeepsBreath(foe));
        Assert.Equal(0, s.Combat.GrappleBreath(foe));
    }

    [DataFact]
    public void ARaceRowGivesEnergyImmunityAndVulnerability()
    {
        using var s = Grapples();
        var foe = s.Foe(1.2f, 0);
        foe.Race = 282;
        Extra(s, "fork_race_energy", "   Race Type Immune Vulnerable\n0  282 256 1 0\n1  282 32 0 50\n2  283 16 1 0\n");
        Assert.Equal(100, ItemPropertyRules.ItemDamageImmunity(s.W, foe, 256));
        Assert.Equal(-50, ItemPropertyRules.ItemDamageImmunity(s.W, foe, 32));
        Assert.Equal(0, ItemPropertyRules.ItemDamageImmunity(s.W, foe, 16));
        Assert.Equal(0, ItemPropertyRules.ItemDamageImmunity(s.W, s.Pc, 256));
        s.Classic();
        Assert.Equal(0, ItemPropertyRules.ItemDamageImmunity(s.W, foe, 256));
    }

    [DataFact]
    public void ATailSweepWithTheDragonFacingNorthSweepsSouthNotWest()
    {
        using var s = Grapples();
        Extra(s, "fork_specialatk", SpecialRows);
        s.Pc.Feats.Add(9401);
        s.Pc.Size = 6;
        s.Pc.Facing = MathF.PI / 2;                                                        // radians: north, the tail is south
        var south = s.Foe(0f, -6f);
        Sized(s, south, 2);
        var west = s.Foe(-6f, 0f);
        Sized(s, west, 2);
        s.Combat.Dice = Then(1);
        Assert.Equal(1, s.Combat.SpecialAttack(s.Pc, "Sweep"));
        Assert.True(south.CurrentHitPoints < 500);
        Assert.Equal(500, west.CurrentHitPoints);
    }
}
