using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 280: fork_companion.2da, the PHB's animal companions - the level a stronger one takes off,
/// the second primary attack or Multiattack at 9th, and the druid's Share Spells.</summary>
public class ForkCompanionTableTests
{
    const int Druid = 3, Ranger = 7;

    const string Rows = "    STRREF NAME   DESCRIPTION BASERESREF    LevelAdj\n" +
                        "0   ****   Badger ****        nw_ac_badger  ****\n" +
                        "1   ****   Wolf   ****        nw_ac_wolf    0\n" +
                        "2   ****   Bear   ****        nw_ac_bear    3\n";

    static World Make(bool classic = false, bool table = true, bool data = false)
    {
        var rm = new ResMan(data ? TestData.Paths : new GamePaths("", ""));
        if (data) rm.AddBaseGame(includeUserOverride: false);
        var src = new MemorySource("fork companion");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        if (!data)
        {
            Set("classes", "    Name Label SpellCaster Arcane MemorizesSpells SpellGainTable SpellcastingAbil FeatsTable\n0   -1 0 **** **** **** **** **** ****\n3   -1 Druid 1 0 1 **** **** ****\n7   -1 Ranger 1 0 1 **** **** ****\n");
            Set("hen_companion", "    STRREF NAME BASERESREF\n0   **** Badger nw_ac_badger\n1   **** Wolf nw_ac_wolf\n");
            Set("spells", "    Label HostileSetting ImpactScript Range UserType\n0   Bless 0 **** T 1\n1   Howl 0 **** T 3\n");
        }
        if (table) Set(ForkCompanionTables.Table, Rows);
        rm.AddFirst(src);
        var w = new World(rm);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        return w;
    }

    static Creature Make(World w, params (int Class, int Level)[] classes)
    {
        var c = new Creature { MaxHitPoints = 20, CurrentHitPoints = 20 };
        c.Abilities[NwRules.AbilityWis] = 16;
        foreach (var (cls, level) in classes) c.Classes.Add(new CreatureClass { Class = cls, Level = level });
        CreatureRules.EnsureInit(w, c);
        w.Register(c);
        return c;
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void TheTableStandsInForHenCompanionUnderTabletopRulesOnly(bool classic, bool table, bool active)
    {
        var w = Make(classic, table);
        Assert.Equal(active ? ForkCompanionTables.Table : "hen_companion", ForkCompanionTables.For(w));
        Assert.Equal(active, ForkCompanionTables.Valid(w, 2));                       // a row hen_companion hasn't got
        Assert.Equal(active ? 3 : 0, ForkCompanionTables.LevelAdj(w, 2));
        var druid = Make(w, (Druid, 7));
        druid.CompanionType = 2;
        Assert.Equal(active ? 4 : 7, CreatureRules.AssociateLevel(w, druid, NwRules.AssociateCompanion));
        Assert.Equal(7, CreatureRules.MasterLevel(w, druid, NwRules.AssociateCompanion));
        Assert.Equal(7, CreatureRules.AssociateLevel(w, druid, NwRules.AssociateFamiliar) + 7);
    }

    [Fact]
    public void AStrongerCompanionNeedsALevelLeftOver()
    {
        var w = Make();
        Assert.True(ForkCompanionTables.Allowed(w, 0, 0));
        Assert.False(ForkCompanionTables.Allowed(w, 2, 3));
        Assert.True(ForkCompanionTables.Allowed(w, 2, 4));
        Assert.False(ForkCompanionTables.Allowed(w, 3, 20));
        Assert.Equal(0, ForkCompanionTables.Default(w));
        var plan = ProgressionRules.Plan(w, Make(w), new LevelChoice { Class = Druid, Companion = 2 }, player: false, checkVariables: false);
        if (plan.PickCompanion) Assert.Contains(plan.Errors, e => e.Message == CreatureRules.CompanionTooStrong);
    }

    /// <summary>PHB p.36: the druid's spells on herself reach the companion within 5 feet, whatever its kind; she may keep them.</summary>
    [Theory]
    [InlineData(false, true, 1f, 0, false, true)]
    [InlineData(false, true, 5f, 0, false, false)]      // too far
    [InlineData(false, true, 1f, 1, false, false)]      // not a spell
    [InlineData(false, true, 1f, 0, true, false)]       // turned off
    [InlineData(false, false, 1f, 0, false, false)]     // no table
    [InlineData(true, true, 1f, 0, false, false)]       // classic
    public void ASpellOnOneselfIsSharedWithTheAnimalCompanion(bool classic, bool table, float apart, int spell, bool off, bool shared)
    {
        var w = Make(classic, table);
        var area = new Area { ResRef = "companion", Width = 8, Height = 8 };
        w.Register(area);
        w.Areas.Add(area);
        var master = Make(w, (Druid, 5));
        var beast = Make(w);
        beast.Master = master.Id;
        beast.AssociateType = NwRules.AssociateCompanion;
        w.AddToArea(master, area, new Vector3(10, 10, 0), 0);
        w.AddToArea(beast, area, new Vector3(10 + apart, 10, 0), 0);
        if (off) master.Locals.Ints[ForkCompanion.ShareOffLocal] = 1;
        ForkStack.Share(w, master, new SpellCastInfo { SpellId = spell, CasterLevel = 5, ClassType = Druid, SpellLevel = 1, Target = master.Id, TargetLocation = master.Location }, spell, -1);
        Assert.Equal(shared, beast.Locals.Objects.ContainsValue(master.Id));
        Assert.Equal(!classic && table ? ForkCompanion.Touch : (float?)null, ForkStack.SharedReach(w, beast));
    }

    /// <summary>PHB p.36: from 9th the primary natural weapon attacks again at -5, or Multiattack with three attacks.</summary>
    [DataTheory]
    [InlineData(false, 8, false)]
    [InlineData(false, 9, true)]
    [InlineData(true, 9, false)]
    public void FromNinthTheCompanionAttacksAgain(bool classic, int level, bool more)
    {
        var w = Make(classic, data: true);
        w.Register(w.Module);
        var area = new Area { ResRef = "companion", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 0, 0), new(40, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(40, 40, 0), new(0, 40, 0), 4, true);
        var master = new Creature { Race = 6, CurrentHitPoints = 20, MaxHitPoints = 20, CompanionType = 1 };
        Array.Fill(master.Abilities, 16);
        master.Classes.Add(new CreatureClass { Class = Druid, Level = level });
        w.AddToArea(master, area, new Vector3(10, 10, 0), 0);
        var wolf = CreatureRules.SummonAssociate(w, master, NwRules.AssociateCompanion)!;
        bool again = wolf.Locals.Ints.GetValueOrDefault(NaturalWeapons.AgainLocal) == 1;
        bool multi = wolf.Locals.Ints.GetValueOrDefault(NaturalWeapons.MultiattackLocal) == 1;
        Assert.Equal(more, again || multi);
        var rules = (CreatureCombatRules)w.System<CombatSystem>().Rules;
        var round = rules.PlanRound(wolf);
        if (more && again) Assert.Contains(round, a => a.Penalty == NaturalWeapons.SecondaryPenalty && a.Weapon == round[0].Weapon);

        master.CompanionType = 2;                                       // the bear takes 3 levels off
        master.Classes[0].Level = 3;
        if (!classic) Assert.Null(CreatureRules.SummonAssociate(w, master, NwRules.AssociateCompanion));
    }

    [Fact]
    public void TheModulesScriptHearsOfALevelOnlyWithACompanion()
    {
        var w = Make();
        w.Module.Locals.Strings[ForkCompanionTables.LevelScriptLocal] = "no_such_script";
        ForkCompanionTables.LevelGained(w, Make(w, (Ranger, 4)));
    }

    /// <summary>Request 280: the chargen lists and the sheets read the table in force.</summary>
    [DataFact]
    public void ChargenListsTheTableInForce()
    {
        var w = Make(data: true);
        using var doc = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(ChargenData.Static(w)));
        Assert.Equal(ForkCompanionTables.Table, doc.RootElement.GetProperty("companionTable").GetString());
        var list = doc.RootElement.GetProperty("companions").EnumerateArray().ToList();
        Assert.Equal(3, list.Count);
        Assert.Equal(3, list.Single(e => e.GetProperty("id").GetInt32() == 2).GetProperty("levelAdj").GetInt32());
    }
}
