using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using Xunit;
using Error = OpenWinter.Game.Rules.ForkEpicSpells.Error;

namespace OpenWinter.Tests;

/// <summary>Developing epic spells in the engine (Epic Level Handbook).</summary>
[Collection("Static rule toggles")]
public class ForkEpicSpellTests
{
    const int Wizard = 10;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(bool on = true, bool feat = true)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Epic");
        var w = f.Server.World; w.EnableScripts();
        w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.EpicSpells)] = on ? ForkSystems.New : ForkSystems.Prc;
        var pc = session.Creature!;
        // PRC8's two tables, cut to what the tests need; the radial spell grants a feat the base game has a property for.
        var granted = w.Resources.TwoDA("iprp_feats");
        int property = Enumerable.Range(1, granted.RowCount - 1).First(i => granted.GetInt(i, "FeatIndex", -1) > 0);
        int cast = granted.GetInt(property, "FeatIndex", -1);
        var source = new MemorySource("epic");
        void Set(string name, string text) => source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.Latin1.GetBytes(text));
        Set(ForkEpicSpells.Table, $"""
            2DA V2.0

            LABEL SpellFeatID ResFeatID SpellFeatIPID DC CastingXP School PrereqSeed1 PrereqSeed2 PrereqSeed3 PrereqSeed4 PrereqSeed5 Prereq1 Prereq2 Prereq3 Prereq4
            0 ONE {cast} 30001 {property} 41 0 T 1 0 **** **** **** **** **** **** ****
            1 TWO 30002 30003 1 60 0 T 1 **** **** **** **** {cast} **** **** ****
            """);
        Set(ForkEpicSpells.SeedTable, """
            2DA V2.0

            LABEL DC FeatID
            0 FIRST 14 30010
            1 SECOND 23 30011
            """);
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Equipment[EquipSlot.CreatureArmour] = w.Inventory.CreateOn("nw_cloth027", pc, 1, "")!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Wizard, Level = 25 });
        CreatureRules.EnsureInit(w, pc);
        if (feat) pc.Feats.Add(ForkEpicSpells.Feat);
        w.Inventory.AddGold(pc, 2_000_000);
        CreatureRules.SetXP(w, pc, CreatureRules.XPForLevel(w, 25) + 100_000);
        return (f, w, pc);
    }

    static ForkEpicSpells.Spell Cheapest(World w) => ForkEpicSpells.Get(w, 0)!;

    static void Learn(World w, Creature pc, ForkEpicSpells.Spell s)
    {
        foreach (int seed in s.Seeds) PrcPsionics.Write(w, pc, ForkEpicSpells.SeedVariable + seed, 1);
    }

    [DataFact]
    public void DevelopingPaysTheBooksPriceWithNoRoll()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.Equal(2, ForkEpicSpells.Spells(w).Count());
        Assert.Equal(2, ForkEpicSpells.Seeds(w).Count());
        var s = Cheapest(w);
        Assert.Equal(Error.Seeds, ForkEpicSpells.Develop(w, pc, s.Row));
        Learn(w, pc, s);
        int gold = pc.Gold, xp = pc.Experience;
        Assert.Equal(Error.None, ForkEpicSpells.Develop(w, pc, s.Row));
        Assert.Equal(gold - s.Dc * 9000, pc.Gold);
        Assert.Equal(xp - s.Dc * 9000 / 25, pc.Experience);
        Assert.Equal((s.Dc * 9000 + 49999) / 50000, ForkEpicSpells.Days(w, s));
        Assert.True(ForkEpicSpells.Knows(w, pc, s));
        Assert.Equal(Error.Known, ForkEpicSpells.Develop(w, pc, s.Row));
        // The second asks for the first: knowing it is enough, wherever its feat is.
        Assert.Equal(Error.None, ForkEpicSpells.Check(w, pc, 1));
    }

    [DataFact]
    public void KnownSpellsGoOnAndOffTheRadialMenu()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var s = Cheapest(w);
        Assert.Equal(Error.Unknown, ForkEpicSpells.SetRadial(w, pc, s.Row, true));
        Learn(w, pc, s);
        Assert.True(ClientRequests.Handle(w, pc, "epic-develop", $"{{\"spell\":{s.Row}}}"));
        Assert.True(ClientRequests.Handle(w, pc, "epic-radial", $"{{\"spell\":{s.Row},\"on\":1}}"));
        Assert.True(ForkEpicSpells.OnRadial(w, pc, s));
        Assert.Equal(1, ForkEpicSpells.RadialCount(w, pc));
        Assert.True(ClientRequests.Handle(w, pc, "epic-radial", $"{{\"spell\":{s.Row},\"on\":0}}"));
        Assert.False(ForkEpicSpells.OnRadial(w, pc, s));
        Assert.Equal(Error.NotOnRadial, ForkEpicSpells.SetRadial(w, pc, s.Row, false));
        Assert.Contains("\"known\":true", System.Text.Json.JsonSerializer.Serialize(OpenWinter.Game.Players.ForkEpicSpellPanel.State(w, pc)));
    }

    [DataFact]
    public void CastingIsJudgedByTheBooksCheck()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var s = Cheapest(w);
        Learn(w, pc, s);
        Assert.Equal(Error.None, ForkEpicSpells.Develop(w, pc, s.Row));
        pc.Skills[7] = 23;                                       // two slots by ranks, however many PRC8 gave
        pc.Skills[16] = 0;
        pc.Locals.Ints[ClassResources.EpicSlotsLocal] = 5;
        Assert.Equal(2, ClassResources.EpicSlotsLeft(w, pc));   // shown no higher than the limit
        Assert.True(ForkEpicSpells.Judge(w, pc, s, 1));          // 0 + a d20 never makes DC 41
        Assert.Equal(1, pc.Locals.Ints[ClassResources.EpicSlotsLocal]);
        pc.Skills[16] = 40;                                      // 10 taken out of combat is enough
        Assert.False(ForkEpicSpells.Judge(w, pc, s, 1));
        Assert.Equal(1, pc.Locals.Ints[ClassResources.EpicSlotsLocal]);   // the script uses the slot
        pc.Locals.Ints[ClassResources.EpicSlotsLocal] = 0;
        Assert.False(ForkEpicSpells.Judge(w, pc, s, 1));         // the script says there is none
        pc.Classes[0].School = 5;
        Assert.Equal(5, ForkEpicSpells.SchoolModifier(w, pc, 5));
        int opposed = w.Resources.TwoDA("spellschools").GetInt(5, "Opposition", -1);
        Assert.Equal(-15, ForkEpicSpells.SchoolModifier(w, pc, opposed));
        Assert.Equal(0, ForkEpicSpells.SchoolModifier(w, pc, 0));
    }

    [DataFact]
    public void WhoMayNotAndTheContingencyAndPrcsVersion()
    {
        var (f, w, pc) = Setup(feat: false); using var _ = f;
        var s = Cheapest(w);
        Assert.Equal(Error.NotCaster, ForkEpicSpells.Check(w, pc, s.Row));
        Assert.Equal(Error.Nothing, ForkEpicSpells.ReleaseContingentRez(w, pc));
        pc.Locals.Ints[ForkEpicSpells.ContingentRezLocal] = 1;
        Assert.Equal(Error.None, ForkEpicSpells.ReleaseContingentRez(w, pc));
        Assert.False(ForkEpicSpells.HasContingentRez(pc));
        w.Module.Locals.Ints[ForkSystems.Variable(ForkSystems.EpicSpells)] = ForkSystems.Prc;
        Assert.Equal(Error.Off, ForkEpicSpells.Develop(w, pc, s.Row));
    }

    [DataFact]
    public void EpicSpellsAreTenthLevelAndSpellFocusAddsNothingToTheSave()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.Equal(10, OpenWinter.Game.Spells.SpellDefense.LevelOf(w, null, 4000));
        int plain = ForkEpicSpells.SaveDc(w, pc, 4000, 30);
        Assert.Equal(30, plain);                                  // no focus feat, nothing to take off
        Assert.Equal(30, ForkEpicSpells.SaveDc(w, pc, 1, 30));    // another spell
    }

    [DataFact]
    public void OwnSpellIsCastWithASlotAndACheck()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var d = new ForkEpicDesign.Design("skin", [new(ForkEpicDesign.Armor)], new(Personal: true));
        Assert.Equal(60f, ForkEpicCasting.CastingSeconds(d));
        Assert.Equal(3f, ForkEpicCasting.CastingSeconds(d with { Factors = new(OneAction: true) }));
        pc.Skills[7] = 30; pc.Skills[16] = 40;
        pc.Locals.Ints[ClassResources.EpicSlotsLocal] = 2;
        Assert.True(ForkEpicCasting.Resolve(w, pc, d, pc));
        Assert.Equal(1, pc.Locals.Ints[ClassResources.EpicSlotsLocal]);
        Assert.Contains(pc.Effects, e => e.Tag == ForkEpicCasting.EffectTag);
        pc.Skills[16] = 0;                                        // DC 12: a d20 may or may not do; DC 62 never does
        Assert.False(ForkEpicCasting.Resolve(w, pc, new("hard", [new(ForkEpicDesign.Destroy, "", 20)]), pc));
        Assert.Equal(0, pc.Locals.Ints[ClassResources.EpicSlotsLocal]);
        Assert.False(ForkEpicCasting.Resolve(w, pc, d, pc));      // no slot left
    }

    [DataFact]
    public void ReadyMadeSpellsTakeTheBooksNumbers()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var source = new MemorySource("epicbook");
        source.Set(ResKey.Of(ForkEpicSpells.Table, ResType.TwoDA), Encoding.Latin1.GetBytes("""
            2DA V2.0

            LABEL SpellFeatID ResFeatID SpellFeatIPID DC CastingXP School
            0 RUIN 30001 30002 1 29 0 T
            """));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var ruin = ForkEpicSpells.Get(w, 0)!;
        Assert.Equal((27, 2000, 29, 0), (ruin.Dc, ruin.CastingXp, ruin.ScriptDc, ruin.ScriptXp));
        Assert.Equal(27 * 9000, ForkEpicSpells.GoldCost(w, ruin));
    }

    [Fact]
    public void OwnSpellsAddSeedsThenFactorsThenMitigation()
    {
        var bolt = new ForkEpicDesign.Design("bolt", [new(ForkEpicDesign.Energy, "fire", 10)]);
        Assert.Equal(39, ForkEpicDesign.Dc(bolt));                                   // 19 + 10 more dice
        var quick = bolt with { Factors = new(OneAction: true, SaveDc: 2, Backlash: 10) };
        Assert.Equal(53, ForkEpicDesign.Dc(quick));                                  // 39 + 20 + 4 - 10
        var ward = new ForkEpicDesign.Design("skin", [new(ForkEpicDesign.Armor), new(ForkEpicDesign.Fortify, "con", 3)],
            new(Permanent: true, Personal: true));
        Assert.Equal(183, ForkEpicDesign.Dc(ward));                                  // (14 + 23) x 5 - 2
        Assert.Equal(-1, ForkEpicDesign.Dc(bolt with { Factors = new(Permanent: true) }));   // instantaneous
        Assert.Equal(-1, ForkEpicDesign.Dc(bolt with { Factors = new(OneAction: true, SlowerMinutes: 1) }));
        Assert.Equal(-1, ForkEpicDesign.Dc(new ForkEpicDesign.Design("x", [new(ForkEpicDesign.Energy, "love")])));
    }

    [Fact]
    public void LaterSeedsTakeTheBooksNumbers()
    {
        static int Of(int seed, string choice = "", int extra = 0) =>
            ForkEpicDesign.Dc(new ForkEpicDesign.Design("x", [new(seed, choice, extra)]));
        Assert.Equal(11, Of(ForkEpicDesign.AnimateDead));                 // 23 - 12 for skeletons
        Assert.Equal(29 + 6, Of(ForkEpicDesign.AnimateDead, "vampire", 2));
        Assert.Equal(47, Of(ForkEpicDesign.Banish, "other"));
        Assert.Equal(29, Of(ForkEpicDesign.Compel, "dominate"));
        Assert.Equal(67, Of(ForkEpicDesign.Reflect, "spells", 2));
        Assert.Equal(26, Of(ForkEpicDesign.Transform, "cow"));
        Assert.Equal(35, Of(ForkEpicDesign.Transport, "timestop"));
        Assert.Equal(-1, Of(ForkEpicDesign.Transform, "dragon"));
        Assert.Equal(21 + 23 + 14, ForkEpicDesign.Seed(7) + ForkEpicDesign.Seed(8) + ForkEpicDesign.Seed(9));
    }

    [DataFact]
    public void LaterSeedsActInTheGame()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        pc.Skills[7] = 100; pc.Skills[16] = 120;
        pc.Locals.Ints[ClassResources.EpicSlotsLocal] = 6;
        bool Cast(int seed, string choice = "") =>
            ForkEpicCasting.Resolve(w, pc, new("x", [new(seed, choice)]), pc);
        Assert.True(Cast(ForkEpicDesign.Reveal));
        Assert.True(Cast(ForkEpicDesign.Reflect));
        Assert.Single(pc.Effects, e => e.Tag == ForkEpicCasting.EffectTag);
        Assert.Contains(pc.Effects, e => e.Tag == ForkEpicShields.ReflectSpell);
        Assert.True(Cast(ForkEpicDesign.AnimateDead, "zombie"));
        Assert.Contains(OpenWinter.Game.Society.AssociateService.AllAssociates(w, pc), a => a.Tag == ForkEpicCasting.UndeadTag);
        Assert.True(Cast(ForkEpicDesign.Summon));
        Assert.True(Cast(ForkEpicDesign.Foresee));
        Assert.True(Cast(ForkEpicDesign.Transport));
    }

    [DataFact]
    public void BookVersionsOfReadyMadeSpellsRun()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        foreach (var label in new[] { "HELBALL", "RUIN", "GR_RUIN", "MORI", "ANBLAST", "ANBLIZZ", "MASSPEN", "NAILSKY", "PESTIL", "RAINFIR" })
            Assert.True(ForkEpicReadyMade.Has(label));
        ForkEpicReadyMade.Run(w, pc, "EP_M_AR", pc, pc.Location);
        ForkEpicReadyMade.Run(w, pc, "EP_SP_R", pc, pc.Location);
        Assert.Single(pc.Effects, e => e.Tag == ForkEpicReadyMade.EffectTag);
        Assert.Contains(pc.Effects, e => e.Tag == ForkEpicShields.ReflectAlways);
        ForkEpicReadyMade.Run(w, pc, "ET_FREE", pc, pc.Location);
        Assert.Equal(7, pc.Effects.Count(e => e.Tag == ForkEpicReadyMade.EffectTag));
        Assert.Equal((60f, true), ForkEpicSpells.BookCastTime(w, 4021));
        Assert.Equal((0f, false), ForkEpicSpells.BookCastTime(w, 4034));
        ForkEpicReadyMade.Run(w, pc, "MUMDUST", pc, pc.Location);
        Assert.Equal(2, OpenWinter.Game.Society.AssociateService.AllAssociates(w, pc).Count(a => a.Tag == ForkEpicReadyMade.MinionTag));
        var victim = w.Creatures.FromBlueprint("nw_skeleton")!;
        w.AddToArea(victim, pc.Area!, pc.Position, 0);
        foreach (var label in new[] { "NAILSKY", "ENSLAVE", "PESTIL", "RAINFIR", "RUIN", "MORI", "MASSPEN", "ANBLAST", "HELBALL" })
            ForkEpicReadyMade.Run(w, pc, label, victim, victim.Location);
    }

    [DataFact]
    public void MissingBookSpellsAreDevelopedAndCast()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var d = ForkEpicDesign.Parse("""{"name":"放开我","book":"LETGO","parts":[]}""")!;
        Assert.Equal(43, ForkEpicDesign.Dc(d));
        Assert.Equal(0.5f, ForkEpicCasting.CastingSeconds(d));
        Assert.Equal(ForkEpicDesign.Error.UnknownSeed, ForkEpicDesign.Check(w, pc, d));
        PrcPsionics.Write(w, pc, ForkEpicSpells.SeedVariable + ForkEpicDesign.Destroy, 1);
        Assert.Equal(ForkEpicDesign.Error.None, ForkEpicDesign.Develop(w, pc, d).Error);
        var victim = w.Creatures.FromBlueprint("nw_skeleton")!;
        w.AddToArea(victim, pc.Area!, pc.Position, 0);
        foreach (var spell in ForkEpicBookSpells.All) ForkEpicBookSpells.Run(w, pc, spell, victim, victim.Location);
        pc.Skills[7] = 100; pc.Skills[16] = 120;
        pc.Locals.Ints[ClassResources.EpicSlotsLocal] = 1;
        HitPoints.Heal(w, pc, 10_000);
        Assert.True(ForkEpicCasting.Resolve(w, pc, new("绿", [], null, "VERDIGRIS"), pc));
    }

    [DataFact]
    public void SpellsThatWaitOnABlow()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var foe = w.Creatures.FromBlueprint("nw_skeleton")!;
        w.AddToArea(foe, pc.Area!, pc.Position, 0);
        Dictionary<int, int> Hit(int amount, bool ranged, bool combat) =>
            ForkEpicShields.Filter(w, pc, foe.Id, new() { [2] = amount }, ranged, combat);
        ForkEpicShields.Raise(w, pc, ForkEpicShields.Kinetic, 100, pc.Id);
        Assert.Equal(10, Hit(30, false, true)[2]);                       // 20 of a blow is held
        Assert.Equal(20, pc.Locals.Ints[ForkEpicShields.Kinetic]);
        ForkEpicShields.Raise(w, pc, ForkEpicShields.Peripety, 100, pc.Id);
        Assert.Empty(Hit(3, true, true));
        Assert.Equal(ForkEpicShields.Reflections - 1, pc.Locals.Ints[ForkEpicShields.Peripety]);
        ForkEpicShields.Raise(w, pc, ForkEpicShields.SafeTime, 0, pc.Id);
        Assert.Empty(Hit(60, false, false));
        Assert.Empty(Hit(5, false, false));                              // still out of time
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkEpicShields.SafeTime);
    }

    [Fact]
    public void StandInsAreOnlyThoseTheGameCannotPlayInFull()
    {
        ForkEpicDesign.Design Of(string json) => ForkEpicDesign.Parse(json)!;
        Assert.True(ForkEpicDesign.Compromise(Of("""{"name":"a","parts":[{"seed":9}]}""")));
        Assert.True(ForkEpicDesign.Compromise(Of("""{"name":"a","parts":[],"book":"EIDOLON"}""")));
        Assert.False(ForkEpicDesign.Compromise(Of("""{"name":"a","parts":[{"seed":19,"choice":"melee"}]}""")));
        Assert.False(ForkEpicDesign.Compromise(Of("""{"name":"a","parts":[],"book":"COUNTER"}""")));
        Assert.Equal(27 + 8, ForkEpicDesign.Dc(Of("""{"name":"a","parts":[{"seed":19,"choice":"melee","extra":2}]}""")));
        Assert.Equal(14 + 4 - 6, ForkEpicDesign.Dc(Of("""{"name":"a","parts":[{"seed":27}],"factors":{"noVerbal":true,"noSomatic":true,"days":3}}""")));
    }

    [DataFact]
    public void DismissibleWardsAndReflectionsCanBeDismissed()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        pc.Skills[7] = 40; pc.Skills[16] = 80;
        pc.Locals.Ints[ClassResources.EpicSlotsLocal] = 4;
        Assert.True(ForkEpicCasting.Resolve(w, pc, new("ward", [new(ForkEpicDesign.Ward, "fire")], new(Dismissible: true, Personal: true)), pc));
        Assert.True(ForkEpicCasting.Resolve(w, pc, new("mirror", [new(ForkEpicDesign.Reflect, "melee")], new(Dismissible: true, Personal: true)), pc));
        ForkEpicShields.Hold(w, pc, ForkEpicShields.ReflectRanged, 100, pc.Id, 1);      // not dismissible: stays
        Assert.Equal(2, ForkEpicCasting.Dismiss(w, pc));
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkEpicShields.Ward || e.Tag == ForkEpicShields.ReflectMelee);
        Assert.Contains(pc.Effects, e => e.Tag == ForkEpicShields.ReflectRanged);
    }

    [DataFact]
    public void WardsSoakEachRoundAndReflectionSendsBack()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position, 0);
        Dictionary<int, int> Hit(int amount, bool ranged, bool combat) =>
            ForkEpicShields.Filter(w, pc, foe.Id, new() { [2] = amount }, ranged, combat);
        ForkEpicShields.RaiseWard(w, pc, 100, pc.Id, 5, false, 2, 4);
        Assert.Equal(0, Hit(3, false, false)[2]);
        Assert.Equal(8, Hit(10, false, false)[2]);                       // 2 left of this round's 5
        ForkEpicShields.Hold(w, pc, ForkEpicShields.ReflectMelee, 100, pc.Id, 1);
        int before = HitPoints.Current(foe);
        Assert.Empty(Hit(2, false, true));
        Assert.True(HitPoints.Current(foe) < before || foe.IsDead);
        Assert.DoesNotContain(pc.Effects, e => e.Tag == ForkEpicShields.ReflectMelee);
        ForkEpicShields.Hold(w, pc, ForkEpicShields.ReflectSpell, 100, pc.Id, 3);
        Assert.False(ForkEpicShields.TurnsSpell(w, pc, 4));
        Assert.True(ForkEpicShields.TurnsSpell(w, pc, 3));
        Assert.False(ForkEpicShields.TurnsSpell(w, pc, 3));              // spent
        ForkEpicShields.Hold(w, pc, ForkEpicShields.ReflectAlways, 0, pc.Id, 9);
        Assert.True(ForkEpicShields.TurnsSpell(w, pc, 9));
        Assert.True(ForkEpicShields.TurnsSpell(w, pc, 9));
        ForkEpicReadyMade.Run(w, pc, "EP_RPLS", pc, pc.Location);
        ForkEpicShields.Raise(w, pc, ForkEpicShields.SafeTime, 0, pc.Id);
        Assert.True(ForkEpicShields.HoldsSlot(w, pc));
        ForkEpicShields.Raise(w, pc, ForkEpicShields.Kinetic, 100, pc.Id);
        pc.Locals.Ints[ForkEpicShields.Kinetic] = 5;
        var near = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(near, pc.Area!, pc.Position, 0);
        Assert.Equal(5, ForkEpicShields.Release(w, pc, near));
        ForkEpicShields.Hold(w, foe, ForkEpicShields.Counter, 6, pc.Id, 40);
        Assert.True(ForkEpicShields.Countered(w, foe, 10));
        Assert.False(ForkEpicShields.Countered(w, foe, 10));             // one spell only
    }

    [DataFact]
    public void AddedBookSpellsRun()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var foe = w.Creatures.FromBlueprint("nw_goblina")!;
        w.AddToArea(foe, pc.Area!, pc.Position, 0);
        foreach (var book in ForkEpicBookSpells.All)
            ForkEpicBookSpells.Run(w, pc, book, foe.IsDead || foe.IsDestroyed ? pc : foe, pc.Location);
    }

    [Fact]
    public void RitualHelpersAndContingencyChangeTheDc()
    {
        var d = ForkEpicDesign.Parse("""{"name":"a","parts":[{"seed":12,"choice":"fire"}],"factors":{"helpers":[10,9,1],"material":true,"contingent":true}}""")!;
        Assert.Equal(Math.Max(0, 19 + 25 - 19 - 17 - 1 - 4), ForkEpicDesign.Dc(d));
        Assert.Equal(2, ForkEpicRitual.Book("DRG_KNI").Length);
        Assert.Equal(20, ForkEpicRitual.Book("ISLAND").Length);
        Assert.Equal(-1, ForkEpicDesign.Dc(ForkEpicDesign.Parse("""{"name":"a","parts":[{"seed":12,"choice":"fire"}],"factors":{"helpers":[11]}}""")!));
    }

    [DataFact]
    public void RitualsNeedCastersCloseBy()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        Assert.NotNull(ForkEpicRitual.Gather(w, pc, []));
        Assert.Null(ForkEpicRitual.Gather(w, pc, [9]));
    }

    [DataFact]
    public void SpellsTheBookLacksAreTold()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var spells = ForkEpicSpells.Spells(w).ToList();
        Assert.All(spells, s => Assert.False(ForkEpicSpells.InBook(w, s)));   // the test table's ONE and TWO are in no book
    }

    [DataFact]
    public void OwnSpellIsPaidForAndKept()
    {
        var (f, w, pc) = Setup(); using var _ = f;
        var d = ForkEpicDesign.Parse("""{"name":"挫敌","parts":[{"seed":0,"choice":"attack","extra":2}]}""")!;
        Assert.Equal(ForkEpicDesign.Error.UnknownSeed, ForkEpicDesign.Check(w, pc, d));
        PrcPsionics.Write(w, pc, ForkEpicSpells.SeedVariable + ForkEpicDesign.Afflict, 1);
        int gold = pc.Gold;
        var (error, slot) = ForkEpicDesign.Develop(w, pc, d);
        Assert.Equal(ForkEpicDesign.Error.None, error);
        Assert.Equal(gold - 18 * 9000, pc.Gold);
        Assert.Equal("挫敌", ForkEpicDesign.Get(pc, slot)!.Name);
        Assert.Equal(ForkEpicDesign.Error.None, ForkEpicDesign.Forget(w, pc, slot));
        Assert.Empty(ForkEpicDesign.All(pc));
    }
}
