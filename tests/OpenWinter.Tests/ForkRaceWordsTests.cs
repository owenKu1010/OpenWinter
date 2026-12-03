using System.Numerics;
using System.Reflection;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Illumian words, spellscale meditations and devil-touched feats (fork additions).</summary>
public class ForkRaceWordsTests
{
    const int MagicMissile = 107, Fireball = 58, LightningBolt = 101, CureLight = 32, Favor = 1088, Stamina = 1089, Flesh = 1090, Sight = 1091;

    static World Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var src = new MemorySource("fork race words");
        src.Set(ResKey.Of("fork_devil", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n   Feat Uses HP Natural Darkvision\r\n0 {Favor} 1 0 0 0\r\n1 {Stamina} 2 2 0 0\r\n2 {Flesh} 0 0 1 0\r\n3 {Sight} 1 0 0 60\r\n"));
        rm.AddFirst(src);
        var w = new World(rm);
        return w;
    }

    static Creature Caster(World w, int cls, int level = 12)
    {
        var c = new Creature { MaxHitPoints = 60, CurrentHitPoints = 60 };
        for (int i = 0; i < 6; i++) c.Abilities[i] = 18;
        CreatureRules.EnsureInit(w, c);
        c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        w.Register(c);
        return c;
    }

    static void Ask(World w, Creature c, int word, int feat = -1)
    {
        c.Locals.Ints[ForkRaceWords.RequestLocal] = word;
        Assert.True(ForkRaceWords.Take(w, c, feat));
    }

    [DataFact]
    public void SpontaneousCastersGiveUpSlotsAndPreparedOnesOnlyEmptyOnes()
    {
        var w = Make();
        var sorcerer = Caster(w, NwRules.ClassSorcerer);
        int had = CreatureRules.SlotsLeft(w, sorcerer, 0, 3);
        Assert.True(ForkRaceWords.SpendSlot(w, sorcerer, 3));
        Assert.Equal(had - 1, CreatureRules.SlotsLeft(w, sorcerer, 0, 3));

        var wizard = Caster(w, NwRules.ClassWizard);
        int slots = CreatureRules.SpellSlots(w, wizard, NwRules.ClassWizard, 3);
        for (int i = 0; i < slots - 1; i++) wizard.Classes[0].Memorized[3].Add((Fireball, 0, true));
        Assert.True(ForkRaceWords.SpendSlot(w, wizard, 3));      // the empty one
        Assert.False(ForkRaceWords.SpendSlot(w, wizard, 3));     // the rest have spells prepared
        CreatureRules.Rest(w, wizard);
        Assert.True(ForkRaceWords.SpendSlot(w, wizard, 3));
    }

    [DataFact]
    public void AWordNeedsItsSigilsASlotAndTheTabletopRules()
    {
        var w = Make();
        var c = Caster(w, NwRules.ClassSorcerer);
        c.Locals.Ints[ForkRaceWords.LevelLocal] = 3;
        Ask(w, c, ForkRaceWords.Vaulkrau);                       // the sigils are not those
        Assert.Equal(0, ForkRaceWords.Active(w, c, ForkRaceWords.Vaulkrau));
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Vaulkrau;
        Ask(w, c, ForkRaceWords.Vaulkrau);
        Assert.Equal(3, ForkRaceWords.Active(w, c, ForkRaceWords.Vaulkrau));
        Assert.Equal(3, ForkRaceWords.SaveBonus(w, c, NwRules.SaveWill));
        Assert.Equal(0, ForkRaceWords.SaveBonus(w, c, NwRules.SaveWill));   // one save only
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        int left = CreatureRules.SlotsLeft(w, c, 0, 3);
        Ask(w, c, ForkRaceWords.Vaulkrau);
        Assert.Equal(left, CreatureRules.SlotsLeft(w, c, 0, 3));
        Assert.False(ForkRaceWords.Has(w, c, ForkRaceWords.Vaulkrau));
    }

    [DataFact]
    public void EmptySlotsLeftAtRestRaiseTheSaveDCAndStillSpells()
    {
        var w = Make();
        var c = Caster(w, NwRules.ClassWizard);
        for (int i = 0; i < CreatureRules.SpellSlots(w, c, NwRules.ClassWizard, 3) - 1; i++) c.Classes[0].Memorized[3].Add((Fireball, 0, true));
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Naenkrau;
        c.Locals.Ints[ForkRaceWords.LevelLocal] = 3;
        c.LastSpell = new SpellCastInfo { SpellId = Fireball, ClassType = NwRules.ClassWizard, SpellLevel = 3 };
        int dc = CreatureRules.SpellSaveDC(w, c);
        Ask(w, c, ForkRaceWords.LeaveEmpty);
        Assert.Equal(dc, CreatureRules.SpellSaveDC(w, c));       // not before the next preparation
        CreatureRules.Rest(w, c);
        Assert.Equal(dc + 1, CreatureRules.SpellSaveDC(w, c));
        Assert.False(ForkRaceWords.SpendSlot(w, c, 3));          // it has to stay empty
        var slot = SpellSlots.Find(w, c, Fireball, SpellSlots.MetaAny, -1, 0, false)!;
        Assert.Equal(0, ForkRaceWords.FreeStill(w, c, slot));
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Naenaesh;
        Assert.Equal(dc, CreatureRules.SpellSaveDC(w, c));
        Assert.Equal(NwRules.MetaStill, ForkRaceWords.FreeStill(w, c, slot));
    }

    [DataFact]
    public void HeightenSpellRaisesTheSaveDC()
    {
        var w = Make();
        var c = Caster(w, NwRules.ClassWizard);
        c.LastSpell = new SpellCastInfo { SpellId = Fireball, ClassType = NwRules.ClassWizard, SpellLevel = 3 };
        int dc = CreatureRules.SpellSaveDC(w, c);
        c.LastSpell.MetaMagic = ForkMetaMagic.HeightenMeta(2);
        Assert.Equal(dc + 2, CreatureRules.SpellSaveDC(w, c));
        c.LastSpell.MetaMagic = ForkMetaMagic.HeightenMeta(2) | NwRules.MetaSilent;
        Assert.Equal(dc + 2, CreatureRules.SpellSaveDC(w, c));
        Assert.Contains(("PRC_DC_ADJUSTMENT", 2), ForkRaceWords.ImpactLocals(w, c, c.LastSpell, ForkMetaMagic.HeightenMeta(2)));
    }

    [DataFact]
    public void AHeightenedDomainSpellCountsTheLevelsOnce()
    {
        var w = Make();
        const int Spell = 102, Domain = 13;                      // a first-level spell of the domain
        var src = new MemorySource("heighten");
        var text = System.Text.Encoding.Latin1.GetString(w.Resources.Read("spells", ResType.TwoDA)!).Split((char)10).Select(l => l.TrimEnd()).ToList();
        int column = text.First(l => l.Contains("MetaMagic")).Split(new[] { ' ', '	' }, StringSplitOptions.RemoveEmptyEntries).ToList().IndexOf("MetaMagic");
        int line = text.FindIndex(l => l.Split(new[] { ' ', '	' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() == $"{Spell}");
        var cells = text[line].Split(new[] { ' ', '	' }, StringSplitOptions.RemoveEmptyEntries);
        cells[column + 1] = "0x2FF";                             // it takes Heighten Spell as well
        text[line] = string.Join(' ', cells);
        src.Set(ResKey.Of("spells", ResType.TwoDA), System.Text.Encoding.Latin1.GetBytes(string.Join((char)10, text)));
        src.Set(ResKey.Of("fork_metamagic", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(
            string.Join((char)10, "2DA V2.0", "", "   Meta Feat Cost Name", $"0 {ForkMetaMagic.Heighten} 1087 1 Heighten")));
        w.Resources.AddFirst(src);
        var area = new Area { ResRef = "heighten", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        var c = Caster(w, NwRules.ClassCleric);
        c.Classes[0].Domain1 = Domain;
        w.AddToArea(c, area, new Vector3(10, 10, 0), 0);
        int meta = ForkMetaMagic.HeightenMeta(2);
        c.Classes[0].Memorized[3].Add((Spell, meta, true));
        c.DomainSlots.Add((0, 3, 0));
        var action = new CastSpellAction { Spell = Spell, Class = NwRules.ClassCleric, MetaMagic = meta, DomainLevel = 1, Target = c.Id };
        Assert.Equal(ActionStatus.InProgress, action.Step(w, c, .01f));
        c.LastSpell = action.Info;
        Assert.Equal(3, action.Info!.SpellLevel);
        Assert.Equal(1, action.Info.DomainLevel);
        Assert.Equal(10 + 3 + CreatureRules.AbilityModifier(w, c, NwRules.AbilityWis), CreatureRules.SpellSaveDC(w, c));
        action.Cancel(w, c);
    }

    [DataFact]
    public void BonusSpellsComeFromStrengthWithTheWordOfMight()
    {
        var w = Make();
        var c = Caster(w, NwRules.ClassSorcerer);
        c.Abilities[NwRules.AbilityCha] = 15;                    // 13 after the race
        c.Abilities[NwRules.AbilityStr] = 26;
        int before = CreatureRules.SpellSlots(w, c, NwRules.ClassSorcerer, 3);
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Aeshkrau;
        Assert.Equal(before + 2, CreatureRules.SpellSlots(w, c, NwRules.ClassSorcerer, 3));   // +8: (8 - 3) / 4 + 1
        c.Abilities[NwRules.AbilityCha] = 12;                    // which spells it can cast at all is still Charisma's
        Assert.Equal(0, CreatureRules.SpellSlots(w, c, NwRules.ClassSorcerer, 3));
    }

    [DataFact]
    public void APreparedSpellCastFromAGivenUpSlotStaysPrepared()
    {
        var w = Make();
        var c = Caster(w, NwRules.ClassWizard);
        c.Classes.Add(new CreatureClass { Class = NwRules.ClassSorcerer, Level = 6 });
        c.Classes[0].Memorized[3].Add((Fireball, 0, true));
        for (int i = 0; i < 10; i++) c.Classes[0].Memorized[3].Add((LightningBolt, 0, true));
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Vaulnaen;
        c.Locals.Ints[ForkRaceWords.LevelLocal] = 3;
        Ask(w, c, ForkRaceWords.Vaulnaen);
        Assert.Equal(CreatureRules.SpellSlots(w, c, NwRules.ClassSorcerer, 3) - 1, CreatureRules.SlotsLeft(w, c, 1, 3));
        var slot = SpellSlots.Find(w, c, Fireball, SpellSlots.MetaAny, -1, 0, false)!;
        SpellSlots.Spend(w, c, slot);
        Assert.True(c.Classes[0].Memorized[3][0].Ready);
        SpellSlots.Spend(w, c, slot);
        Assert.False(c.Classes[0].Memorized[3][0].Ready);
    }

    [DataFact]
    public void TurningAttemptsBuyMetamagicTheCasterHas()
    {
        var w = Make();
        var c = Caster(w, NwRules.ClassCleric);
        c.Feats.Add(NwRules.FeatTurnUndead);
        c.Feats.Add(11);                                        // Empower Spell: two levels
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Naenhoon;
        Ask(w, c, ForkRaceWords.NextMeta);
        int turns = CreatureRules.RemainingFeatUses(w, c, NwRules.FeatTurnUndead);
        Ask(w, c, ForkRaceWords.Naenhoon);
        Assert.Equal(turns - 2, CreatureRules.RemainingFeatUses(w, c, NwRules.FeatTurnUndead));
        Assert.Equal(0, ForkRaceWords.TakeMeta(w, c, CureLight, NwRules.MetaEmpower));   // has it already: kept for another
        Assert.Equal(NwRules.MetaEmpower, ForkRaceWords.TakeMeta(w, c, CureLight, 0));
        Assert.Equal(0, ForkRaceWords.TakeMeta(w, c, CureLight, 0));
        Ask(w, c, ForkRaceWords.Hoonkrau);                       // not its word
        Assert.Equal(0, ForkRaceWords.CureOrInflict(w, c, CureLight, heal: true));
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Hoonkrau;
        c.InCombat = false;
        Ask(w, c, ForkRaceWords.Hoonkrau);
        Assert.InRange(ForkRaceWords.CureOrInflict(w, c, CureLight, heal: true), 1, 8);
        Assert.Equal(0, ForkRaceWords.CureOrInflict(w, c, CureLight, heal: false));
        Assert.Equal(0, ForkRaceWords.CureOrInflict(w, c, Fireball, heal: true));
    }

    [DataFact]
    public void FightingWordsOnlyCountWhereTheBookSays()
    {
        var w = Make();
        var area = new Area { ResRef = "words", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        var c = Caster(w, NwRules.ClassSorcerer);
        var foe = Caster(w, NwRules.ClassFighter);
        w.AddToArea(c, area, new Vector3(10, 10, 0), 0);
        w.AddToArea(foe, area, new Vector3(11, 10, 0), 0);
        var rules = (CreatureCombatRules)typeof(CombatSystem).GetProperty("Creature", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w.System<CombatSystem>())!;
        var a = rules.Context(c, foe, null, false, w.System<CombatSystem>().Dice);
        var back = rules.Context(foe, c, null, false, w.System<CombatSystem>().Dice);
        c.Locals.Ints[ForkRaceWords.LevelLocal] = 2;

        int ac = rules.ArmorClass(back);
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Vaulaesh;
        Ask(w, c, ForkRaceWords.Vaulaesh);
        Assert.Equal(ac + 2, rules.ArmorClass(back));
        var unarmed = rules.Stats((Item?)null);
        Assert.Equal(0, ForkRaceWords.DamageBonus(w, rules, a, unarmed));
        c.Feats.Add(100);                                       // Weapon Focus (unarmed strike)
        Assert.Equal(2, ForkRaceWords.DamageBonus(w, rules, a, unarmed));

        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Vauluur;
        Ask(w, c, ForkRaceWords.Vauluur);
        Assert.Equal(2, ForkRaceWords.ExtraDice(w, rules, a));

        ac = rules.ArmorClass(back);
        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Aeshuur;
        back = rules.Context(foe, c, null, false, w.System<CombatSystem>().Dice);
        int plain = ForkRaceWords.DodgeAgainst(w, c, foe);
        ForkRaceWords.OnHurt(w, c, foe, sneakOrCritical: false);
        Assert.Equal(plain, ForkRaceWords.DodgeAgainst(w, c, foe));
        ForkRaceWords.OnHurt(w, c, foe, sneakOrCritical: true);
        Assert.Equal(2, ForkRaceWords.DodgeAgainst(w, c, foe));
        Assert.Equal(0, ForkRaceWords.DodgeAgainst(w, c, c));

        c.Locals.Ints[ForkRaceWords.WordsLocal] = ForkRaceWords.Uurnaen;
        c.Locals.Ints[ForkRaceWords.EmptyKept] = 1 << 2;
        Assert.Equal(2, ForkRaceWords.AttackBonus(w, rules, a));
        c.Locals.Ints[ForkRaceWords.EmptyKept] = 1 << 3;         // only a 1st- or 2nd-level slot
        Assert.Equal(0, ForkRaceWords.AttackBonus(w, rules, a));
    }

    [DataFact]
    public void MeditationsLendMetamagicAFewTimesADayAndCounterWithHigherSpells()
    {
        var w = Make();
        var c = Caster(w, NwRules.ClassSorcerer);
        c.Classes[0].KnownSpells[3].Add(Fireball);
        c.Locals.Ints[ForkRaceFeats.MeditationMeta] = NwRules.MetaEmpower;
        c.Locals.Ints[ForkRaceFeats.MeditationUses] = c.Locals.Ints[ForkRaceFeats.MeditationLeft] = 1;
        Assert.False(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaEmpower));
        ForkRaceFeats.SpendMeditation(w, c, NwRules.MetaSilent);   // another metamagic
        Assert.False(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaEmpower));
        ForkRaceFeats.SpendMeditation(w, c, NwRules.MetaEmpower);
        Assert.True(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaEmpower));
        c.Feats.Add(11);                                        // its own feat has no limit
        Assert.False(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaEmpower));
        c.Feats.Remove(11);
        c.Locals.Ints[ForkRaceFeats.MeditatedLocal] = 1;
        CreatureRules.Rest(w, c);                               // a new meditation may be chosen, the old one's uses stay spent
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault(ForkRaceFeats.MeditatedLocal));
        Assert.True(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaEmpower));

        Assert.Null(ForkRaceFeats.Counter(w, c, MagicMissile, 1));  // not this meditation
        c.Locals.Ints[ForkRaceFeats.CounterUses] = c.Locals.Ints[ForkRaceFeats.CounterLeft] = 1;
        Assert.Null(ForkRaceFeats.Counter(w, c, Fireball, 3));      // only a higher level
        Assert.Equal(3, ForkRaceFeats.Counter(w, c, MagicMissile, 1)!.SlotLevel);   // both evocations
        Assert.Null(ForkRaceFeats.Counter(w, c, MagicMissile, 1));  // once a day here
        CreatureRules.Rest(w, c);
        Assert.Null(ForkRaceFeats.Counter(w, c, MagicMissile, 1));
    }

    [DataFact]
    public void AMeditationThatLendsSeveralMetamagicsLimitsEachOne()
    {
        var w = Make();
        var c = Caster(w, NwRules.ClassSorcerer);
        c.Locals.Ints[ForkRaceFeats.MeditationMeta] = NwRules.MetaEmpower | NwRules.MetaSilent;
        c.Locals.Ints[ForkRaceFeats.MeditationUses] = c.Locals.Ints[ForkRaceFeats.MeditationLeft] = 1;
        ForkRaceFeats.SpendMeditation(w, c, NwRules.MetaStill);      // not one of them
        Assert.False(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaSilent));
        ForkRaceFeats.SpendMeditation(w, c, NwRules.MetaEmpower);
        Assert.True(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaEmpower));
        Assert.True(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaSilent));
        Assert.True(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaEmpower | NwRules.MetaSilent));
        Assert.False(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaStill));
        c.Feats.Add(11);                                             // Empower by its own feat: only Silent is still lent
        Assert.False(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaEmpower));
        Assert.True(ForkRaceFeats.MeditationSpent(w, c, NwRules.MetaEmpower | NwRules.MetaSilent));
    }

    [DataFact]
    public void DevilTouchedFeatsCountEachOther()
    {
        var w = Make();
        var c = Caster(w, NwRules.ClassFighter);
        int hp = CreatureRules.HitPointBonus(w, c), intimidate = CreatureRules.SkillRank(w, c, 24);
        c.Feats.Add(Favor);
        Assert.Equal(1, CreatureRules.MaxFeatUses(w, c, Favor));
        c.Feats.Add(Stamina);
        Assert.Equal(2, CreatureRules.MaxFeatUses(w, c, Favor));
        Assert.Equal(1, CreatureRules.MaxFeatUses(w, c, Stamina));
        Assert.Equal(hp + 4, CreatureRules.HitPointBonus(w, c));
        c.Feats.Add(Flesh);
        Assert.Equal(hp + 6, CreatureRules.HitPointBonus(w, c));
        Assert.Equal(1, ForkRaceFeats.NaturalArmor(w, c));        // half of three
        Assert.Equal(intimidate + 1, CreatureRules.SkillRank(w, c, 24));
        int feet = CreatureRules.DarkvisionFeetOf(w, c);
        c.Feats.Add(Sight);
        Assert.Equal(feet + 60, CreatureRules.DarkvisionFeetOf(w, c));
        Assert.Equal(0, CreatureRules.BlindsightFeet(w, c));
        c.Effects.Add(new OpenWinter.Game.Scripting.Effect { Tag = ForkRaceFeats.BlindsightTag });
        Assert.Equal(30, CreatureRules.BlindsightFeet(w, c));
        var good = Caster(w, NwRules.ClassPaladin);
        good.GoodEvil = 100;
        Assert.Equal(-2, ForkRaceFeats.SkillVersus(w, c, good, 12));
        good.GoodEvil = 0;
        Assert.Equal(0, ForkRaceFeats.SkillVersus(w, c, good, 12));
        c.Locals.Ints[ForkRaceFeats.FavorLocal] = ForkRaceFeats.FavorSave;
        Assert.Equal(0, ForkRaceFeats.TakeFavor(w, c, ForkRaceFeats.FavorAttack));
        Assert.Equal(2, ForkRaceFeats.TakeFavor(w, c, ForkRaceFeats.FavorSave));
        Assert.Equal(0, ForkRaceFeats.TakeFavor(w, c, ForkRaceFeats.FavorSave));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(hp, CreatureRules.HitPointBonus(w, c));
    }
}
