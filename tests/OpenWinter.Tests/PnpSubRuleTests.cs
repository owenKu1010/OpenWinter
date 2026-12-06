using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Parts of the tabletop rules left out, what classes ask for, whose rule a familiar follows, maneuvers without feats and patch haks.</summary>
public class PnpSubRuleTests
{
    const int Swordsage = 235, Wizard = 10, Prestige = 40, Strike = 8210, Stance = 8211, StrikeSpell = 950, StanceSpell = 951;

    static World Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("sub-rules");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        var classes = new StringBuilder("    Label Name FeatsTable PreReqTable PlayerClass\n");
        for (int i = 0; i <= Swordsage; i++)
            classes.Append(i).Append(i switch { Swordsage => " Swordsage **** CLS_FEAT_SWD **** 1\n", Prestige => " Prestige **** **** cls_pres_x 1\n", Wizard => " Wizard **** **** **** 1\n", _ => " **** **** **** **** 0\n" });
        Set("classes", classes.ToString());
        Set("cls_move_swd", $"""
                Label Level FeatID IPFeatID SpellID RealSpellID Prereqs Discipline Type
            0   Strike 1 {Strike} 17 900 {StrikeSpell} 0 1 2
            1   Stance 1 {Stance} 18 901 {StanceSpell} 0 1 1
            """);
        Set("cls_pres_x", """
                LABEL ReqType ReqParam1 ReqParam2
            0   a FEAT 5 ****
            1   b SKILL 3 8
            2   c BAB 6 ****
            3   d VAR PRC_ArcSpell3 0
            4   e VAR PRC_PrereqThing 0
            5   f VAR PRC_AllowThing 0
            6   g VAR PRC_SneakLevel2 0
            7   h SAVE 3 4
            """);
        Set("feat", "    LABEL FEAT SPELLID\n" + string.Concat(Enumerable.Range(0, 20).Select(i => $"{i} f{i} **** ****\n")));
        Set("hen_familiar", "    BASERESREF\n0 bat\n1 cat\n");
        Set("prc_familiar", "    BASERESREF\n0 ****\n1 hawk\n2 owl\n");
        rm.Add(src);
        return new World(rm);
    }

    [Fact]
    public void EveryPartHasItsOwnNumberWithinTheLimit()
    {
        var numbers = Enum.GetValues<PnpRule>().Select(r => (int)r).ToList();
        Assert.Equal(numbers.Count, numbers.Distinct().Count());           // two lines may not share a switch
        Assert.All(numbers, n => Assert.InRange(n, 0, World.PnpRuleLimit - 1));
    }

    [Fact]
    public void SinglePiecesFollowThePartTheyBelongTo()
    {
        var world = Make();
        foreach (var piece in Enum.GetValues<PnpRule>().Where(r => World.PnpParent(r) != null))
        {
            var whole = World.PnpParent(piece)!.Value;
            Assert.Null(World.PnpParent(whole));                          // one step deep only
            Assert.True(world.Pnp(piece));                                // on by default, so older saves play as before
            (world.PnpOffChoice, world.PnpOff2Choice) = World.PnpWith(0, 0, whole, true);
            Assert.False(world.Pnp(piece));
            (world.PnpOffChoice, world.PnpOff2Choice) = World.PnpWith(0, 0, piece, true);
            Assert.False(world.Pnp(piece));
            Assert.True(world.Pnp(whole));
            Assert.All(Enum.GetValues<PnpRule>().Where(r => r != piece && World.PnpParent(r) == whole), r => Assert.True(world.Pnp(r)));
            (world.PnpOffChoice, world.PnpOff2Choice) = (0, 0);
        }
    }

    [Fact]
    public void PartsFromThirtyTwoOnLiveInTheSecondVariable()
    {
        var w = Make();
        var high = (PnpRule)40;
        Assert.True(w.Pnp(high));                                           // an older save has no second variable: all on
        w.PnpOff2Choice = 1 << 8;
        Assert.False(w.Pnp(high));
        Assert.True(w.Pnp(PnpRule.RaceSpeed));                              // rule 8 of the first word is not touched
        Assert.True(w.Pnp((PnpRule)32));
        Assert.Equal(256, w.Module.Locals.Ints[World.PnpOff2Variable]);
        Assert.False(w.Module.Locals.Ints.ContainsKey(World.PnpOffVariable));
        w.PnpOffChoice = 1 << 31;                                           // rule 31, the last of the first word
        Assert.False(w.Pnp((PnpRule)31));
        Assert.True(w.Pnp((PnpRule)63));
        Assert.Equal((0, 1 << 31), World.PnpWith(0, 0, (PnpRule)63, true));
        Assert.Equal((5, 0), World.PnpWith(5, 1 << 31, (PnpRule)63, false));
        Assert.Equal((1 << 3, 0), World.PnpWith(0, 0, PnpRule.FiveFootStep, true));
        Assert.False(World.PnpLeftOut(-1, -1, (PnpRule)64));                // out of range: never left out
        w.PnpOff2Choice = 0;
        Assert.True(w.Pnp(high));
        Assert.False(w.Module.Locals.Ints.ContainsKey(World.PnpOff2Variable));
    }

    [Fact]
    public void EachPartIsLeftOutByItselfAndAllUnderClassicRules()
    {
        var w = Make();
        foreach (var rule in Enum.GetValues<PnpRule>()) Assert.Equal(!World.PnpOptIn(rule), w.Pnp(rule));   // an opt-in rule is left out until chosen
        w.PnpOffChoice = 1 << (int)PnpRule.Tumble;
        Assert.False(w.Pnp(PnpRule.Tumble));
        Assert.True(w.Pnp(PnpRule.Spellcraft));
        Assert.Equal(1, w.Module.Locals.Ints[World.PnpOffVariable]);
        var c = new Creature();
        c.Skills = Enumerable.Repeat(10, 60).ToArray();
        Assert.Equal(2, CreatureRules.TumbleAcBonus(w, c));
        Assert.Equal(0, CreatureRules.SpellcraftSaveBonus(w, c));
        w.PnpOffChoice = 0;
        Assert.Equal(0, CreatureRules.TumbleAcBonus(w, c));
        Assert.False(w.Module.Locals.Ints.ContainsKey(World.PnpOffVariable));
        w.PnpOffChoice = null;
        w.Module.Locals.Ints[World.PnpOffVariable] = 1 << (int)PnpRule.Languages;        // the module's own
        Assert.False(w.Pnp(PnpRule.Languages));
        w.Module.Locals.Ints[World.PnpOffVariable] = 1 << (int)PnpRule.PlaneTraits;      // bit 31, the sign bit
        Assert.False(w.Pnp(PnpRule.PlaneTraits));
        Assert.True(w.Pnp(PnpRule.Languages));
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        foreach (var rule in Enum.GetValues<PnpRule>()) Assert.False(w.Pnp(rule));
    }

    [Fact]
    public void ClassesListWhatTheyAskFor()
    {
        var reqs = ProgressionRules.Requirements(Make(), Prestige);
        Assert.Contains(reqs, r => r is { Kind: "skill", Key: "3", Value: 8 });
        Assert.Contains(reqs, r => r is { Kind: "bab", Value: 6, Text: "Requires a base attack bonus of +6." });
        Assert.Contains(reqs, r => r is { Kind: "arcane", Value: 3 });
        Assert.Contains(reqs, r => r is { Kind: "sneak", Value: 2 });
        Assert.Contains(reqs, r => r is { Kind: "save", Value: 4, Text: "Requires a base Will save of 4." });
        Assert.Single(reqs, r => r.Kind == "script");
        Assert.Equal(7, reqs.Count);
        Assert.Empty(ProgressionRules.Requirements(Make(), Wizard));
    }

    [Fact]
    public void AFamiliarKeepsTheRuleItWasTakenUnder()
    {
        var w = Make();
        var c = new Creature();
        Assert.True(FamiliarTables.Rule(w, c));                  // a new one: the host's rule
        w.PnpOffChoice = 1 << (int)PnpRule.Familiars;
        Assert.False(FamiliarTables.Rule(w, c));
        c.Feats.Add(NwRules.FeatSummonFamiliar);
        c.Locals.Ints[FamiliarTables.PnpLocal] = 1;
        Assert.True(FamiliarTables.Rule(w, c));
        c.Locals.Ints.Remove(FamiliarTables.PnpLocal);
        w.PnpOffChoice = 0;
        Assert.False(FamiliarTables.Rule(w, c));
    }

    [Fact]
    public void ManeuversAreInTheBookAndAnswerForTheirFeats()
    {
        var w = Make();
        var c = new Creature();
        c.Classes.Add(new CreatureClass { Class = Swordsage, Level = 1 });
        c.Feats.AddRange([Strike, 17, Strike, 5]);               // 17 is the strike's iprp row, another feat altogether
        ManeuverFeats.Migrate(w, c);
        Assert.Equal([17, 5], c.Feats);
        Assert.Contains(StrikeSpell, c.Classes[0].KnownSpells[1]);
        Assert.Equal([Strike], PrcManeuvers.Known(w, c, Swordsage));
        Assert.True(CreatureRules.OwnsFeat(w, c, Strike));        // PRC's GetHasManeuver
        Assert.False(CreatureRules.OwnsFeat(w, c, Stance));
        Assert.DoesNotContain(Strike, CreatureRules.AllFeats(w, c));
        Assert.False(PrcManeuvers.CanUse(w, c, Stance, out _));
        c.Classes[0].KnownSpells[1].Add(StanceSpell);
        Assert.True(PrcManeuvers.CanUse(w, c, Stance, out _));
        c.Classes[0].KnownSpells[1].Clear();
        Assert.False(CreatureRules.OwnsFeat(w, c, Strike));
        // A feat left behind (or on PRC's creature skin) doesn't bring back a maneuver the book no longer holds.
        c.Feats.Add(Strike);
        Assert.False(CreatureRules.OwnsFeat(w, c, Strike));
        Assert.DoesNotContain(Strike, CreatureRules.AllFeats(w, c));
        // Without the class a maneuver feat is a feat like any other.
        var other = new Creature();
        other.Classes.Add(new CreatureClass { Class = Wizard, Level = 1 });
        other.Feats.Add(Strike);
        ManeuverFeats.Migrate(w, other);
        Assert.Equal([Strike], other.Feats);
        Assert.True(CreatureRules.OwnsFeat(w, other, Strike));
    }

    [Fact]
    public void PatchHaksAreReadFromTheirSection()
    {
        Assert.Equal(["one", "two"], ResMan.PatchNames(["﻿[Other]", "PatchFile000=no", "[patch]", "; note", "PatchFile000=one", "PatchFile001 = \"two.hak\"", "PatchFile002=ONE", "PatchFile003=../up", "Else=x"]));
        Assert.False(ResMan.UseWorkshopOverrides);      // tests and tools don't read what a machine has installed
        Assert.False(ResMan.UsePatchHaks);
    }
    [Fact]
    public void RulesFrom64LiveInTheThirdWord()
    {
        var w = Make();
        Assert.True(w.Pnp(PnpRule.LegendLocations));                                  // on by default, like a save that never heard of it
        var (off, off2, off3) = World.PnpWith3(0, 0, 0, PnpRule.LegendLocations, leftOut: true);
        Assert.Equal((0, 0, 1), (off, off2, off3));                                   // rule 64 is bit 0 of OW_PNP_OFF3
        w.PnpOff3Choice = off3;
        Assert.False(w.Pnp(PnpRule.LegendLocations));
        Assert.Equal(1, w.Module.Locals.Ints[World.PnpOff3Variable]);
        Assert.True(w.Pnp(PnpRule.DruidArmour));                                      // 63 stays in the second word
        w.PnpOff3Choice = 0;
        Assert.True(w.Pnp(PnpRule.LegendLocations));
        Assert.False(w.Module.Locals.Ints.ContainsKey(World.PnpOff3Variable));
    }
}
