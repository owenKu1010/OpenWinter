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

    sealed class Scene : IDisposable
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
                "2DA V2.0\r\n\r\n   Feat Spell Kind\r\n0  27074 **** SunderWeapon\r\n1  27560 **** SunderShield\r\n2  27561 **** TotalDefense\r\n3  27562 **** AidAnother\r\n4  27563 **** RepairItem\r\n5  27564 **** ImprovedSunder\r\n6  **** 3495 FightDefensively\r\n"));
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
            W.Register(item);
            return item;
        }

        public Item Give(Creature c, int slot, Item item) { item.Possessor = c.Id; return c.Equipment[slot] = item; }

        public void Roll(params int[] rolls) => Combat.Dice = new ScriptedDice(1, rolls);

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
        Assert.True(s.Combat.ManeuverBusy(s.Pc));                                         // and the round is spent
        Assert.Null(s.Combat.SunderedItem(foe, shield: false));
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
        Assert.Equal(4, s.Combat.SunderModifier(foe, s.Make(Longsword), s.Pc, false));    // the larger one has the bonus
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
        Assert.False(ForkManeuvers.Use(s.W, s.Pc, RadialFeat, GameObject.InvalidId, 3478)); // a choice the table doesn't list
        Assert.False(ForkManeuvers.Use(s.W, s.Pc, RadialFeat, GameObject.InvalidId));
    }

    // ------------------------------------------------------------------ aid another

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
            Assert.False(ForkManeuvers.HasImprovedSunder(s.W, s.Pc));
        }
    }
}
