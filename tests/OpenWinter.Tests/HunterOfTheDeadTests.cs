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
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Hunter of the Dead: the scar, the smite, the saves, true death, extra turning, sealed life and Disrupting Weapon.</summary>
public class HunterOfTheDeadTests
{
    const int Longsword = 1, Bow = 8, Fighter = 4, SpellPlain = 0, SpellAbility = 1;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Hunter");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork hunter of the dead");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(text.Replace("\r", "").Replace("\n", "\r\n")));
        Table("fork_classfeat", $"2DA V2.0\n\n   Feat Class\n0 {HunterOfTheDeadRules.FeatSmite} {Fighter}\n");
        Table("spells", $"2DA V2.0\n\n   Label UserType\n{SpellPlain} Plain 1\n{SpellAbility} Ability 3\n");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Fighter, Level = level });
        for (int feat = HunterOfTheDeadRules.FeatSmite; feat <= HunterOfTheDeadRules.FeatTrueDeath; feat++) pc.Feats.Add(feat);
        pc.Abilities[NwRules.AbilityWis] = 16;
        pc.Equipment.Clear();
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    static Item Wield(World w, Creature c, int baseItem)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem).SetInt("StackSize", 1));
        w.Register(item);
        c.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = c.Id;
        return item;
    }

    static Creature Foe(World w, Creature pc, bool undead = true)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + new Vector3(1.5f, 0, 0), 0);
        CreatureRules.MaxHitPoints(w, foe);                                // the template's bonus, once
        foe.BaseHitPoints = foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        if (undead) foe.Race = NwRules.RacialTypeUndead;
        return foe;
    }

    static int Wis(World w, Creature c) => CreatureRules.AbilityModifier(w, c, NwRules.AbilityWis);

    static EffectConstants K(World w) => EffectConstants.Of(w);

    static Effect NegativeLevel(GameObject from) => new() { Type = NwRules.EffectNegativeLevel, Ints = { [0] = 1 }, Creator = from.Id, SpellId = -1 };

    static void Apply(World w, GameObject t, Effect e, int duration, float seconds = 0) => w.System<EffectSystem>().Apply(e, duration, t, seconds);

    [DataFact]
    public void SmiteUndeadAddsWisdomToHitAndTheClassLevelToDamageAgainstUndeadOnly()
    {
        var (f, pc, w, rules) = Setup(6); using var _ = f;
        var sword = Wield(w, pc, Longsword);
        var foe = Foe(w, pc);
        var a = rules.Context(pc, foe, sword, false, new ScriptedDice(1, 10));
        int plain = rules.AttackBonus(a);
        Assert.Equal(0, HunterOfTheDeadRules.SmiteDamage(a));
        a.SmiteUndead = true;
        Assert.True(Wis(w, pc) > 0);
        Assert.Equal(plain + Wis(w, pc), rules.AttackBonus(a));
        Assert.Equal(6, HunterOfTheDeadRules.SmiteDamage(a));
        var living = rules.Context(pc, Foe(w, pc, false), sword, false, new ScriptedDice(1, 10));
        living.SmiteUndead = true;
        Assert.Equal(0, HunterOfTheDeadRules.SmiteAttack(living));
        Assert.Equal(0, HunterOfTheDeadRules.SmiteDamage(living));
        pc.Abilities[NwRules.AbilityWis] = 6;                          // a bonus, if any
        Assert.Equal(0, HunterOfTheDeadRules.SmiteAttack(a));
    }

    [DataFact]
    public void SmiteUndeadIsAMeleeAttackAndCanGoWithSmiteEvil()
    {
        var (f, pc, w, rules) = Setup(6); using var _ = f;
        var apply = typeof(CombatSystem).GetMethod("ApplyPendingFeat", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var combat = w.System<CombatSystem>();
        AttackContext Use(int baseItem)
        {
            var a = rules.Context(pc, Foe(w, pc), Wield(w, pc, baseItem), false, new ScriptedDice(1, 10));
            apply.Invoke(combat, [a, HunterOfTheDeadRules.FeatSmite, 0]);
            return a;
        }
        var melee = Use(Longsword);
        Assert.True(melee.SmiteUndead);
        Assert.Equal(HunterOfTheDeadRules.FeatSmite, melee.SpecialFeat);
        var ranged = Use(Bow);
        Assert.False(ranged.SmiteUndead);
        Assert.Equal(-1, ranged.SpecialFeat);

        Assert.True(HunterOfTheDeadRules.Together(NwRules.FeatSmiteEvil, HunterOfTheDeadRules.FeatSmite));
        Assert.True(HunterOfTheDeadRules.Together(HunterOfTheDeadRules.FeatSmite, NwRules.FeatSmiteEvil));
        Assert.False(HunterOfTheDeadRules.Together(CombatK.FeatKnockdown, HunterOfTheDeadRules.FeatSmite));
        var foe = Foe(w, pc);
        Wield(w, pc, Longsword);
        var s = combat.State(pc);
        Assert.True(CombatSystem.TryUseCombatFeat(w, pc, NwRules.FeatSmiteEvil, 0, foe.Id));
        Assert.False(s.PendingUndead);
        Assert.True(CombatSystem.TryUseCombatFeat(w, pc, HunterOfTheDeadRules.FeatSmite, 0, foe.Id));
        Assert.True(s.PendingUndead);
        Assert.Equal(NwRules.FeatSmiteEvil, s.PendingFeat);
        foreach (int again in new[] { HunterOfTheDeadRules.FeatSmite, NwRules.FeatSmiteEvil })
        {
            Assert.True(CombatSystem.TryUseCombatFeat(w, pc, again, 0, foe.Id));
            Assert.True(s.PendingUndead);
            Assert.Equal(NwRules.FeatSmiteEvil, s.PendingFeat);
        }
        Assert.True(CombatSystem.TryUseCombatFeat(w, pc, CombatK.FeatKnockdown, 0, foe.Id));
        Assert.False(s.PendingUndead);
    }

    [DataFact]
    public void WisdomCountsOnSavesAgainstUndead()
    {
        var (f, pc, w, _) = Setup(3); using var _ = f;
        var undead = Foe(w, pc);
        Assert.Equal(Wis(w, pc), HunterOfTheDeadRules.SaveBonus(w, pc, undead));
        Assert.Equal(0, HunterOfTheDeadRules.SaveBonus(w, pc, Foe(w, pc, false)));
        Assert.Equal(0, HunterOfTheDeadRules.SaveBonus(w, pc, null));
        // the roll itself: a DC only the bonus reaches
        int need = 10 + CreatureRules.SavingThrow(w, pc, NwRules.SaveWill, NwRules.SaveTypeAll, undead) + Wis(w, pc);
        Assert.Equal(1, CreatureRules.RollSave(w, pc, NwRules.SaveWill, need, NwRules.SaveTypeAll, undead, n => 9));
        pc.Feats.Remove(HunterOfTheDeadRules.FeatSpurn);
        Assert.Equal(0, CreatureRules.RollSave(w, pc, NwRules.SaveWill, need, NwRules.SaveTypeAll, undead, n => 9));
    }

    [DataFact]
    public void AnUndeadFelledByTheHuntersBladeOrSpellIsNotBroughtBack()
    {
        var (f, pc, w, rules) = Setup(5); using var _ = f;
        var sword = Wield(w, pc, Longsword);
        var combat = w.System<CombatSystem>();
        bool Refused(Creature c) => CreatureRules.ResurrectionRefused(w, c, SpellPlain);
        Creature Weak(bool undead = true) { var c = Foe(w, pc, undead); c.CurrentHitPoints = 1; return c; }
        void Hit(Creature t)
        {
            combat.Dice = new ScriptedDice(1, Enumerable.Repeat(20, 40).ToArray());
            combat.Resolve(rules.Context(pc, t, sword, false, combat.Dice));
            Assert.True(HitPoints.IsDead(t));
        }
        var dead = Weak(); Hit(dead);
        Assert.True(Refused(dead));
        Assert.False(CreatureRules.ResurrectionRefused(w, dead, -1));       // a module's own scripts aren't magic
        var living = Weak(false); Hit(living);
        Assert.False(Refused(living));

        void Blast(Creature t, int spell) => Apply(w, t, new Effect { Type = K(w).Damage, Ints = { [0] = 10 }, Creator = pc.Id, SpellId = spell }, K(w).Instant);
        Creature Blasted(int spell)
        {
            var c = Foe(w, pc);
            Apply(w, c, new Effect { Type = K(w).Death, Creator = pc.Id, SpellId = spell }, K(w).Instant);
            Assert.True(HitPoints.IsDead(c));
            return c;
        }
        Assert.True(Refused(Blasted(SpellPlain)));
        Assert.False(Refused(Blasted(SpellAbility)));
        var already = Blasted(-1);
        Blast(already, SpellPlain);                                        // it was dead before the spell
        Assert.False(Refused(already));
        pc.Feats.Remove(HunterOfTheDeadRules.FeatTrueDeath);
        Assert.False(Refused(Blasted(SpellPlain)));
    }

    [DataFact]
    public void ExtraTurningStacksWithTheFeat()
    {
        var (f, pc, w, _) = Setup(6); using var _ = f;
        pc.Feats.Add(NwRules.FeatTurnUndead);
        int Uses() => CreatureRules.RemainingFeatUses(w, pc, NwRules.FeatTurnUndead);
        int plain = Uses();
        pc.Feats.Add(HunterOfTheDeadRules.FeatTurning);
        Assert.Equal(plain + 4, Uses());
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(plain + 6, Uses());
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 0;
        pc.Feats.Add(NwRules.FeatExtraTurning);
        Assert.Equal(plain + 10, Uses());
    }

    [DataFact]
    public void SealedLifeLetsANegativeLevelGoAfterADay()
    {
        var (f, pc, w, _) = Setup(10); using var _ = f;
        pc.Feats.Add(HunterOfTheDeadRules.FeatSealed);
        Apply(w, pc, NegativeLevel(Foe(w, pc)), K(w).Permanent);
        var e = Assert.Single(pc.Effects, x => x.Type == NwRules.EffectNegativeLevel);
        Assert.Equal(K(w).Temporary, e.DurationType);
        Assert.Equal(24f * w.Clock.HourMs / 1000f, e.Duration);
        // a passing one keeps its own time
        Apply(w, pc, NegativeLevel(Foe(w, pc)), K(w).Temporary, 30);
        Assert.Contains(pc.Effects, x => x.Type == NwRules.EffectNegativeLevel && x.Duration == 30);

        pc.Effects.Clear();
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(HunterOfTheDeadRules.Immune(w, pc, NwRules.ImmunityNegativeLevel));
        Apply(w, pc, NegativeLevel(Foe(w, pc)), K(w).Permanent);
        Assert.DoesNotContain(pc.Effects, x => x.Type == NwRules.EffectNegativeLevel);
        pc.Feats.Remove(HunterOfTheDeadRules.FeatSealed);
        Apply(w, pc, NegativeLevel(Foe(w, pc)), K(w).Permanent);
        Assert.Equal(K(w).Permanent, Assert.Single(pc.Effects, x => x.Type == NwRules.EffectNegativeLevel).DurationType);
    }

    [DataFact]
    public void OnlyTheDrainedBecomeHunters()
    {
        var (f, pc, w, _) = Setup(5); using var _ = f;
        var source = new MemorySource("hunter classes");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(text.Replace("|", "\r\n")));
        Table("classes", "2DA V2.0||   Label PreReqTable|0 Hunter zcp_hd|");
        Table("zcp_hd", "2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 UnlifeScar UNLIFESCAR 0 ****|");
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        bool Asked() => ProgressionRules.PrerequisiteErrors(w, pc, 0).Count > 0;
        Effect Strength(GameObject from, int spell = -1, int poison = 0) =>
            new() { Type = NwRules.EffectAbilityDecrease, Ints = { [0] = NwRules.AbilityStr, [1] = 1, [2] = poison }, Creator = from.Id, SpellId = spell };
        var undead = Foe(w, pc);
        var living = Foe(w, pc, false);
        Assert.True(Asked());
        Apply(w, pc, NegativeLevel(living), K(w).Permanent);
        Apply(w, pc, Strength(living), K(w).Permanent);
        Apply(w, pc, Strength(undead), K(w).Temporary, 60);                // a passing penalty
        Apply(w, pc, Strength(undead, SpellPlain), K(w).Permanent);        // a spell's
        Apply(w, pc, Strength(undead, -1, 1), K(w).Permanent);             // poison's or disease's
        Assert.True(Asked());
        Apply(w, pc, Strength(undead), K(w).Permanent);
        Assert.False(Asked());
        pc.Effects.Clear();                                                // healed, but the scar stays
        Assert.False(Asked());
        Assert.True(HunterOfTheDeadRules.Scarred(w, pc));
    }

    [DataFact]
    public void ANegativeLevelFromAnUndeadScarsToo()
    {
        var (f, pc, w, _) = Setup(5); using var _ = f;
        Assert.False(HunterOfTheDeadRules.Scarred(w, pc));
        var skin = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", 73).SetInt("StackSize", 1));
        w.Register(skin);
        pc.Equipment[EquipSlot.CreatureArmour] = skin;
        Apply(w, pc, NegativeLevel(Foe(w, pc)), K(w).Temporary, 12);
        Assert.True(HunterOfTheDeadRules.Scarred(w, pc));
        pc.Effects.Clear();
        pc.Locals.Ints.Clear();                                            // another module: only the skin came along
        Assert.True(HunterOfTheDeadRules.Scarred(w, pc));
    }

    [DataFact]
    public void ADisruptingWeaponDestroysUndeadThatFailTheirSave()
    {
        var (f, pc, w, rules) = Setup(10); using var _ = f;
        var combat = w.System<CombatSystem>();
        var sword = Wield(w, pc, Longsword);
        var foe = Foe(w, pc);
        AttackContext Swing(Creature t) => rules.Context(pc, t, sword, false, combat.Dice);
        Assert.Equal(0, HunterOfTheDeadRules.DisruptDc(Swing(foe)));
        var ip = new ItemProperty { Type = 83, Tag = HunterOfTheDeadRules.DisruptTag + "10:40" };
        sword.Properties.Add(ip);
        Assert.Equal(40, HunterOfTheDeadRules.DisruptDc(Swing(foe)));
        Assert.Equal(0, HunterOfTheDeadRules.DisruptDc(Swing(Foe(w, pc, false))));
        ip.Tag = HunterOfTheDeadRules.DisruptTag + (foe.TotalLevel - 1) + ":40";      // too many Hit Dice
        Assert.Equal(0, HunterOfTheDeadRules.DisruptDc(Swing(foe)));
        ip.Tag = HunterOfTheDeadRules.DisruptTag + "10:40";
        // hits on a 19, then the save: an easy DC, then one it can't make
        foreach (var (dc, dies) in new[] { (-20, false), (40, true) })
        {
            var t = Foe(w, pc);
            ip.Tag = HunterOfTheDeadRules.DisruptTag + "10:" + Math.Max(1, dc);
            combat.Dice = new ScriptedDice(1, Enumerable.Repeat(19, 40).ToArray());
            var o = combat.Resolve(Swing(t));
            Assert.True(o.Hit);
            Assert.Equal(dies, o.Killed);
            Assert.Equal(dies, HitPoints.IsDead(t));
        }
    }

    [DataFact]
    public void ADestroyedUndeadLeavesItsAuraForAWhile()
    {
        var (f, pc, w, _) = Setup(3); using var _ = f;
        Assert.Equal([0, 1, 1, 2, 2, 3], new[] { 1, 2, 4, 5, 10, 11 }.Select(HunterOfTheDeadRules.Aura));
        Assert.Equal(18_000, HunterOfTheDeadRules.LingerMs(w, 0, 3));
        Assert.Equal(180_000, HunterOfTheDeadRules.LingerMs(w, 1, 3));
        Assert.Equal(1_800_000, HunterOfTheDeadRules.LingerMs(w, 2, 3));
        Assert.Equal(3 * 24 * w.Clock.HourMs, HunterOfTheDeadRules.LingerMs(w, 3, 3));
        void Kill(Creature c) => Apply(w, c, new Effect { Type = K(w).Death, Creator = pc.Id, SpellId = -1 }, K(w).Instant);
        Kill(Foe(w, pc, false));
        Assert.Empty(HunterOfTheDeadRules.Lingering(w, pc));
        Kill(Foe(w, pc));                                               // 1.5 m to the east
        pc.Facing = 0;
        var found = Assert.Single(HunterOfTheDeadRules.Lingering(w, pc));
        Assert.Equal(1.5f, found.Metres, 1);
        Assert.Equal(0, found.Off, 0);
        pc.Facing = MathF.PI;
        Assert.Empty(HunterOfTheDeadRules.Lingering(w, pc));            // behind
        pc.Facing = 0;
        w.Clock.AddMilliseconds(7 * 24 * w.Clock.HourMs);
        Assert.Empty(HunterOfTheDeadRules.Lingering(w, pc));
    }

    [DataFact]
    public void ABodyBagRemembersWhoseRemainsItHolds()
    {
        var (f, pc, w, _) = Setup(3); using var _ = f;
        var foe = Foe(w, pc, false);
        foe.Lootable = false;
        foe.IsDestroyable = true;
        foe.Conversation = "some_talk";
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", Longsword).SetInt("StackSize", 1));
        w.Register(item);
        item.Droppable = true;
        foe.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = foe.Id;
        Apply(w, foe, new Effect { Type = K(w).Death, Creator = pc.Id, SpellId = -1 }, K(w).Instant);
        foe.LastKiller = pc.Id;
        typeof(CorpseSystem).GetMethod("Decay", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(w.System<CorpseSystem>(), [foe]);
        var bag = Assert.Single(w.AllObjects.OfType<Placeable>(), p => p.Tag == CorpseSystem.BodyBagTag);
        const string R = HunterOfTheDeadRules.RemainsLocal;
        Assert.Equal(1, bag.Locals.Ints[R + "BODY"]);
        Assert.Equal(foe.Race, bag.Locals.Ints[R + "RACE"]);
        Assert.Equal(foe.Faction, bag.Locals.Ints[R + "FACTION"]);
        Assert.Equal("some_talk", bag.Locals.Strings[R + "CONV"]);
        Assert.Equal(pc.DisplayName(w.Resources.Talk), bag.Locals.Strings[R + "KILLER"]);
    }
}
