using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Powers beyond the ones a psion learns: a creature treated as a psion of some level (gem dragons), powers a class
/// gives outright, a power's own cost and manifesting time; fields where psionics or magic fail; the places a
/// creature can teleport to.
/// </summary>
public class ForkPsionicGrantsTests
{
    const int Psion = 4, Elocater = 30, MageArmor = 102, Shield = 107, Haste = 78;

    static (ModuleTransitionTests.Fixture F, World W, Creature Pc) Setup(string powers, int psionLevel = 0, string grants = "")
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Mind");
        var w = f.Server.World; w.EnableScripts();
        var source = new MemorySource("fork psionic grants");
        void Table(string name, string text) =>
            source.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        Table("fork_psionics", $"  Class Book   Powers   Ability\n0 {Psion}     t_book t_powers INT\n");
        Table("t_book", "  Level PowersKnown MaxPowerLevel PowerPoints\n0 1 3 1 2\n1 2 5 1 6\n2 3 7 2 11\n3 4 9 2 17\n4 5 11 3 25\n5 6 13 3 35\n");
        Table("t_powers", $"  Label Level FeatID RealSpellID\n0 armor 1 100 {MageArmor}\n1 shield 1 101 {Shield}\n2 haste 3 102 {Haste}\n");
        Table("fork_powers", "  Spell Script Augment Augment2 Choices Action Cost\n" + powers);
        if (grants.Length > 0) Table("fork_psigrant", "  Class Level Spell PowerLevel\n" + grants);
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        var pc = session.Creature!;
        pc.Abilities[NwRules.AbilityInt] = 18;
        pc.Race = 6;
        pc.Classes.Clear();
        pc.Classes.Add(psionLevel > 0 ? new CreatureClass { Class = Psion, Level = psionLevel } : new CreatureClass { Class = 8, Level = 3 });
        CreatureRules.EnsureInit(w, pc);
        pc.Actions.Clear();
        return (f, w, pc);
    }

    [DataFact]
    public void APactPaidTakesLevelsOffTheManifesterButLeavesOne()
    {
        // request 452: Dragon Magic's Forestlord pact costs "caster level or manifester level"
        var (f, w, pc) = Setup("", psionLevel: 5); using var _ = f;
        var pact = new MemorySource("pact");
        pact.Set(ResKey.Of("fork_race_pact", ResType.TwoDA), Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n  Race VsRace VsAppearance VsSubtype Hours Attack Save Caster Manifester LoseFeats\r\n0 6 11 **** **** 24 1 1 1 2 ****\r\n"));
        w.Resources.AddFirst(pact);
        w.Resources.ClearCaches();
        var dragon = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        dragon.Race = 11;
        Assert.Equal(5, ForkPsionics.ManifesterLevel(w, pc, Psion));
        OpenWinter.Game.Society.SocietyService.SetLastHostileActor(w, dragon, pc);
        Assert.Equal(3, ForkPsionics.ManifesterLevel(w, pc, Psion));        // the Manifester column: 2 off
    }

    [DataFact]
    public void AClassCanAskForAPowerTheCreatureHas()
    {
        // Request 472: cls_pres ReqType POWER, ReqParam1 a spells.2da row; learnt, given and lent powers all count.
        var (f, w, pc) = Setup("", psionLevel: 5, grants: $"0 {Psion} 1 {MageArmor} 1\n"); using var _ = f;
        var src = new MemorySource("power prereq");
        void Table(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.ASCII.GetBytes(text.Replace("|", "\r\n")));
        Table("classes", "2DA V2.0||   Label Name PreReqTable|0 A 1 ****|1 B 1 ****|2 C 1 ****|3 D 1 ****|4 E 1 ****|5 F 1 ****|6 G 1 ****|7 H 1 ****|8 I 1 ****|9 J 1 ****|10 Test 1 zcp_pow|");
        Table("zcp_pow", $"2DA V2.0||   LABEL ReqType ReqParam1 ReqParam2|0 Given POWER {MageArmor} ****|1 Not POWER {Haste} ****|");
        w.Resources.AddFirst(src); w.Resources.ClearCaches();
        var rows = OpenWinter.Game.Progression.ProgressionRules.Prerequisites(w, pc, 10).Where(p => p.Row >= 0 && p.Type == "POWER").ToList();
        Assert.Equal(2, rows.Count);
        Assert.True(rows[0].Met);                                    // the psigrant gives it
        Assert.False(rows[1].Met);                                   // not known: in the list of what is missing
        Assert.False(rows[0].Waived);
    }

    [DataFact]
    public void ACreatureTreatedAsAPsionManifestsWithoutTheClass()
    {
        var (f, w, pc) = Setup($"0 {MageArmor} nw_s0_magearm 0 **** **** **** ****\n1 {Haste} nw_s0_haste 0 **** **** **** ****\n"); using var _ = f;
        Assert.Equal(0, ForkPsionics.MaxPoints(w, pc));
        pc.Locals.Ints[ForkPsionics.LocalAsClass] = Psion + 1;
        pc.Locals.Ints[ForkPsionics.LocalAsLevel] = 5;
        pc.Locals.Strings[ForkPsionics.LocalAsPowers] = $"{MageArmor}, {Haste}";
        Assert.Equal(5, ForkPsionics.ManifesterLevel(w, pc, Psion));
        Assert.Equal(25 + 4 * 5 / 2, ForkPsionics.MaxPoints(w, pc));       // the table and half INT 18's +4 per level
        Assert.True(ForkPsionics.IsPsionic(w, pc));
        var slot = SpellSlots.Find(w, pc, Haste, NwRules.MetaNone, -1, 0, false);
        Assert.NotNull(slot);
        Assert.Equal((SlotKind.Power, 3, 5, 5), (slot!.Kind, slot.SpellLevel, slot.Points, slot.CasterLevel));
        Assert.Contains(Haste, CreatureRules.CastableSpells(w, pc));         // its AI may pick it
        pc.Locals.Ints[ForkPsionics.LocalAsLevel] = 0;
        Assert.Null(SpellSlots.Find(w, pc, Haste, NwRules.MetaNone, -1, 0, false));
    }

    [DataFact]
    public void AClassGivesAPowerAtTheLevelTheTableStates()
    {
        var (f, w, pc) = Setup($"0 {Haste} nw_s0_haste 0 **** **** **** ****\n", psionLevel: 6, grants: $"0 {Elocater} 2 {Haste} 2\n"); using var _ = f;
        pc.Classes.Add(new CreatureClass { Class = Elocater, Level = 1 });
        CreatureRules.EnsureInit(w, pc);
        Assert.Empty(ForkPsionics.ExtraPowers(w, pc, Psion));
        pc.Classes[1].Level = 2;
        Assert.Equal(new[] { (Haste, 2) }, ForkPsionics.ExtraPowers(w, pc, Psion).ToArray());
        var slot = ForkPsionics.FindPowerOf(w, pc, Psion, Haste);
        Assert.Equal((2, 3), (slot!.SpellLevel, slot.Points));               // treated as a level-2 power: 3 points
        Assert.DoesNotContain(Haste, pc.Classes[0].KnownSpells.SelectMany(l => l)); // not among the powers known
    }

    [DataFact]
    public void APowerMayStateItsOwnCostAndTakeAWholeRound()
    {
        var (f, w, pc) = Setup($"0 {MageArmor} nw_s0_magearm 0 **** **** Round 3\n1 {Shield} nw_s0_shield 0 **** **** Move ****\n", psionLevel: 5); using var _ = f;
        pc.Classes[0].KnownSpells[1].Add(MageArmor);
        pc.Classes[0].KnownSpells[1].Add(Shield);
        Assert.Equal(3, ForkPsionics.FindPower(w, pc, 0, MageArmor)!.Points);
        Assert.Equal(1, ForkPsionics.FindPower(w, pc, 0, Shield)!.Points);
        Assert.True(ForkPsionics.TakesRound(w, MageArmor));
        Assert.Equal(Game.Combat.TurnEconomy.Move, ForkPsionics.ActionOf(w, Shield));
        Assert.False(ForkPsionics.ManifestAtOnce(w, pc, MageArmor, -1, pc.Id, Location.Invalid));   // cast over the round
    }

    [DataFact]
    public void ANullFieldStopsPowersAndSpellsAndTellsWhoComesIn()
    {
        var (f, w, pc) = Setup($"0 {MageArmor} nw_s0_magearm 0 **** **** **** ****\n", psionLevel: 5); using var _ = f;
        pc.Classes[0].KnownSpells[1].Add(MageArmor);
        var marker = new Creature { Tag = "field", CurrentHitPoints = 10, MaxHitPoints = 10 };
        w.Register(marker);
        w.AddToArea(marker, pc.Area!, pc.Position + new System.Numerics.Vector3(20, 0, 0), 0, exact: true, enterEvent: false);
        NullField.Set(w, marker, NullField.KindPsionic, 10);
        Assert.False(NullField.Psionic(w, pc));
        Assert.NotNull(ForkPsionics.FindPower(w, pc, 0, MageArmor));
        marker.Position = pc.Position + new System.Numerics.Vector3(2, 0, 0);
        Assert.True(NullField.Psionic(w, pc));
        Assert.True(NullField.Magic(w, pc));                                 // one and the same by default
        Assert.Null(ForkPsionics.FindPower(w, pc, 0, MageArmor));
        w.Module.Locals.Ints[NullField.LocalSeparate] = 1;
        Assert.False(NullField.Magic(w, pc));
        for (int i = 0; i < 3; i++) w.System<NullField>().Step(0.5f);
        NullField.Set(w, marker, 0, 0);
        Assert.False(NullField.Psionic(w, pc));
    }

    [DataFact]
    public void UnderTheClassicRulesNothingIsInAField()
    {
        var (f, w, pc) = Setup($"0 {MageArmor} nw_s0_magearm 0 **** **** **** ****\n"); using var _ = f;
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        pc.Area!.Locals.Ints[NullField.Local] = 3;
        Assert.False(NullField.Magic(w, pc));
        w.Module.Locals.Ints.Remove("OW_RULES_CLASSIC");
        Assert.True(NullField.Magic(w, pc));
    }

    [DataFact]
    public void ACreatureKeepsAndPicksThePlacesItKnows()
    {
        var (f, w, pc) = Setup($"0 {MageArmor} nw_s0_magearm 0 **** **** **** ****\n"); using var _ = f;
        Assert.Equal(0, ForkPlaces.Add(w, pc, "Home", pc.Location));
        Assert.Equal(1, ForkPlaces.Add(w, pc, "Gate|West", pc.Location));
        Assert.Equal(0, ForkPlaces.Add(w, pc, "home", pc.Location));         // the same name is replaced
        Assert.Equal(new[] { "home", "Gate/West" }, ForkPlaces.List(pc).Select(p => p.Name).ToArray());
        Assert.Equal(-1, ForkPlaces.Picked(pc));
        Assert.True(ForkPlaces.Pick(pc, 1));
        Assert.Equal(pc.Area!.Id, ForkPlaces.Where(w, ForkPlaces.List(pc)[1]).Area);
        Assert.True(ForkPlaces.Remove(pc, 0));
        Assert.Equal(0, ForkPlaces.Picked(pc));                               // the pick moves with its place
        Assert.False(ForkPlaces.Pick(pc, 5));
    }
}
