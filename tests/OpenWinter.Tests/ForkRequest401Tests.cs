using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 401 and 402: variant CastType, fork_rage Ref/AttackPenalty/ExtraAttack, ALT variants' Hd/Bab, fork_extraslot Feat/OnlyFeatSpells, fork_spellcl.</summary>
public class ForkRequest401Tests
{
    const int Human = 6, Wizard = 10, Feat = 39041, Fireball = 58, MageArmor = 102;

    static void Table(World w, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        w.Resources.AddFirst(source); w.Resources.ClearCaches();
    }

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(int wizardLevel = 5)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("R401");
        var w = f.Server.World;
        var pc = session.Creature!;
        for (int a = 0; a < 6; a++) pc.Abilities[a] = 24;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Wizard, Level = wizardLevel });
        CreatureRules.EnsureInit(w, pc);
        pc.SpellSlotsLeft.Clear();
        return (f, w, pc);
    }

    [DataFact]
    public void AVariantsCastTypeMakesTheClassDivineAndAltVariantsChangeHitDieAndAttackFromLevelOne()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Table(w, ForkVariants.SlotTable, $"    Class Slot Name Kind Feats Levels\n0   {Wizard} PLAIN **** FEAT 100 1\n");
        Table(w, ForkVariants.VariantTable,
            "    Label Name Desc Class Kind Replaces Gives Races Excludes System Level Hd Bab BabProg Fort CastType\n" +
            $"0   Holy **** **** {Wizard} ALT PLAIN **** **** **** **** **** 6 -1 **** 2 DIVINE\n" +
            $"1   Half **** **** {Wizard} ALT PLAIN **** **** **** **** **** **** **** LOW **** ****\n");
        Assert.True(ForkVariantEffects.IsArcane(w, pc, Wizard));
        int bab = CreatureRules.BaseAttackBonus(w, pc), fort = CreatureRules.BaseSave(w, pc, 1);
        pc.Locals.Strings[ForkVariants.Local + Wizard] = "Holy";
        Assert.Equal(0, ForkVariantEffects.CastType(w, pc, Wizard));
        Assert.False(ForkVariantEffects.IsArcane(w, pc, Wizard));
        Assert.Equal(6, ForkVariants.HitDieAt(w, pc, Wizard, 1));
        Assert.Equal(6, ForkVariants.HitDieAt(w, pc, Wizard, 5));
        Assert.Equal(bab - 1, CreatureRules.BaseAttackBonus(w, pc));
        Assert.Equal(fort + 2, CreatureRules.BaseSave(w, pc, 1));
        pc.Locals.Strings[ForkVariants.Local + Wizard] = "Half";
        Assert.Equal(-1, ForkVariantEffects.CastType(w, pc, Wizard));
        Assert.Equal(0, ForkVariants.HitDieAt(w, pc, Wizard, 5));
        Assert.Equal(5 / 2, CreatureRules.BaseAttackBonus(w, pc));                 // BabProg LOW: half a level
    }

    [DataFact]
    public void ARageRowGivesReflexAnAttackPenaltyAndAnExtraAttackOnlyWhileRaging()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Table(w, "fork_rage", $"  Feat Str Con Will AC Ref AttackPenalty ExtraAttack Trigger\n0 {Feat} 0 0 0 0 2 -2 1 ****\n");
        pc.Feats.Add(Feat);
        Assert.Equal(0, ForkBonuses.ToSave(w, pc, 2));
        Assert.Equal(0, ForkRage.ExtraAttacks(w, pc));
        pc.Effects.Add(new Effect { Type = NwRules.EffectAcIncrease, SpellId = CreatureRules.BarbarianRageSpell, DurationType = 1, ExpiresAt = 100 });
        Assert.Equal(2, ForkBonuses.ToSave(w, pc, 2));
        Assert.Equal(1, ForkRage.ExtraAttacks(w, pc));
        pc.Feats.Remove(Feat);
        Assert.Equal(0, ForkRage.ExtraAttacks(w, pc));
    }

    [DataFact]
    public void AFeatSlotIsExtraAndKeptForTheFeatsSpellsAndAFeatSpellBonusRaisesCasterLevel()
    {
        var (f, w, pc) = Setup(4); using var _ = f;
        var history = pc.Template.GetList("LvlStatList");
        if (!pc.Template.Has("LvlStatList")) pc.Template.SetList("LvlStatList", history);
        for (int i = 0; i < 4; i++) history.Add(new GffStruct().SetByte("LvlStatHitDie", 0).SetRowId("LvlStatClass", Wizard));
        Table(w, "fork_extraslot", $"   Class Level Count CountArcane MinSpellLevel HighestOnce Feat OnlyFeatSpells\n0  {Wizard} 5 1 **** 3 **** {Feat} 1\n");
        Table(w, "fork_spelllist", $"   Feat Class MinLevel Spell SpellLevel ToClass\n0  {Feat} {Wizard} 1 {Fireball} 3 ****\n");
        Table(w, "fork_spellcl", $"   Feat Amount Spell\n0  {Feat} 1 ****\n1  {Feat} -1 {MageArmor}\n");
        int before = CreatureRules.SpellSlots(w, pc, Wizard, 3);

        var noFeat = ProgressionRules.Plan(w, pc, new LevelChoice { Class = Wizard });
        Assert.Empty(noFeat.FeatSlots);                                            // the feat isn't held: no slot
        pc.Feats.Add(Feat);
        var ch = new LevelChoice { Class = Wizard };
        var plan = ProgressionRules.Plan(w, pc, ch);
        Assert.Equal([(Wizard, 3, Feat)], plan.FeatSlots);
        LevelApplier.Apply(w, pc, ch, plan);
        Assert.Equal(Wizard, pc.Classes[0].Class);
        Assert.Equal(1, CreatureRules.SpellSlotBreakdown(w, pc, Wizard, 3).Chosen);
        Assert.Equal([Feat], ForkSpellLists.FeatSlotFeats(pc, Wizard, 3));
        Assert.True(CreatureRules.SpellSlots(w, pc, Wizard, 3) > before - 1);

        // the level's slots are all taken by other spells: only the feat's spell fits the kept one
        int total = CreatureRules.SpellSlots(w, pc, Wizard, 3);
        var list = pc.Classes[0].Memorized[3];
        while (list.Count < total) list.Add((-1, 0, false));
        for (int i = 0; i < total - 1; i++) list[i] = (MageArmor, 0, true);
        Assert.False(ForkSpellLists.FitsFeatSlots(w, pc, 0, 3, total - 1, MageArmor));
        Assert.True(ForkSpellLists.FitsFeatSlots(w, pc, 0, 3, total - 1, Fireball));

        Assert.Equal(1, ForkSpellCl.Amount(w, pc, Fireball));
        Assert.Equal(-1, ForkSpellCl.Amount(w, pc, MageArmor));
        Assert.Equal(0, ForkSpellCl.Amount(w, pc, 1));
        pc.Feats.Remove(Feat);
        Assert.Equal(0, ForkSpellCl.Amount(w, pc, Fireball));
    }
}
