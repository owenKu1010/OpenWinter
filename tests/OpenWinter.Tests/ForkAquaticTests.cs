using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 373 (trample), 374 (ink cloud), 375 (jet), 376 (natural weapons, one or the other).</summary>
public class ForkAquaticTests
{
    static (World W, Area Area) Pond(bool classic = false)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var area = new Area { ResRef = "pond", Width = 4, Height = 4 };
        w.Register(area); w.Areas.Add(area);
        area.Walkmesh.Add(new(0, 0, 0), new(20, 0, 0), new(20, 40, 0), 4, true);
        area.Walkmesh.Add(new(0, 0, 0), new(20, 40, 0), new(0, 40, 0), 4, true);
        area.Walkmesh.Add(new(20, 0, 0), new(60, 0, -2), new(60, 40, -2), 11, false, swimmable: true);
        area.Walkmesh.Add(new(20, 0, 0), new(60, 40, -2), new(20, 40, 0), 11, false, swimmable: true);
        return (w, area);
    }

    static Creature Spawn(World w, Area area, Vector3 at, int size, uint faction = 0)
    {
        var c = new Creature { RulesInitialised = true, CurrentHitPoints = 80, MaxHitPoints = 80, Race = 6, Size = size, Faction = (int)faction };
        Array.Fill(c.Abilities, 10);
        w.AddToArea(c, area, at, 0, exact: true, enterEvent: false);
        return c;
    }

    [DataFact]
    public void ACreatureHidesBetterInTheGrassOrTheWaterItsStringSays()
    {
        var (w, area) = Pond();
        area.Walkmesh.Add(new(-40, 0, 0), new(0, 0, 0), new(0, 40, 0), 3, true);
        area.Walkmesh.Add(new(-40, 0, 0), new(0, 40, 0), new(-40, 40, 0), 3, true);
        var hide = w.Resources.TwoDA("skills").Find("Label", "Hide");
        Assert.True(hide >= 0);
        var cat = Spawn(w, area, new(-10, 10, 0), 3);
        cat.Locals.Strings[ForkSkillIf.Local] = $"Hide:8:grass;{hide}:4:water;Hide:1:nonsense";
        Assert.Equal(8, ForkSkillIf.Bonus(w, cat, hide));                            // on the grass
        Assert.Equal(0, ForkSkillIf.Bonus(w, cat, hide + 1));                         // another skill
        cat.Position = new(10, 10, 0);
        Assert.Equal(0, ForkSkillIf.Bonus(w, cat, hide));                            // bare ground
        cat.Position = new(40, 20, -2);
        Assert.Equal(4, ForkSkillIf.Bonus(w, cat, hide));                            // in the water
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, ForkSkillIf.Bonus(w, cat, hide));
    }

    [DataFact]
    public void ACreatureMayTakeTenOnTheSkillsItsStringLists()
    {
        var (w, area) = Pond();
        var ape = Spawn(w, area, new(10, 10, 0), 3);
        Assert.False(ForkSkillIf.TakesTen(w, ape, 37));
        ape.Locals.Strings[ForkSkillIf.TakeTenLocal] = "37;Hide";
        Assert.True(ForkSkillIf.TakesTen(w, ape, 37));
        Assert.True(ForkSkillIf.TakesTen(w, ape, w.Resources.TwoDA("skills").Find("Label", "Hide")));
        Assert.False(ForkSkillIf.TakesTen(w, ape, 36));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.False(ForkSkillIf.TakesTen(w, ape, 37));
    }

    [DataFact]
    public void AHurtBisonSetsItsHerdRunningAndTheyTrampleWhatIsSmallerInTheirWay()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Herded");
        var w = f.Server.World;
        var pc = session.Creature!;
        var area = pc.Area!;
        var origin = pc.Position;
        pc.Size = 2;
        Creature Bison(Vector3 at) { var b = Spawn(w, area, at, 4, faction: 1); b.Locals.Ints[ForkAquatic.StampedeLocal] = 1; return b; }
        var a = Bison(origin + new Vector3(-8, 0, 0));
        var b = Bison(origin + new Vector3(-8, 3, 0));
        var far = Bison(origin + new Vector3(-8, 30, 0));                            // too far from the herd
        var pet = Bison(origin + new Vector3(-8, -3, 0)); pet.Master = pc.Id;        // a follower
        var system = w.System<ForkAquatic>();
        system.Step(1f);
        a.CurrentHitPoints -= 5;                                                      // one of them is hurt
        system.Step(1f);
        Assert.Contains(a.Actions, x => x is OpenWinter.Game.MoveAction);
        Assert.Contains(b.Actions, x => x is OpenWinter.Game.MoveAction);
        Assert.DoesNotContain(far.Actions, x => x is OpenWinter.Game.MoveAction);
        Assert.DoesNotContain(pet.Actions, x => x is OpenWinter.Game.MoveAction);
        Assert.Equal(0, ForkAquatic.Stampede(w, a, pc));                             // all running already
        Assert.Equal(0, ForkAquatic.Stampede(w, pc, null));                          // not a herd member

        a.Locals.Strings[ForkAquatic.TrampleLocal] = "10";
        int before = pc.CurrentHitPoints;
        a.Position = origin + new Vector3(-3, 0, 0);
        system.Step(1f);
        a.Position = origin + new Vector3(3, 0, 0);                                  // across the Small one
        ForkGraft.Die = _ => 1;
        try { system.Step(1f); } finally { ForkGraft.Die = null; }
        Assert.Equal(before - 10, pc.CurrentHitPoints);
    }

    [DataFact]
    public void AFrightenedHerdMemberSetsTheHerdRunningAwayFromTheCause()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Frightener");
        var w = f.Server.World;
        var pc = session.Creature!;
        var area = pc.Area!;
        var origin = pc.Position;
        Creature Bison(Vector3 at) { var b = Spawn(w, area, at, 4, faction: 1); b.Locals.Ints[ForkAquatic.StampedeLocal] = 1; return b; }
        var a = Bison(origin + new Vector3(-8, 0, 0));
        var b = Bison(origin + new Vector3(-8, 3, 0));
        var system = w.System<ForkAquatic>();
        system.Step(1f);
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_FRIGHTENED"], SubType = k.Magical, Creator = pc.Id }, k.Temporary, a, 12f);
        system.Step(1f);
        var run = Assert.IsType<OpenWinter.Game.MoveAction>(Assert.Single(a.Actions, x => x is OpenWinter.Game.MoveAction));
        Assert.True(run.Target.X < a.Position.X + 0.5f);                             // away from the one who frightened it (it stands east of the herd)
        Assert.Contains(b.Actions, x => x is OpenWinter.Game.MoveAction);
    }

    [DataFact]
    public void ABigCreatureTramplesTheSmallerEnemiesItWalksOver()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Trampled");
        var w = f.Server.World;
        var pc = session.Creature!;
        var area = pc.Area!;
        var origin = pc.Position;
        pc.Size = 2;                                                                 // Small: two sizes under a Huge one
        var elephant = Spawn(w, area, origin + new Vector3(-4, 0, 0), 5, faction: 1);
        var ally = Spawn(w, area, origin + new Vector3(0, 2, 0), 1, faction: 1);     // its own kind: left alone
        Assert.True(w.Factions.IsEnemyOf(elephant, pc));
        elephant.Locals.Strings[ForkAquatic.TrampleLocal] = "10";
        var system = w.System<ForkAquatic>();
        system.Step(1f);
        elephant.Position = origin + new Vector3(1, 0, 0);                          // across the Small one's place
        int before = pc.CurrentHitPoints;
        ForkGraft.Die = _ => 1;                                                      // a natural 1 on the save fails it; the damage is flat
        try { system.Step(1f); } finally { ForkGraft.Die = null; }
        Assert.Equal(before - 10, pc.CurrentHitPoints);
        Assert.Equal(80, ally.CurrentHitPoints);
        system.Step(1f);
        elephant.Position = origin + new Vector3(2, 0, 0);
        ForkGraft.Die = _ => 1;
        try { system.Step(1f); } finally { ForkGraft.Die = null; }
        Assert.Equal(before - 10, pc.CurrentHitPoints);                              // once a round
    }

    [DataFact]
    public void AVictimThatAsksForAnAttackOfOpportunityButCannotMakeOneStillSaves()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Trampled");
        var w = f.Server.World;
        var pc = session.Creature!;
        var origin = pc.Position;
        pc.Size = 2;
        pc.Locals.Ints[ForkAquatic.TrampleAooLocal] = 1;                             // asks for it, but is not fighting: no threat
        var elephant = Spawn(w, pc.Area!, origin + new Vector3(-4, 0, 0), 5, faction: 1);
        elephant.Locals.Strings[ForkAquatic.TrampleLocal] = "10";
        var system = w.System<ForkAquatic>();
        system.Step(1f);
        elephant.Position = origin + new Vector3(1, 0, 0);
        int before = pc.CurrentHitPoints;
        ForkGraft.Die = n => n;                                                      // the best save
        try { system.Step(1f); } finally { ForkGraft.Die = null; }
        Assert.Equal(before - 5, pc.CurrentHitPoints);                               // a passed save halves the 10, it does not take it all away
    }

    [DataFact]
    public void AFightingVictimThatAsksForItMakesTheAttackOfOpportunityAndTakesTheDamageWhole()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Trampled");
        var w = f.Server.World;
        var pc = session.Creature!;
        var origin = pc.Position;
                pc.Locals.Ints[ForkAquatic.TrampleAooLocal] = 1;
        var sword = new Item { BaseItem = 1, StackSize = 1, ResRef = "test_sword", Tag = "test_sword" };
        w.Register(sword);
        pc.Inventory.Add(sword);
        sword.Possessor = pc.Id;
        w.Inventory.Equip(pc, sword, EquipSlot.RightHand);          // the fixture character may already hold a weapon
        pc.Size = 2;                                                                 // Small, but only after the sword is in hand
        var elephant = Spawn(w, pc.Area!, origin + new Vector3(-4, 0, 0), 5, faction: 1);
        pc.InCombat = true;
        elephant.Locals.Strings[ForkAquatic.TrampleLocal] = "10";
        var system = w.System<ForkAquatic>();
        system.Step(1f);
        elephant.Position = origin + new Vector3(1, 0, 0);
        Assert.True(w.System<CombatSystem>().Threatens(pc, elephant));               // armed, fighting and in reach
        int before = pc.CurrentHitPoints;
        ForkGraft.Die = n => n;                                                      // the best save would have taken nothing
        try { system.Step(1f); } finally { ForkGraft.Die = null; }
        Assert.Equal(before - 10, pc.CurrentHitPoints);
    }

    [DataFact]
    public void ACreatureOneSizeSmallerIsTrampledAndTheSaveHalvesAndAPlayerSavesUnlessItSaysOtherwise()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Trampled");
        var w = f.Server.World;
        var pc = session.Creature!;
        var origin = pc.Position;
        pc.Size = 4;                                                                 // Large under a Huge one: one size is enough
        var elephant = Spawn(w, pc.Area!, origin + new Vector3(-4, 0, 0), 5, faction: 1);
        elephant.Locals.Strings[ForkAquatic.TrampleLocal] = "11";
        var system = w.System<ForkAquatic>();
        system.Step(1f);
        elephant.Position = origin + new Vector3(1, 0, 0);
        int before = pc.CurrentHitPoints;
        ForkGraft.Die = n => n;                                                      // the best save
        try { system.Step(1f); } finally { ForkGraft.Die = null; }
        Assert.Equal(before - 5, pc.CurrentHitPoints);                               // 11 halved
        pc.Size = 5;
        system.Step(7f);
        elephant.Position = origin + new Vector3(2, 0, 0);
        int again = pc.CurrentHitPoints;
        ForkGraft.Die = _ => 1;
        try { system.Step(1f); } finally { ForkGraft.Die = null; }
        Assert.Equal(again, pc.CurrentHitPoints);                                    // the same size: not trampled
    }

    [DataFact]
    public void AnInkCloudConcealsWhoStandsInItOncePerDayAndOnlyInWater()
    {
        var (w, area) = Pond();
        var squid = Spawn(w, area, new Vector3(10, 20, 0), 3);
        squid.Locals.Ints[ForkAquatic.InkLocal] = 10;
        squid.Locals.Ints["OW_SWIM"] = 30;
        Assert.Equal(ForkAquatic.NotInWater, ForkAquatic.Ink(w, squid));             // ashore
        squid.Position = new Vector3(30, 20, -1);
        Assert.True(CreatureRules.IsSwimming(w, squid));
        var near = Spawn(w, area, new Vector3(32, 20, -1), 3);
        var far = Spawn(w, area, new Vector3(50, 20, -1), 3);
        Assert.False(ForkAquatic.Conceals(w, near));
        Assert.Equal(ForkAquatic.Done, ForkAquatic.Ink(w, squid));
        Assert.True(ForkAquatic.Conceals(w, near));
        Assert.False(ForkAquatic.Conceals(w, far));
        Assert.Equal(ForkAquatic.NotYet, ForkAquatic.Ink(w, squid));                 // once a day
        w.Clock.AddHours(24);
        Assert.Equal(ForkAquatic.Done, ForkAquatic.Ink(w, squid));
        var plain = Spawn(w, area, new Vector3(10, 20, 0), 3);
        Assert.Equal(ForkAquatic.NotApplicable, ForkAquatic.Ink(w, plain));

        var (cw, carea) = Pond(classic: true);
        var cs = Spawn(cw, carea, new Vector3(30, 20, -1), 3);
        cs.Locals.Ints[ForkAquatic.InkLocal] = 10; cs.Locals.Ints["OW_SWIM"] = 30;
        Assert.Equal(ForkAquatic.Classic, ForkAquatic.Ink(cw, cs));
    }

    [DataFact]
    public void AJetShootsASwimmerAlongTheWaterOnceAMinute()
    {
        var (w, area) = Pond();
        var squid = Spawn(w, area, new Vector3(30, 20, -1), 3);
        var foe = Spawn(w, area, new Vector3(28, 20, -1), 3);
        squid.Locals.Ints["OW_SWIM"] = 30;
        Assert.Equal(ForkAquatic.NotApplicable, ForkAquatic.Jet(w, squid, foe));
        squid.Locals.Ints[ForkAquatic.JetLocal] = 40;                                // 12.2 m
        Assert.Equal(ForkAquatic.Done, ForkAquatic.Jet(w, squid, foe));
        Assert.InRange(squid.Position.X, 41.5f, 43f);                                // straight away from the foe
        Assert.Equal(20f, squid.Position.Y, 0.1f);
        Assert.Equal(ForkAquatic.NotYet, ForkAquatic.Jet(w, squid, foe));
        squid.Locals.Ints[ForkAquatic.JetLocal] = 200;                               // the far shore is closer than that
        squid.Locals.Strings.Remove(ForkAquatic.JetAtLocal);
        Assert.Equal(ForkAquatic.Done, ForkAquatic.Jet(w, squid, foe));
        Assert.InRange(squid.Position.X, 57f, 60.1f);
    }

    [DataFact]
    public void OfTwoNaturalWeaponsOfAGroupOneStrikesAndTheGrabbingOneAgainstTheSmall()
    {
        var (w, area) = Pond();
        var croc = Spawn(w, area, new Vector3(5, 5, 0), 4);
        var costs = w.Resources.TwoDA("iprp_monstcost");
        int Cost(int n, int d) { for (int r = 1; r < costs.RowCount; r++) if (costs.GetInt(r, "NumDice", -1) == n && costs.GetInt(r, "Die", -1) == d) return r; return -1; }
        Item Weapon(int n, int d, bool grab = false)
        {
            var i = new Item { BaseItem = 70 };
            i.Properties.Add(new ItemProperty { Type = CombatK.IpMonsterDamage, CostTableValue = Cost(n, d) });
            i.Locals.Ints[NaturalWeapons.AltLocal] = 1;
            if (grab) i.Locals.Ints[NaturalWeapons.AltGrabLocal] = 1;
            return i;
        }
        var bite = Weapon(1, 8, grab: true);
        var tail = Weapon(1, 12);
        List<PlannedAttack> Plan() => [new() { Weapon = bite }, new() { Weapon = tail }, new() { Weapon = tail, Extra = true }];

        var small = Spawn(w, area, new Vector3(6, 5, 0), 2);
        var big = Spawn(w, area, new Vector3(7, 5, 0), 5);
        Assert.Equal([bite], NaturalWeapons.Alternatives(w, croc, Plan(), small).Where(p => !p.Extra).Select(p => p.Weapon!));   // the grab
        Assert.Equal([tail], NaturalWeapons.Alternatives(w, croc, Plan(), big).Where(p => !p.Extra).Select(p => p.Weapon!));     // higher damage
        Assert.Equal([tail], NaturalWeapons.Alternatives(w, croc, Plan(), null).Where(p => !p.Extra).Select(p => p.Weapon!));
        var hasted = NaturalWeapons.Alternatives(w, croc, Plan(), small);
        Assert.Equal(2, hasted.Count);
        Assert.All(hasted, p => Assert.Same(bite, p.Weapon));                           // haste's extra swing is the pick's
        croc.Locals.Ints[NaturalWeapons.PickLocal + 1] = 2;                             // a script says the second
        Assert.Equal([tail], NaturalWeapons.Alternatives(w, croc, Plan(), small).Where(p => !p.Extra).Select(p => p.Weapon!));

        var (cw, carea) = Pond(classic: true);
        var cc = Spawn(cw, carea, new Vector3(5, 5, 0), 4);
        Assert.Equal(3, NaturalWeapons.Alternatives(cw, cc, Plan(), null).Count);       // the classic rules: all
    }

    [DataFact]
    public void ASetOfNaturalWeaponsStrikesTogetherAndTheGroupChoosesBetweenSets()
    {
        var (w, area) = Pond();
        var elephant = Spawn(w, area, new Vector3(5, 5, 0), 5);
        var costs = w.Resources.TwoDA("iprp_monstcost");
        int Cost(int n, int d) { for (int r = 1; r < costs.RowCount; r++) if (costs.GetInt(r, "NumDice", -1) == n && costs.GetInt(r, "Die", -1) == d) return r; return -1; }
        Item Weapon(int n, int d, int set, int count = 1)
        {
            var i = new Item { BaseItem = 70 };
            i.Properties.Add(new ItemProperty { Type = CombatK.IpMonsterDamage, CostTableValue = Cost(n, d) });
            i.Locals.Ints[NaturalWeapons.AltLocal] = 1;
            i.Locals.Ints[NaturalWeapons.SetLocal] = set;
            if (count != 1) i.Locals.Ints[NaturalWeapons.CountLocal] = count;
            return i;
        }
        var gore = Weapon(2, 8, 1);                                                  // set 1: the gore alone
        var slam = Weapon(2, 6, 2);                                                  // set 2: the slam and two stomps
        var stomp = Weapon(2, 6, 2, count: 2);
        List<PlannedAttack> Plan() => [new() { Weapon = gore }, new() { Weapon = slam }, new() { Weapon = stomp }, new() { Weapon = stomp }];
        var weapons = NaturalWeapons.Alternatives(w, elephant, Plan(), null).Select(p => p.Weapon!).ToList();
        Assert.Equal([slam, stomp, stomp], weapons);                                // 3 strikes worth 7 + 7 + 7 beat the gore's 9
        elephant.Locals.Ints[NaturalWeapons.PickLocal + 1] = 1;                      // a script picks the gore (the first)
        Assert.Equal([gore], NaturalWeapons.Alternatives(w, elephant, Plan(), null).Select(p => p.Weapon!));
        elephant.Locals.Ints[NaturalWeapons.PickLocal + 1] = 3;                      // or a weapon of the other set: the whole set
        Assert.Equal([slam, stomp, stomp], NaturalWeapons.Alternatives(w, elephant, Plan(), null).Select(p => p.Weapon!));
    }

    [DataFact]
    public void ASwimmerWithAJetShootsAwayOnItsOwnWhenBesiegedOrHurt()
    {
        var (w, area) = Pond();
        var squid = Spawn(w, area, new Vector3(30, 20, -1), 3, faction: 1);
        squid.Locals.Ints["OW_SWIM"] = 30;
        squid.Locals.Ints[ForkAquatic.JetLocal] = 40;
        Creature Foe(Creature of, Vector3 at) { var f = Spawn(w, area, at, 3); w.Factions.SetPersonal(of, f, 0); w.Factions.SetPersonal(f, of, 0); return f; }
        var foe = Foe(squid, new Vector3(28, 20, -1));
        Assert.True(w.Factions.IsEnemyOf(squid, foe));
        var system = w.System<ForkAquatic>();
        system.Step(1f);
        Assert.Equal(30f, squid.Position.X, 0.1f);                                  // one foe, full health: it stays
        squid.CurrentHitPoints = 30;                                                 // under half
        system.Step(1f);
        Assert.InRange(squid.Position.X, 41.5f, 43f);                                // away from the foe
        var far = Spawn(w, area, new Vector3(50, 30, -1), 3, faction: 1);
        far.Locals.Ints["OW_SWIM"] = 30; far.Locals.Ints[ForkAquatic.JetLocal] = 40;
        Foe(far, new Vector3(48, 30, -1)); Foe(far, new Vector3(50, 32, -1));
        system.Step(1f);                                                             // two foes close: besieged
        Assert.NotEqual(50f, far.Position.X);
        var shy = Spawn(w, area, new Vector3(30, 5, -1), 3, faction: 1);
        shy.Locals.Ints["OW_SWIM"] = 30; shy.Locals.Ints[ForkAquatic.JetLocal] = 40; shy.Locals.Ints[ForkAquatic.JetNoAiLocal] = 1;
        shy.CurrentHitPoints = 10;
        Foe(shy, new Vector3(28, 5, -1));
        system.Step(1f);
        Assert.Equal(30f, shy.Position.X, 0.1f);                                    // the AI is off for it
    }
}
