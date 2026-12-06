using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The Occult Slayer: saves against magic, the weapon bond, the readied strike, the cloak and the empty mind.</summary>
public class OccultSlayerTests
{
    const int Longsword = 1, Dagger = 22, Fighter = 4, FeatRage = 293, FeatTurn = 294, SpellRage = 307, SpellTurn = 308;      // the base game's feats and their spells
    const int SpellPlain = 0, SpellSla = 1, SpellAbility = 2, SpellDivine = 3, SpellMind = 4, SpellHostileDivination = 5;

    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, CreatureCombatRules Rules) Setup(int level)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Occult");
        var w = f.Server.World;
        var pc = session.Creature!;
        var source = new MemorySource("fork occult slayer");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(text.Replace("\r", "").Replace("\n", "\r\n")));
        Table("fork_classfeat", $"2DA V2.0\n\n   Feat Class\n0 {OccultSlayerRules.FeatDefense} {Fighter}\n1 {OccultSlayerRules.FeatCloak} {Fighter}\n");
        Table("fork_sla", "2DA V2.0\n\n   Script\n0 race_sla\n1 NW_S0_\n");
        Table("fork_psionics", "2DA V2.0\n\n   Class\n0 250\n");
        Table("spells", "2DA V2.0\n\n   Label School Range Innate ImpactScript UserType HostileSetting ConjTime CastTime ConjAnim CastAnim\n"
            + $"{SpellPlain} Plain V L 1 hit 1 0 1500 1000 hand self\n"
            + $"{SpellSla} Sla V L 1 race_sla_x 3 0 1500 1000 hand self\n"
            + $"{SpellAbility} Ability V L 1 zh_cl_x 3 0 1500 1000 hand self\n"
            + $"{SpellDivine} Seek D L 1 hit 1 0 1500 1000 hand self\n"
            + $"{SpellMind} Charm E L 1 hit 1 0 1500 1000 hand self\n"
            + $"{SpellHostileDivination} Mark D L 1 hit 1 1 1500 1000 hand self\n"
            + $"{SpellRage} Rage V L 1 zh_cl_x 3 0 1500 1000 hand self\n"
            + $"{SpellTurn} Turn V L 1 race_sla_x 3 0 1500 1000 hand self\n");
        Table("prc_spells", $"2DA V2.0\n\n   Label Descriptor\n{SpellPlain} Plain 0x00000\n{SpellMind} Charm 0x10000\n");
        if (w.Scripts == null) w.EnableScripts();
        var code = NssCompiler.Compile("void main() { SetLocalInt(OBJECT_SELF, \"HIT\", GetLocalInt(OBJECT_SELF, \"HIT\") + 1); }", "hit", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        source.Set(ResKey.Of("hit", ResType.Ncs), code!);
        SparseRows.Densify(source);
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();   // the world has read some tables already (a creature with no deity asks fork_psionics)
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Fighter, Level = level });
        pc.Feats.Add(OccultSlayerRules.FeatDefense);
        pc.Feats.Add(OccultSlayerRules.FeatBond);
        pc.Feats.Add(OccultSlayerRules.FeatVicious);
        pc.Feats.Add(OccultSlayerRules.FeatCloak);
        pc.Equipment.Clear();
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(w.System<CombatSystem>())!;
        return (f, pc, w, rules);
    }

    static Item Wield(World w, Creature c, int baseItem, bool fine = true)
    {
        var item = w.Items.FromTemplate(new GffStruct().SetInt("BaseItem", baseItem).SetInt("StackSize", 1));
        w.Register(item);
        if (fine) item.Properties.Add(new ItemProperty { Type = ItemRules.PropAttackBonus, CostTable = 2, CostTableValue = 1, DurationType = ItemRules.DurationPermanent });
        c.Equipment[EquipSlot.RightHand] = item;
        item.Possessor = c.Id;
        return item;
    }

    static void Lose(World w, Creature c)
    {
        var item = c.Equipment[EquipSlot.RightHand];
        c.Equipment.Remove(EquipSlot.RightHand);
        item.Possessor = GameObject.InvalidId;
    }

    static Creature Foe(World w, Creature pc, Vector3 offset)
    {
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position + offset, 0);
        foe.MaxHitPoints = foe.CurrentHitPoints = 500;
        return foe;
    }

    static Creature Mage(World w, Creature pc, Vector3 offset)
    {
        var foe = Foe(w, pc, offset);
        foe.SpellAbilities.Add(new SpellAbility { Spell = SpellPlain, CasterLevel = 5 });
        return foe;
    }

    [DataFact]
    public void MagicalDefenseGrowsAndIsOnlyAgainstMagic()
    {
        foreach (var (level, bonus) in new[] { (1, 1), (2, 1), (3, 2), (4, 2), (5, 3) })
        {
            var (f, pc, w, _) = Setup(level); using var __ = f;
            Assert.Equal(bonus, OccultSlayerRules.SaveBonus(w, pc, SpellPlain));
            Assert.Equal(bonus, OccultSlayerRules.SaveBonus(w, pc, SpellSla));
            Assert.Equal(bonus, CreatureRules.SpellSaveBonus(w, pc, SpellPlain));
            Assert.Equal(0, OccultSlayerRules.SaveBonus(w, pc, SpellAbility));
            Assert.Equal(0, OccultSlayerRules.SaveBonus(w, pc, -1));
            pc.Feats.Remove(OccultSlayerRules.FeatDefense);
            Assert.Equal(0, OccultSlayerRules.SaveBonus(w, pc, SpellPlain));
        }
    }

    [DataFact]
    public void CastersAreThoseWithSpellsPowersOrSpellLikeAbilities()
    {
        var (f, pc, w, _) = Setup(1); using var __ = f;
        var foe = Foe(w, pc, new(2, 0, 0));
        foe.Feats.Clear();
        foe.SpellAbilities.Clear();
        Assert.False(OccultSlayerRules.IsCaster(w, foe));
        foe.Feats.Add(FeatRage);
        Assert.False(OccultSlayerRules.IsCaster(w, foe));
        foe.Feats.Add(FeatTurn);
        Assert.True(OccultSlayerRules.IsCaster(w, foe));
        foe.Feats.Clear();
        foe.Classes.Add(new CreatureClass { Class = 250, Level = 1 });      // a psionic class
        Assert.True(OccultSlayerRules.IsCaster(w, foe));
        foe.Classes.RemoveAll(c => c.Class == 250);
        foe.SpellAbilities.Add(new SpellAbility { Spell = SpellAbility, CasterLevel = 1 });
        Assert.False(OccultSlayerRules.IsCaster(w, foe));
        foe.SpellAbilities.Add(new SpellAbility { Spell = SpellPlain, CasterLevel = 1 });
        Assert.True(OccultSlayerRules.IsCaster(w, foe));
    }

    [DataFact]
    public void OnlyAMasterworkWeaponIsBondedByTheBook()
    {
        var (f, pc, w, _) = Setup(1); using var __ = f;
        var item = Wield(w, pc, Longsword, fine: false);
        Assert.Equal(OccultSlayerRules.NotMasterwork, OccultSlayerRules.Quote(w, pc));
        Assert.Equal(OccultSlayerRules.NotMasterwork, OccultSlayerRules.Bond(w, pc));
        Assert.False(OccultSlayerRules.IsBonded(w, pc, item));
        void Only(int type, int value, int duration = ItemRules.DurationPermanent)
        {
            item.Properties.Clear();
            item.Properties.Add(new ItemProperty { Type = type, CostTableValue = value, DurationType = duration });
        }
        int Row(string table, string word)
        {
            var t = w.Resources.TwoDA(table);
            for (int i = 0; i < t.RowCount; i++) if (t.Get(i, "Label").Contains(word, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
        int good = Row("iprp_qualcost", "masterwork"), metal = Row("iprp_matcost", "adamant");
        Assert.True(good > 0 && metal > 0, $"quality {good}, material {metal}");
        Only(86, good); Assert.Equal(OccultSlayerRules.BondNow, OccultSlayerRules.Quote(w, pc));
        Only(86, 1); Assert.Equal(OccultSlayerRules.NotMasterwork, OccultSlayerRules.Quote(w, pc));
        Only(79, metal); Assert.Equal(OccultSlayerRules.BondNow, OccultSlayerRules.Quote(w, pc));
        Only(ItemRules.PropEnhancement, 1, duration: 1); Assert.Equal(OccultSlayerRules.NotMasterwork, OccultSlayerRules.Quote(w, pc));   // a spell on it
        Only(ItemRules.PropEnhancement, 1); Assert.Equal(OccultSlayerRules.BondNow, OccultSlayerRules.Quote(w, pc));
        item.Properties.Clear();
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(OccultSlayerRules.BondNow, OccultSlayerRules.Bond(w, pc));
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.Equal(OccultSlayerRules.Bonded, OccultSlayerRules.Quote(w, pc));           // what is bonded stays so
    }

    [DataFact]
    public void TheFirstBondIsFreeAndAnotherNeedsTheSameTypeAndPractice()
    {
        var (f, pc, w, _) = Setup(1); using var __ = f;
        Assert.Equal(OccultSlayerRules.WrongWeapon, OccultSlayerRules.Quote(w, pc));
        var first = Wield(w, pc, Longsword);
        Assert.Equal(OccultSlayerRules.BondNow, OccultSlayerRules.Bond(w, pc));
        Assert.True(OccultSlayerRules.IsBonded(w, pc, first));
        Assert.Equal(OccultSlayerRules.Bonded, OccultSlayerRules.Quote(w, pc));
        Lose(w, pc);
        Wield(w, pc, Dagger);
        Assert.Equal(OccultSlayerRules.WrongType, OccultSlayerRules.Quote(w, pc));
        Lose(w, pc);
        var second = Wield(w, pc, Longsword);
        Assert.Equal(OccultSlayerRules.BondByPractice, OccultSlayerRules.Quote(w, pc));
        first.Possessor = pc.Id;                                             // the old one is still carried
        pc.Inventory.Add(first);
        Assert.Equal(OccultSlayerRules.OldStillHeld, OccultSlayerRules.Quote(w, pc));
        pc.Inventory.Remove(first);
        first.Possessor = GameObject.InvalidId;
        Assert.Equal(OccultSlayerRules.BondByPractice, OccultSlayerRules.Bond(w, pc));
        Assert.True(OccultSlayerRules.IsBonded(w, pc, second));
        Assert.False(OccultSlayerRules.IsBonded(w, pc, first));
        pc.Feats.Remove(OccultSlayerRules.FeatBond);
        Assert.Equal(OccultSlayerRules.NotSlayer, OccultSlayerRules.Quote(w, pc));
        Assert.False(OccultSlayerRules.IsBonded(w, pc, second));
    }

    [DataFact]
    public void TheBondHurtsCastersOnlyAndIsNotMultiplied()
    {
        var (f, pc, w, rules) = Setup(1); using var __ = f;
        var sword = Wield(w, pc, Longsword);
        OccultSlayerRules.Bond(w, pc);
        var mage = Mage(w, pc, new(2, 0, 0));
        var plain = Foe(w, pc, new(-2, 0, 0));
        plain.Feats.Clear();
        plain.SpellAbilities.Clear();
        int Total(Creature t, bool critical, bool vicious, int die = 4)
        {
            var a = rules.Context(pc, t, sword, false, new ScriptedDice(1, Enumerable.Repeat(die, 20).ToArray()));
            a.ViciousStrike = vicious;
            return rules.Damage(a, critical).Total;
        }
        int one = Total(plain, false, false);
        Assert.Equal(one + 4, Total(mage, false, false));
        Assert.Equal(2 * one, Total(plain, true, false));
        Assert.Equal(2 * one + 4, Total(mage, true, false));
        Assert.Equal(2 * one, Total(plain, false, true));                   // a vicious strike doubles
        Assert.Equal(2 * one + 4, Total(mage, false, true));
        Assert.Equal(3 * one + 4, Total(mage, true, true));                 // and a critical one is tripled (SRD multiplying)
    }

    static CastSpellAction Cast(Creature target, int spell) => new() { Spell = spell, Cheat = true, Target = target.Id };

    /// <summary>Everyone's attacks hit with a 20.</summary>
    static void Hits(World w) => w.System<CombatSystem>().Dice = new ScriptedDice(1, Enumerable.Repeat(19, 60).ToArray());

    static void Run(ModuleTransitionTests.Fixture f, float seconds)
    {
        for (int i = 0; i < seconds * 20; i++) f.Server.Tick(.05f);
    }

    static (int Lost, bool Readied) Struck(Action<World, Creature, Creature>? between = null, int spell = SpellPlain, float distance = 1.5f, float wait = 0)
    {
        var (f, pc, w, _) = Setup(5); using var __ = f;
        Wield(w, pc, Longsword);
        var mage = Mage(w, pc, new(distance, 0, 0));
        mage.Actions.Clear();
        Hits(w);
        var combat = w.System<CombatSystem>();
        Assert.True(combat.ReadyViciousStrike(pc, mage));
        Assert.True(combat.HasReadied(pc));
        if (wait > 0) Run(f, wait);
        between?.Invoke(w, pc, mage);
        int before = mage.CurrentHitPoints;
        if (wait > 0) combat.StrikeCaster(mage);                            // what the casting calls; by now the goblin's own mind may keep it busy
        else
        {
            mage.Actions.Clear();
            mage.Actions.Add(Cast(mage, spell));
            f.Server.Tick(.05f);
        }
        return (before - mage.CurrentHitPoints, combat.HasReadied(pc));
    }

    [DataFact]
    public void TheReadiedStrikeComesWhenTheTargetStartsToCast()
    {
        var (lost, readied) = Struck();
        Assert.True(lost > 0);
        Assert.False(readied);
        Assert.True(Struck(spell: SpellSla).Lost > 0);
        Assert.Equal((0, true), Struck(spell: SpellAbility));               // not a spell or a spell-like ability
    }

    [DataFact]
    public void TheReadiedStrikeIsGivenUpByMovingAttackingAndTime()
    {
        Assert.Equal((0, false), Struck((w, pc, _) => pc.Position += new Vector3(-2, 0, 0)));
        Assert.Equal((0, false), Struck((w, pc, mage) =>
        {
            var combat = w.System<CombatSystem>();
            var rules = (CreatureCombatRules)combat.Rules;
            combat.Dice = new ScriptedDice(1, 1);
            combat.Resolve(rules.Context(pc, mage, pc.Equipment[EquipSlot.RightHand], false, new ScriptedDice(1, 1)));
            mage.CurrentHitPoints = 500;
        }));
        Assert.Equal((0, false), Struck(wait: 7));
        Assert.Equal((0, true), Struck(distance: 8));                       // out of reach: still waiting
    }

    [DataFact]
    public void OnlyASlayerReadies()
    {
        var (f, pc, w, _) = Setup(2); using var __ = f;
        var mage = Mage(w, pc, new(1.5f, 0, 0));
        var combat = w.System<CombatSystem>();
        Assert.False(combat.ReadyViciousStrike(pc, pc));
        pc.Feats.Remove(OccultSlayerRules.FeatVicious);
        Assert.False(combat.ReadyViciousStrike(pc, mage));
    }

    [DataFact]
    public void TheCloakKeepsOffDivinationsOfThoseWhoFailTheCheck()
    {
        var (f, pc, w, _) = Setup(5); using var __ = f;
        var mage = Mage(w, pc, new(5, 0, 0));
        int Reaches(int spell, int roll, GameObject target)
        {
            int before = mage.Locals.Ints.GetValueOrDefault("HIT");
            w.System<CombatSystem>().Dice = new ScriptedDice(1, roll);
            w.System<SpellSystem>().RunImpact(mage, new SpellCastInfo { SpellId = spell, CasterLevel = 5, Target = target.Id, TargetLocation = pc.Location });
            return mage.Locals.Ints.GetValueOrDefault("HIT") - before;
        }
        Assert.Equal(0, Reaches(SpellHostileDivination, 10, pc));           // 15 against 16
        Assert.Equal(1, Reaches(SpellHostileDivination, 11, pc));
        Assert.Equal(0, Reaches(SpellDivine, 10, pc));
        Assert.Equal(1, Reaches(SpellPlain, 1, pc));                        // not a divination
        var sword = Wield(w, pc, Longsword);
        Assert.Equal(0, Reaches(SpellDivine, 10, sword));                   // what the slayer carries
        mage.Faction = pc.Faction;
        Assert.True(w.Factions.IsFriendOf(mage, pc));
        Assert.Equal(1, Reaches(SpellDivine, 1, pc));                       // an ally's help
        Assert.Equal(0, Reaches(SpellHostileDivination, 1, pc));
        pc.Feats.Remove(OccultSlayerRules.FeatCloak);
        Assert.Equal(1, Reaches(SpellHostileDivination, 1, pc));
    }

    [DataFact]
    public void DetectingScriptsFindTheSlayerUnderNondetection()
    {
        var (f, pc, w, _) = Setup(5); using var __ = f;
        var mage = Mage(w, pc, new(5, 0, 0));
        Assert.True(OccultSlayerRules.SeemsUndetectable(w, mage, pc, OccultSlayerRules.SpellNondetection));
        Assert.False(OccultSlayerRules.SeemsUndetectable(w, mage, pc, SpellPlain));
        Assert.False(OccultSlayerRules.SeemsUndetectable(w, pc, pc, OccultSlayerRules.SpellNondetection));
        Assert.False(OccultSlayerRules.SeemsUndetectable(w, mage, mage, OccultSlayerRules.SpellNondetection));
        mage.LastSpell = new SpellCastInfo { SpellId = SpellDivine, Target = pc.Id };      // the check is already made
        Assert.False(OccultSlayerRules.SeemsUndetectable(w, mage, pc, OccultSlayerRules.SpellNondetection));
    }

    [DataFact]
    public void BlankThoughtsKeepsOffMindAffectingMagicUntilItEnds()
    {
        var (f, pc, w, _) = Setup(5); using var __ = f;
        var mage = Mage(w, pc, new(5, 0, 0));
        var k = EffectConstants.Of(w);
        Effect Boon(int spell) => new() { Type = CombatK.EffectAttackIncrease, SpellId = spell, Creator = mage.Id, Ints = { [0] = 1 } };
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityMind));
        Assert.False(EffectImmunity.Blocks(w, pc, Boon(SpellMind)));
        pc.Effects.Add(new Effect { Type = k.VisualEffect, Tag = OccultSlayerRules.BlankTag });
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunityMind));
        Assert.True(CreatureRules.IsImmune(w, pc, NwRules.ImmunityFear));
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityPoison));
        Assert.True(EffectImmunity.Blocks(w, pc, Boon(SpellMind)));          // a helpful one too
        Assert.False(EffectImmunity.Blocks(w, pc, Boon(SpellPlain)));
        Assert.False(EffectImmunity.Blocks(w, mage, Boon(SpellMind)));
        pc.Effects.RemoveAll(e => e.Tag == OccultSlayerRules.BlankTag);
        Assert.False(CreatureRules.IsImmune(w, pc, NwRules.ImmunityMind));
        Assert.False(EffectImmunity.Blocks(w, pc, Boon(SpellMind)));
    }
}
