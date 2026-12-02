using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using Xunit;
using S = OpenWinter.Game.Rules.ForkSpellthief;

namespace OpenWinter.Tests;

/// <summary>The Spellthief (Complete Adventurer): what a sneak attack steals, and what is done with it.</summary>
public class ForkSpellthiefTests
{
    const int MagicMissile = 107, MageArmor = 102, Fireball = 58, Sorcerer = 9, Wizard = 10, Bard = 1, Rogue = 8;
    const int Fire = 256, Cold = 32;

    /// <summary>A rogue of <paramref name="level"/> with every Spellthief feat (her hit dice then count as the class level).</summary>
    static (ModuleTransitionTests.Fixture F, Creature Pc, World W) Setup(int level, bool withClass = false)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Thief");
        var w = f.Server.World;
        var source = new MemorySource("spellthief");
        void Table(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\n\n" + text));
        Table("fork_abiluses", $"   Feat Base Ability\n0  {S.FeatDetectMagic} 0 5\n1  {S.FeatArcaneSight} 0 5\n");
        int cls = Rogue;
        if (withClass)
        {
            // The class as a copy of the bard's row (a spontaneous arcane caster) under its own label.
            var t = w.Resources.TwoDA("classes");
            var sb = new StringBuilder("   " + string.Join(" ", t.Columns) + "\n");
            string Cell(string v) => v.Length == 0 ? "****" : v.Contains(' ') ? "\"" + v + "\"" : v;
            for (int r = 0; r <= t.RowCount; r++)
            {
                int from = r == t.RowCount ? Bard : r;
                sb.Append(r);
                foreach (string col in t.Columns)
                    sb.Append(' ').Append(r == t.RowCount && col == "Label" ? S.ClassLabel : Cell(t.Get(from, col)));
                sb.Append('\n');
            }
            cls = t.RowCount;
            Table("classes", sb.ToString());
        }
        {
            // Detect magic and arcane sight are by the day in feat.2da; fork_abiluses then makes it the Charisma bonus.
            var t = w.Resources.TwoDA("feat");
            var sb = new StringBuilder("   " + string.Join(" ", t.Columns) + "\n");
            string Cell(string v) => v.Length == 0 ? "****" : v.Contains(' ') ? "\"" + v + "\"" : v;
            for (int r = 0; r <= S.FeatDiscover; r++)
            {
                sb.Append(r);
                bool daily = r == S.FeatDetectMagic || r == S.FeatArcaneSight;
                foreach (string col in t.Columns)
                    sb.Append(' ').Append(daily && col == "USESPERDAY" ? "1" : r < t.RowCount ? Cell(t.Get(r, col)) : "****");
                sb.Append('\n');
            }
            Table("feat", sb.ToString());
        }
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = cls, Level = level });
        pc.Race = 6;   // human: Charisma 14 is +2
        pc.Abilities[5] = 14;
        pc.Feats.AddRange(Enumerable.Range(S.FeatStealSpell, S.FeatDiscover - S.FeatStealSpell + 1));
        return (f, pc, w);
    }

    static void Run(ModuleTransitionTests.Fixture fx, float seconds)
    {
        for (int i = 0; i < (int)(seconds * GameServer.TickRate); i++) fx.Server.Tick(1f / GameServer.TickRate);
    }

    static Creature Npc(World w, Creature near, int cls, int level, int cha = 16)
    {
        var c = w.Creatures.FromTemplate(new GffStruct());
        c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        c.Race = 6;
        c.Abilities[3] = 16; c.Abilities[5] = cha;
        c.MaxHitPoints = c.CurrentHitPoints = 100;
        c.Faction = near.Faction;
        w.Register(c);
        CreatureRules.EnsureInit(w, c);
        w.AddToArea(c, near.Area!, near.Position + new Vector3(1, 0, 0), 0);
        return c;
    }

    [Fact]
    public void TheClassTableIsTheBooks()
    {
        Assert.Equal([1, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 9], Enumerable.Range(1, 20).Select(S.MaxStolenLevel));
        Assert.Equal(10, S.ResistanceAmount(3));
        Assert.Equal(10, S.ResistanceAmount(10));
        Assert.Equal(20, S.ResistanceAmount(11));
        Assert.Equal(30, S.ResistanceAmount(19));
    }

    [DataFact]
    public void SpellgraceAddsToSavesAgainstSpells()
    {
        var (fx, pc, w) = Setup(2); using var _ = fx;
        Assert.Equal(1, S.Spellgrace(w, pc));
        int with = CreatureRules.SpellSaveBonus(w, pc, MagicMissile);
        pc.Feats.Remove(S.FeatSpellgrace);
        Assert.Equal(0, S.Spellgrace(w, pc));
        Assert.Equal(with - 1, CreatureRules.SpellSaveBonus(w, pc, MagicMissile));
        pc.Feats.Add(S.FeatSpellgrace);
        pc.Classes[0].Level = 11; Assert.Equal(2, S.Spellgrace(w, pc));
        pc.Classes[0].Level = 20; Assert.Equal(3, S.Spellgrace(w, pc));
    }

    [DataFact]
    public void AStolenPreparedSpellLeavesItsSlotAndIsHeldForAnHour()
    {
        var (fx, pc, w) = Setup(5); using var _ = fx;
        var wizard = Npc(w, pc, Wizard, 9);
        var book = wizard.Classes[0];
        book.Memorized[1].Add((MagicMissile, NwRules.MetaNone, true));
        book.Memorized[3].Add((Fireball, NwRules.MetaNone, true));          // 3rd level: out of a 5th-level thief's reach
        Assert.True(S.StealSpell(w, pc, wizard));
        Assert.False(book.Memorized[1][0].Ready);
        Assert.True(book.Memorized[3][0].Ready);
        var held = Assert.Single(S.Held(w, pc));
        Assert.Equal((MagicMissile, 1, 0), (held.Spell, held.Level, held.Kind));
        Assert.Equal(wizard.Id, held.From);
        Assert.Equal(SpellSlots.ClassCasterLevel(w, wizard, Wizard), held.CasterLevel);
        Assert.Equal(10 + 1 + 3, held.Dc);                                   // the wizard's Intelligence 16
        Assert.True(held.End > w.Time + 59);
        Assert.False(S.StealSpell(w, pc, wizard));                           // nothing left she can reach

        // The locals the class panel reads.
        Assert.Equal(1, pc.Locals.Ints["OW_STH_N"]);
        Assert.Equal(MagicMissile, pc.Locals.Ints["OW_STH_0_SPELL"]);
        Assert.Equal(wizard.Id, pc.Locals.Objects["OW_STH_0_FROM"]);

        pc.Locals.Floats["OW_STH_0_END"] = 0;                                // its hour is over
        Assert.Empty(S.Held(w, pc));
        Assert.Equal(0, pc.Locals.Ints["OW_STH_N"]);
    }

    [DataFact]
    public void ASpontaneousCasterLosesASlotAndTheSpellForAMinute()
    {
        var (fx, pc, w) = Setup(5); using var _ = fx;
        var sorcerer = Npc(w, pc, Sorcerer, 6);
        sorcerer.Classes[0].KnownSpells[1].Add(MagicMissile);
        sorcerer.Classes[0].KnownSpells[1].Add(MageArmor);
        int before = CreatureRules.SlotsLeft(w, sorcerer, 0, 1);
        Assert.True(before > 0);
        pc.Locals.Ints[S.WantLocal] = MageArmor;                             // the spell she names
        Assert.True(S.StealSpell(w, pc, sorcerer));
        Assert.Equal(MageArmor, S.Held(w, pc)[0].Spell);
        Assert.Equal(before - 1, CreatureRules.SlotsLeft(w, sorcerer, 0, 1));
        Assert.True(S.KnownSpellLocked(w, sorcerer, MageArmor));
        Assert.False(S.KnownSpellLocked(w, sorcerer, MagicMissile));
        Assert.Null(SpellSlots.Find(w, sorcerer, MageArmor, NwRules.MetaNone, Sorcerer, 0, false));
        Assert.NotNull(SpellSlots.Find(w, sorcerer, MagicMissile, NwRules.MetaNone, Sorcerer, 0, false));
        Assert.Contains(MagicMissile, S.Seen(pc));                           // Discover Spells: what else she knows at that level
    }

    [DataFact]
    public void HeldSpellsCannotPassTheClassLevelInSpellLevels()
    {
        var (fx, pc, w) = Setup(2); using var _ = fx;
        var wizard = Npc(w, pc, Wizard, 9);
        for (int i = 0; i < 3; i++) wizard.Classes[0].Memorized[1].Add((MagicMissile, NwRules.MetaNone, true));
        Assert.True(S.StealSpell(w, pc, wizard));
        Assert.True(S.StealSpell(w, pc, wizard));
        Assert.True(S.StealSpell(w, pc, wizard));
        // Two levels of spells at 2nd level: she has to choose which to give up before she can use any.
        Assert.Equal([1, 2, 3], S.Held(w, pc).Select(s => s.Id).Order());
        Assert.True(S.Over(w, pc));
        Assert.Equal(1, pc.Locals.Ints[S.OverLocal]);
        Assert.False(S.CastStolen(w, pc, 1, wizard.Id, new Location()));
        Assert.DoesNotContain(S.SubOptions(w, pc, S.FeatCastStolen), o => o.Id >= S.SubStolen);
        S.Use(w, pc, S.FeatCastStolen, S.SubGiveUp + 2, GameObject.InvalidId, new Location());
        Assert.Equal([1, 3], S.Held(w, pc).Select(s => s.Id).Order());
        Assert.False(S.Over(w, pc));
        Assert.False(pc.Locals.Ints.ContainsKey(S.OverLocal));
    }

    [DataFact]
    public void TheChosenStealCostsSneakDice()
    {
        var (fx, pc, w) = Setup(15); using var _ = fx;
        var target = Npc(w, pc, Wizard, 5);
        Assert.Equal((0, 0), S.Armed(w, pc, target, 4));
        var here = new Location();
        Assert.True(S.Use(w, pc, S.FeatStealEffect, 0, GameObject.InvalidId, here));
        Assert.Equal(S.ModeEffect, pc.Locals.Ints[S.ModeLocal]);
        Assert.Equal((S.ModeEffect, 1), S.Armed(w, pc, target, 4));
        Assert.Equal((0, 0), S.Armed(w, pc, pc, 4));
        Assert.True(S.Use(w, pc, S.FeatStealEffect, 0, GameObject.InvalidId, here));   // again: off
        Assert.Equal((0, 0), S.Armed(w, pc, target, 4));
        S.Use(w, pc, S.FeatStealSr, 0, GameObject.InvalidId, here);
        Assert.Equal((S.ModeSr, 3), S.Armed(w, pc, target, 4));
        Assert.Equal((0, 0), S.Armed(w, pc, target, 2));                     // not enough dice to give up
        S.Use(w, pc, S.FeatStealResistance, S.SubEnergy + Cold, GameObject.InvalidId, here);
        Assert.Equal(Cold, pc.Locals.Ints[S.EnergyLocal]);
        Assert.Equal((S.ModeResistance, 1), S.Armed(w, pc, target, 4));
        pc.Feats.Remove(S.FeatStealResistance);
        Assert.Equal((0, 0), S.Armed(w, pc, target, 4));
        Assert.False(S.Use(w, pc, 1, 0, GameObject.InvalidId, here));        // not a Spellthief feat
    }

    [DataFact]
    public void AWillingCreatureGivesASpellAtATouch()
    {
        var (fx, pc, w) = Setup(5); using var _ = fx;
        var friend = Npc(w, pc, Wizard, 5);
        friend.Classes[0].Memorized[1].Add((MageArmor, NwRules.MetaNone, true));
        Assert.True(S.Use(w, pc, S.FeatStealSpell, S.SubSpell, friend.Id, new Location()));
        Assert.Empty(S.Held(w, pc));                                         // not willing: the next sneak attack is set up instead
        Assert.Equal(S.ModeSpell, pc.Locals.Ints[S.ModeLocal]);
        pc.Locals.Ints[S.ModeLocal] = S.ModeNone;
        friend.Master = pc.Id;
        Assert.Equal(OpenWinter.Game.Combat.TurnEconomy.Standard, S.TurnCost(w, pc, S.FeatStealSpell, S.SubSpell, friend));
        Assert.True(S.Use(w, pc, S.FeatStealSpell, S.SubSpell, friend.Id, new Location()));
        Run(fx, 3);
        Assert.Equal(MageArmor, Assert.Single(S.Held(w, pc)).Spell);
        Assert.Equal(S.ModeNone, pc.Locals.Ints.GetValueOrDefault(S.ModeLocal));
    }

    [DataFact]
    public void AStolenSpellEffectMovesToTheThiefAndWhatIsLeftGoesBack()
    {
        var (fx, pc, w) = Setup(2); using var _ = fx;
        void Run(float seconds) { for (int i = 0; i < (int)(seconds * GameServer.TickRate); i++) fx.Server.Tick(1f / GameServer.TickRate); }
        var target = Npc(w, pc, Wizard, 5);
        var k = EffectConstants.Of(w);
        var effects = w.System<EffectSystem>();
        Effect Ward(int casterLevel) { var e = new Effect { Type = k.DamageResistance, SubType = k.Magical, SpellId = MageArmor, CasterLevel = casterLevel, Creator = target.Id }; e.Ints[0] = Fire; e.Ints[1] = 10; return e; }
        effects.Apply(Ward(9), k.Temporary, target, 600);
        Assert.False(S.StealEffect(w, pc, target));                          // caster level 9 > class level 2 + Charisma 2
        effects.RemoveWhere(target, e => e.SpellId == MageArmor);
        effects.Apply(Ward(4), k.Temporary, target, 600);
        Assert.True(S.StealEffect(w, pc, target));
        Assert.DoesNotContain(target.Effects, e => e.SpellId == MageArmor);
        Assert.Contains(pc.Effects, e => e.SpellId == MageArmor && e.Tag == S.EffectTag);
        Assert.Equal(MageArmor, pc.Locals.Ints[S.FxSpellLocal]);
        Assert.Equal(target.Id, pc.Locals.Objects[S.FxFromLocal]);
        Run(121);                                                            // a minute per class level
        Assert.DoesNotContain(pc.Effects, e => e.SpellId == MageArmor);
        Assert.Contains(target.Effects, e => e.SpellId == MageArmor);
    }

    [DataFact]
    public void StolenEnergyResistanceIsLostByTheTarget()
    {
        var (fx, pc, w) = Setup(11); using var _ = fx;
        var target = Npc(w, pc, Wizard, 5);
        Assert.False(S.StealResistance(w, pc, target));
        var k = EffectConstants.Of(w);
        var ward = new Effect { Type = k.DamageResistance, SubType = k.Magical, Creator = target.Id };
        ward.Ints[0] = Fire; ward.Ints[1] = 30;
        w.System<EffectSystem>().Apply(ward, k.Permanent, target, 0);
        Assert.True(S.StealResistance(w, pc, target));
        Assert.Equal(20, S.ResistanceLoss(w, target, Fire));
        Assert.Equal(0, S.ResistanceLoss(w, target, Cold));
        var mine = Assert.Single(pc.Effects, e => e.Tag == S.ResistTag);
        Assert.Equal((Fire, 20), (mine.Ints[0], mine.Ints[1]));
        Assert.Equal((Fire, 20), (pc.Locals.Ints[S.ResTypeLocal], pc.Locals.Ints[S.ResAmountLocal]));
        Assert.False(S.StealResistance(w, pc, target));                      // a type she holds can't be taken again
        ward = new Effect { Type = k.DamageResistance, SubType = k.Magical, Creator = target.Id, SpellId = MageArmor };
        ward.Ints[0] = Cold; ward.Ints[1] = 10;
        w.System<EffectSystem>().Apply(ward, k.Temporary, target, 30);
        Assert.True(S.StealResistance(w, pc, target));                       // another type can, and both are held at once
        Assert.Equal(20, S.ResistanceLoss(w, target, Cold));
        Assert.Equal(2, pc.Effects.Count(e => e.Tag == S.ResistTag));
        Assert.True(pc.Locals.Floats[S.ResEndLocal] <= w.Time + 30.1);       // no longer than the spell it comes from
        w.System<EffectSystem>().RemoveWhere(target, e => e.SpellId == MageArmor);
        Run(fx, 2.5f);
        Assert.Single(pc.Effects, e => e.Tag == S.ResistTag);                // the spell was ended: the stolen resistance with it
        Assert.Equal(0, S.ResistanceLoss(w, target, Cold));
        target.Locals.Floats[S.LossPrefix + Fire + S.LossEnd] = 0;           // the minute is over
        Assert.Equal(0, S.ResistanceLoss(w, target, Fire));
    }

    [DataFact]
    public void AStolenSpellLikeAbilityIsTheThiefsForAMinute()
    {
        var (fx, pc, w) = Setup(6); using var _ = fx;
        var target = Npc(w, pc, Wizard, 5);
        target.SpellAbilities.Add(new SpellAbility { Spell = Fireball, CasterLevel = 7 });      // 3rd level: needs class level 9
        target.SpellAbilities.Add(new SpellAbility { Spell = MagicMissile, CasterLevel = 7 });
        Assert.True(S.StealSla(w, pc, target));
        Assert.True(target.SpellAbilities[0].Ready);
        Assert.False(target.SpellAbilities[1].Ready);
        var held = Assert.Single(S.Held(w, pc));
        Assert.Equal((MagicMissile, 1, 7), (held.Spell, held.Kind, held.CasterLevel));
        Assert.True(held.End <= w.Time + 60.01);
        Assert.False(S.StealSla(w, pc, target));
        Run(fx, 61);                                                         // unused: it goes back
        Assert.Empty(S.Held(w, pc));
        Assert.True(target.SpellAbilities[1].Ready);
    }

    [DataFact]
    public void AStolenSpellLikeAbilityThatWasUsedStaysSpent()
    {
        var (fx, pc, w) = Setup(6); using var _ = fx;
        var target = Npc(w, pc, Wizard, 5);
        for (int i = 0; i < 2; i++) target.SpellAbilities.Add(new SpellAbility { Spell = MagicMissile, CasterLevel = 7 });
        Assert.True(S.StealSla(w, pc, target));
        Assert.All(target.SpellAbilities, a => Assert.False(a.Ready));       // its owner can't use it at all meanwhile
        var held = S.Take(w, pc, S.Held(w, pc)[0].Id)!;
        S.AbilityUsed(w, pc, held);
        Assert.Equal([false, true], target.SpellAbilities.Select(a => a.Ready));
        Run(fx, 61);
        Assert.Equal([false, true], target.SpellAbilities.Select(a => a.Ready));
    }

    [DataFact]
    public void TheWishCanNameTheMetamagicASpellIsPreparedWith()
    {
        var (fx, pc, w) = Setup(9); using var _ = fx;
        var wizard = Npc(w, pc, Wizard, 9);
        var book = wizard.Classes[0];
        for (int i = 0; i < 5; i++) book.Memorized[1].Add((MagicMissile, NwRules.MetaNone, true));
        book.Memorized[3].Add((MagicMissile, NwRules.MetaEmpower, true));
        pc.Locals.Ints[S.WantLocal] = MagicMissile;
        S.Use(w, pc, S.FeatStealSpell, S.SubMeta | NwRules.MetaEmpower, GameObject.InvalidId, new Location());
        Assert.Equal(NwRules.MetaEmpower, pc.Locals.Ints[S.WantMetaLocal]);
        Assert.True(S.StealSpell(w, pc, wizard));
        Assert.False(book.Memorized[3][0].Ready);
        var held = Assert.Single(S.Held(w, pc));
        Assert.Equal((3, 1, NwRules.MetaEmpower), (held.Level, held.SpellLevel, held.Meta));
        Assert.Equal(10 + 1 + 3, held.Dc);                                   // the spell's own level, not its slot's
    }

    [DataFact]
    public void ASpellThatCannotAffectTheThiefIsOnlySuppressed()
    {
        var (fx, pc, w) = Setup(2); using var _ = fx;
        var target = Npc(w, pc, Wizard, 5);
        var k = EffectConstants.Of(w);
        var t = SpellTable.Table(w);
        int hold = Enumerable.Range(0, t.RowCount).First(i => t.Get(i, "Label").Replace("_", "").Equals("HoldAnimal", StringComparison.OrdinalIgnoreCase));
        var e = new Effect { Type = k.DamageResistance, SubType = k.Magical, SpellId = hold, CasterLevel = 2, Creator = target.Id };
        e.Ints[0] = Fire; e.Ints[1] = 5;
        w.System<EffectSystem>().Apply(e, k.Temporary, target, 600);
        Assert.True(S.StealEffect(w, pc, target));
        Assert.DoesNotContain(target.Effects, x => x.SpellId == hold);
        Assert.DoesNotContain(pc.Effects, x => x.SpellId == hold);
        Run(fx, 121);
        Assert.Contains(target.Effects, x => x.SpellId == hold);
    }

    [DataFact]
    public void AnEffectEndedOnTheThiefDoesNotGoBack()
    {
        var (fx, pc, w) = Setup(2); using var _ = fx;
        var target = Npc(w, pc, Wizard, 5);
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.DamageResistance, SubType = k.Magical, SpellId = MageArmor, CasterLevel = 2, Creator = target.Id };
        e.Ints[0] = Fire; e.Ints[1] = 5;
        w.System<EffectSystem>().Apply(e, k.Temporary, target, 600);
        Assert.True(S.StealEffect(w, pc, target));
        w.System<EffectSystem>().RemoveWhere(pc, x => x.Tag == S.EffectTag);   // dispelled
        Run(fx, 121);
        Assert.DoesNotContain(target.Effects, x => x.SpellId == MageArmor);
    }

    [DataFact]
    public void SneakDiceStackWithAnotherClasss()
    {
        var (fx, pc, w) = Setup(5, withClass: true); using var _ = fx;
        Assert.Equal(2, S.SneakDice(w, pc, 2));                              // one class: the feat's own dice
        pc.Classes.Add(new CreatureClass { Class = Rogue, Level = 3 });
        Assert.Equal(2 + 2, S.SneakDice(w, pc, 2));                          // Spellthief 5 (2d6) + rogue 3 (2d6)
        pc.Classes[1].Class = Wizard;
        Assert.Equal(2, S.SneakDice(w, pc, 2));
    }

    [DataFact]
    public void StolenSpellResistanceIsNoMoreThanTheTargetHad()
    {
        var (fx, pc, w) = Setup(15); using var _ = fx;
        var target = Npc(w, pc, Wizard, 5);
        Assert.False(S.StealSr(w, pc, target));
        var k = EffectConstants.Of(w);
        var sr = new Effect { Type = NwRules.EffectSpellResistanceIncrease, SubType = k.Magical, Creator = target.Id };
        sr.Ints[0] = 18;
        w.System<EffectSystem>().Apply(sr, k.Permanent, target, 0);
        Assert.Equal(18, CreatureRules.SpellResistance(w, target));
        Assert.True(S.StealSr(w, pc, target));
        Assert.Equal(13, CreatureRules.SpellResistance(w, target));
        Assert.Equal(18, CreatureRules.SpellResistance(w, pc));              // 5 + 15, capped at what it had
        Assert.Equal(18, pc.Locals.Ints[S.SrAmountLocal]);
        Assert.False(S.StealSr(w, pc, target));                              // not twice
        pc.Locals.Ints[S.ModeLocal] = S.ModeSr;
        Assert.Equal((0, 0), S.Armed(w, pc, target, 5));                     // and no dice are given up for nothing
    }

    [DataFact]
    public void ASpellSavedAgainstIsAbsorbed()
    {
        var (fx, pc, w) = Setup(20); using var _ = fx;
        var caster = Npc(w, pc, Wizard, 1);
        SpellCastInfo Cast(int spell, int level, int cls = Wizard, int feat = -1) => new()
        {
            SpellId = spell, CasterLevel = 1, MetaMagic = NwRules.MetaNone, Target = pc.Id, TargetLocation = pc.Location,
            ClassType = cls, SpellLevel = level, FeatId = feat, SaveDC = 14, CastItem = GameObject.InvalidId,
        };
        caster.LastSpell = Cast(MagicMissile, 1, NwRules.ClassInvalid);
        Assert.False(S.Absorb(w, pc, caster, MagicMissile));                 // a spell-like ability
        caster.LastSpell = Cast(MagicMissile, 1);
        Assert.False(S.Absorb(w, pc, caster, Fireball));                     // not the spell being saved against
        Assert.True(S.Absorb(w, pc, caster, MagicMissile));                  // d20 + 20 always beats 10 + 1
        var held = Assert.Single(S.Held(w, pc));
        Assert.Equal((MagicMissile, 1, 1, 14), (held.Spell, held.Level, held.CasterLevel, held.Dc));
        // The whole of it has no effect on her.
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.DamageResistance, SubType = k.Magical, SpellId = MagicMissile, Creator = caster.Id, SpellCast = caster.LastSpell };
        e.Ints[0] = Fire; e.Ints[1] = 5;
        Assert.True(S.Absorbed(pc, e));
        Assert.False(S.Absorbed(caster, e));
        w.System<EffectSystem>().Apply(e, k.Temporary, pc, 60);
        Assert.DoesNotContain(pc.Effects, x => x.SpellId == MagicMissile);
        caster.LastSpell = Cast(Fireball, 3);
        Assert.False(S.Absorb(w, pc, caster, Fireball));                     // an area spell isn't aimed at her
        caster.LastSpell = Cast(MagicMissile, 1);
        S.Use(w, pc, S.FeatAbsorb, 0, GameObject.InvalidId, new Location());  // she may choose not to
        Assert.False(S.Absorb(w, pc, caster, MagicMissile));
        S.Use(w, pc, S.FeatAbsorb, 0, GameObject.InvalidId, new Location());
        pc.Classes[0].Level = 1;
        caster.LastSpell = Cast(MagicMissile, 3);
        Assert.False(S.Absorb(w, pc, caster, MagicMissile));                 // too high a level for her
    }

    [DataFact]
    public void StolenEnergyPaysForTheClassesOwnSpells()
    {
        var (fx, pc, w) = Setup(6, withClass: true); using var _ = fx;
        int cls = S.Class(w);
        Assert.True(cls > 0);
        Assert.Equal(6, S.Level(w, pc));
        CreatureRules.EnsureInit(w, pc);
        pc.Classes[0].KnownSpells[1].Add(MageArmor);
        var wizard = Npc(w, pc, Wizard, 9);
        wizard.Classes[0].Memorized[2].Add((MagicMissile, NwRules.MetaNone, true));   // any spell sitting in a 2nd-level slot
        Assert.Null(S.Fuel(w, pc, cls, 1, outOfSlots: true));
        Assert.True(S.StealSpell(w, pc, wizard));
        Assert.Null(S.Fuel(w, pc, cls, 1, outOfSlots: false));               // her own slots first unless she says otherwise
        Assert.Null(S.Fuel(w, pc, Wizard, 1, outOfSlots: true));             // another class's spells aren't paid this way
        Assert.NotNull(S.Fuel(w, pc, cls, 2, outOfSlots: true));             // it was in a 2nd-level slot
        Assert.Null(S.Fuel(w, pc, cls, 3, outOfSlots: true));                // and can't pay for a higher one
        var fuel = S.Fuel(w, pc, cls, 1, outOfSlots: true);
        Assert.NotNull(fuel);

        for (int l = 0; l <= 9; l++) pc.SpellSlotsLeft[(0, l)] = 0;          // out of her own slots
        var slot = SpellSlots.Find(w, pc, MageArmor, NwRules.MetaNone, cls, 0, false);
        Assert.NotNull(slot);
        Assert.Equal(fuel!.Id, slot!.Stolen?.Id);
        SpellSlots.Spend(w, pc, slot);
        Assert.Empty(S.Held(w, pc));
        Assert.Null(SpellSlots.Find(w, pc, MageArmor, NwRules.MetaNone, cls, 0, false));

        S.Use(w, pc, S.FeatCastStolen, S.SubOption | S.OptionFuel, GameObject.InvalidId, new Location());
        Assert.Equal(1, pc.Locals.Ints[S.FuelLocal]);
    }

    [DataFact]
    public void LightArmourDoesNotSpoilTheClassesSpells()
    {
        var (fx, pc, w) = Setup(6, withClass: true); using var _ = fx;
        int cls = S.Class(w);
        foreach (var slot in pc.Equipment.Keys.ToList()) pc.Equipment.Remove(slot);
        Assert.True(S.IgnoresArmourFailure(w, pc, cls));
        Assert.False(S.IgnoresArmourFailure(w, pc, Wizard));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.True(S.IgnoresArmourFailure(w, pc, cls));                     // both rule sets
    }

    [DataFact]
    public void TheMenusOfferWhatIsHeldAndTheChoices()
    {
        var (fx, pc, w) = Setup(9); using var _ = fx;
        var wizard = Npc(w, pc, Wizard, 9);
        wizard.Classes[0].Memorized[1].Add((MagicMissile, NwRules.MetaNone, true));
        wizard.Classes[0].Memorized[1].Add((MageArmor, NwRules.MetaNone, true));
        pc.Locals.Ints[S.WantLocal] = MagicMissile;
        Assert.True(S.StealSpell(w, pc, wizard));
        int id = S.Held(w, pc)[0].Id;
        var cast = S.SubOptions(w, pc, S.FeatCastStolen);
        Assert.Equal([S.SubStolen + id, S.SubOption | S.OptionFuel, S.SubGiveUp + id, S.SubOption | S.OptionDrop], cast.Select(o => o.Id));
        Assert.Equal(MagicMissile, cast[0].Spell);
        var steal = S.SubOptions(w, pc, S.FeatStealSpell);
        Assert.Equal(S.SubSpell, steal[0].Id);
        Assert.Contains(steal, o => o.Id == S.SubSpell + MageArmor);         // seen by Discover Spells
        Assert.Equal(6, S.SubOptions(w, pc, S.FeatStealResistance).Count);

        Assert.NotNull(S.Take(w, pc, id));
        Assert.Null(S.Take(w, pc, id));
        Assert.Empty(S.Held(w, pc));
        S.Use(w, pc, S.FeatStealSpell, S.SubSpell + MageArmor, GameObject.InvalidId, new Location());
        Assert.Equal(MageArmor, pc.Locals.Ints[S.WantLocal]);
        Assert.Equal(S.ModeSpell, pc.Locals.Ints[S.ModeLocal]);
    }

    [DataFact]
    public void DetectMagicAndArcaneSightAreUsedByTheDay()
    {
        var (fx, pc, w) = Setup(9); using var _ = fx;
        int uses = CreatureRules.RemainingFeatUses(w, pc, S.FeatDetectMagic);
        Assert.Equal(2, uses);                                               // Charisma 14
        S.Use(w, pc, S.FeatDetectMagic, 0, GameObject.InvalidId, new Location());
        Run(fx, 1);                                                          // a standard action
        Assert.Equal(1, CreatureRules.RemainingFeatUses(w, pc, S.FeatDetectMagic));
        Assert.True(S.Running(w, pc, S.FeatDetectMagic));
        S.Use(w, pc, S.FeatDetectMagic, 0, GameObject.InvalidId, new Location());     // again: she stops
        Assert.False(S.Running(w, pc, S.FeatDetectMagic));
        Assert.Equal(1, CreatureRules.RemainingFeatUses(w, pc, S.FeatDetectMagic));
        S.Use(w, pc, S.FeatDetectMagic, 0, GameObject.InvalidId, new Location());
        Run(fx, 1);
        Assert.Equal(0, CreatureRules.RemainingFeatUses(w, pc, S.FeatDetectMagic));
        pc.Classes[0].Level = 1;
        S.TookDamage(w, pc, 200);                                            // Concentration 10 + damage
        Assert.False(S.Running(w, pc, S.FeatDetectMagic));
        pc.Classes[0].Level = 9;
        S.Use(w, pc, S.FeatArcaneSight, 0, GameObject.InvalidId, new Location());
        Assert.Equal(1, CreatureRules.RemainingFeatUses(w, pc, S.FeatArcaneSight));
        Assert.True(pc.Locals.Floats["OW_STH_SIGHT_END"] > w.Time + 500);    // a minute per level
        S.Use(w, pc, S.FeatArcaneSight, 0, GameObject.InvalidId, new Location());
        Assert.Equal(1, CreatureRules.RemainingFeatUses(w, pc, S.FeatArcaneSight));   // looking again while it lasts is free
        w.System<EffectSystem>().RemoveWhere(pc, e => e.Tag == S.SightTag);  // dispelled
        Run(fx, 7);
        Assert.False(S.Running(w, pc, S.FeatArcaneSight));
        Assert.False(pc.Locals.Floats.ContainsKey(S.SightEndLocal));
    }

    [DataFact]
    public void AtTwentiethLevelStolenEnergyIsUsedAsAnImmediateAction()
    {
        var (fx, pc, w) = Setup(19); using var _ = fx;
        var wizard = Npc(w, pc, Wizard, 9);
        wizard.Classes[0].Memorized[1].Add((MageArmor, NwRules.MetaNone, true));
        Assert.True(S.StealSpell(w, pc, wizard));
        int id = S.Held(w, pc)[0].Id;
        pc.Locals.Ints[S.ImmediateLocal] = 1;
        Assert.Equal(OpenWinter.Game.Combat.TurnEconomy.Standard, S.TurnCost(w, pc, S.FeatCastStolen, S.SubStolen + id, null));
        pc.Classes[0].Level = 20;
        Assert.Equal(OpenWinter.Game.Combat.TurnEconomy.Immediate, S.TurnCost(w, pc, S.FeatCastStolen, S.SubStolen + id, null));
        Assert.True(S.CastStolen(w, pc, id, pc.Id, pc.Location));            // cast at once, whatever she is doing
        Assert.Empty(S.Held(w, pc));
    }
}
