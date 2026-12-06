using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 106: grafts (Rules.ForkGraft): body places, limits, the hit points given up, making, the graft pool, removal.</summary>
public class ForkGraftTests
{
    const int Sorcerer = 9, GraftFeat = 2, GivenFeat = 3;
    const int Bones = 0, Muscle = 1, Eyes = 2, Legs = 3, BoneArm = 4, Cheap = 5, Tentacle = 7, Wing = 8, Scales = 9, Spell = 107;

    static (World W, Creature Pc) Setup() => Setup(out _);

    static (World W, Creature Pc) Setup(out ModuleTransitionTests.Fixture fixture, out OpenWinter.Net.LoopbackConnection client)
    {
        var made = Setup(out var f);
        (fixture, client) = (f.F, f.Client);
        return made;
    }

    static (World W, Creature Pc) Setup(out (ModuleTransitionTests.Fixture F, OpenWinter.Net.LoopbackConnection Client) joined)
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, client) = f.Join("Grafter");
        joined = (f, client);
        var w = f.Server.World;
        var pc = session.Creature!;
        pc.Classes.Clear();
        pc.Classes.Add(new CreatureClass { Class = Sorcerer, Level = 6 });
        pc.Feats.Remove(GraftFeat); pc.Feats.Remove(GivenFeat);
        CreatureRules.EnsureInit(w, pc);
        pc.Experience = CreatureRules.XPForLevel(w, 6) + 1000;
        ForkBeholderTests.Table(w, ForkGraft.TypeTable,
            "   Label Feat CreatorRace Limit Exclusive OneDay IdleDays Reuse WitherDays NotRaces Host Lab\n" +
            $"0 SILTH {GraftFeat} **** 2 1 **** **** **** **** **** **** ****\n" +
            $"1 UNDEAD {GraftFeat} 200 0 0 **** **** **** **** **** **** 1\n" +
            $"2 ABOL {GraftFeat} **** 0 0 **** **** **** 3 **** 1 ****\n" +
            $"3 ELEM {GraftFeat} **** 5 0 1 7 4d6 **** **** **** ****\n");
        ForkBeholderTests.Table(w, ForkGraft.Table,
            "   Label Type Slot Price XP HP Feats Script RaceReq Spells\n" +
            $"0 Bones SILTH FLESH 110000 **** 4 {GivenFeat} **** **** ****\n" +
            "1 Muscle SILTH FLESH 110000 **** 0 **** **** **** ****\n" +
            "2 Eyes SILTH HEAD 60000 **** 2 **** **** **** ****\n" +
            "3 Legs SILTH LEGS 91000 **** 0 **** **** **** ****\n" +
            "4 BoneArm UNDEAD ARMS 16000 **** 0 **** **** **** ****\n" +
            "5 Cheap SILTH SKIN 2000 **** 1 **** **** **** ****\n" +
            "6 Gills **** **** 100 **** 0 **** **** 250 ****\n" +
            "7 Tentacle ABOL ARMS 1000 **** 0 **** **** **** ****\n" +
            "8 Wing ELEM ARMS 3000 **** 0 **** **** **** ****\n" +
            $"9 Scales SILTH TAIL 1000 **** 0 **** **** **** {Spell}\n");
        return (w, pc);
    }

    [DataFact]
    public void A_body_has_one_graft_a_place_and_pays_in_hit_points()
    {
        var (w, pc) = Setup();
        int max = CreatureRules.MaxHitPoints(w, pc);
        Assert.Equal(ForkGraft.Ok, ForkGraft.Install(w, pc, Bones));
        Assert.True(ForkGraft.Has(pc, Bones));
        Assert.Equal(max - 4, CreatureRules.MaxHitPoints(w, pc));
        Assert.Equal(max - 4, pc.MaxHitPoints);
        Assert.Contains(GivenFeat, pc.Feats);
        Assert.Equal(Bones, ForkGraft.InSlot(w, pc, "flesh"));

        Assert.Equal(ForkGraft.HasIt, ForkGraft.Install(w, pc, Bones));
        Assert.Equal(ForkGraft.SlotTaken, ForkGraft.Install(w, pc, Muscle));
        Assert.Equal(ForkGraft.BearerRace, ForkGraft.Fits(w, pc, 6));
        Assert.Equal(ForkGraft.Ok, ForkGraft.Install(w, pc, Eyes));
        Assert.Equal(max - 6, CreatureRules.MaxHitPoints(w, pc));
        Assert.Equal(ForkGraft.LimitReached, ForkGraft.Install(w, pc, Legs));       // two of the kind at most
        Assert.Equal(ForkGraft.OtherKind, ForkGraft.Install(w, pc, BoneArm));       // the kind suffers no other
        Assert.Equal(ForkGraft.Ok, ForkGraft.Install(w, pc, Legs, force: true));
        Assert.Equal(new[] { Bones, Eyes, Legs }, ForkGraft.List(pc));

        Assert.Equal(ForkGraft.Ok, ForkGraft.Remove(w, pc, Bones));
        Assert.DoesNotContain(GivenFeat, pc.Feats);
        Assert.Equal(max - 2, CreatureRules.MaxHitPoints(w, pc));
        Assert.Equal(ForkGraft.NotWorn, ForkGraft.Remove(w, pc, Bones));
        Assert.Equal(ForkGraft.NoSuch, ForkGraft.Install(w, pc, 99));
    }

    [DataFact]
    public void Making_a_graft_takes_gold_xp_and_days()
    {
        var (w, pc) = Setup();
        int xp = pc.Experience;
        pc.Gold = 500;
        Assert.Equal(ForkGraft.UnknownKind, ForkGraft.Begin(w, pc, pc, Cheap));
        pc.Feats.Add(GraftFeat);
        Assert.Equal(ForkGraft.MakerRace, ForkGraft.Refusal(w, pc, pc, BoneArm));   // that kind is its makers' own
        pc.Locals.Ints[ForkGraft.KnowLocal + "UNDEAD"] = 1;                         // graft mastery asks no race
        Assert.Equal(ForkGraft.NoPlace, ForkGraft.Refusal(w, pc, pc, BoneArm));    // that kind wants a fitted place
        pc.Area!.Locals.Ints[ForkGraft.LabLocal] = 1;
        Assert.Equal(ForkGraft.NoGold, ForkGraft.Refusal(w, pc, pc, BoneArm));
        Assert.Equal((1000, 80, 0, 16), ForkGraft.Cost(w, pc, pc, Cheap));
        Assert.Equal(ForkGraft.NoGold, ForkGraft.Begin(w, pc, pc, Cheap));
        pc.Gold = 1500;
        pc.Experience = CreatureRules.XPForLevel(w, 6) + 10;
        Assert.Equal(ForkGraft.NoXp, ForkGraft.Begin(w, pc, pc, Cheap));            // never at the cost of a level
        pc.Experience = xp;

        Assert.Equal(ForkGraft.Ok, ForkGraft.Begin(w, pc, pc, Cheap));
        Assert.Equal(500, pc.Gold);
        Assert.Equal(xp - 80, pc.Experience);
        Assert.False(ForkGraft.Has(pc, Cheap));
        Assert.Equal(16, ForkGraft.Work(w, pc));                               // two days of eight hours
        Assert.Equal(ForkGraft.Busy, ForkGraft.Begin(w, pc, pc, Eyes));
        Assert.Equal((Cheap, false, pc), ForkGraft.Job(w, pc));

        long before = w.Clock.TotalMs;
        Assert.True(ForkGraft.Skip(w, pc, force: true));
        Assert.Equal(32 * w.Clock.HourMs, w.Clock.TotalMs - before);                // a sitting, the night, a sitting
        Assert.True(ForkGraft.Has(pc, Cheap));
        Assert.Null(ForkGraft.Job(w, pc));
        Assert.Equal(0, ForkGraft.Work(w, pc));

        // Taking it out: eight hours for one who knows the kind.
        Assert.Equal(ForkGraft.NotWorn, ForkGraft.BeginRemoval(w, pc, pc, Eyes));
        Assert.Equal(ForkGraft.Ok, ForkGraft.BeginRemoval(w, pc, pc, Cheap));
        Assert.Equal(ForkGraft.RemovalHours, ForkGraft.Work(w, pc));
        Assert.True(ForkGraft.Has(pc, Cheap));
        Assert.True(ForkGraft.Skip(w, pc, force: true));
        Assert.False(ForkGraft.Has(pc, Cheap));

        // Work that is dropped is lost.
        pc.Gold = 1000;
        Assert.Equal(ForkGraft.Ok, ForkGraft.Begin(w, pc, pc, Cheap));
        Assert.True(ForkGraft.Cancel(pc));
        Assert.Equal(0, pc.Gold);
        Assert.False(ForkGraft.Has(pc, Cheap));
    }

    [DataFact]
    public void The_graft_pool_pays_first_and_fills_again_with_a_level()
    {
        var (w, pc) = Setup();
        pc.Feats.Add(GraftFeat);
        pc.Gold = 100000;
        int xp = pc.Experience;
        Assert.Equal(0, ForkGraft.Pool(w, pc));
        ForkBeholderTests.Table(w, ForkGraft.PoolTable, $"   Class Level XP\n0 {Sorcerer} 1 500\n1 {Sorcerer} 7 2500\n");
        ForkBeholderTests.Cells(w, "classes", (Sorcerer, "ForkGraftFast", "6"));
        Assert.Equal(500, ForkGraft.Pool(w, pc));
        Assert.Equal((1000, 80, 80, 2), ForkGraft.Cost(w, pc, pc, Cheap));          // on oneself: all from the pool; hours, not days

        var other = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, Race = pc.Race, Name = new LocString("Patient") };
        other.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
        w.AddToArea(other, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0, exact: true, enterEvent: false);
        Assert.Equal((1000, 80, 40, 2), ForkGraft.Cost(w, pc, other, Cheap));       // on another: half at most

        Assert.Equal(ForkGraft.Ok, ForkGraft.Begin(w, pc, other, Cheap));
        Assert.Equal(460, ForkGraft.Pool(w, pc));
        Assert.Equal(xp - 40, pc.Experience);
        Assert.Equal(2, ForkGraft.Work(w, pc));
        Assert.True(ForkGraft.Skip(w, pc, force: true));
        Assert.True(ForkGraft.Has(other, Cheap));
        Assert.False(ForkGraft.Has(pc, Cheap));

        pc.Classes[0].Level = 7;                                                     // a level gained: a new pool, the rest lost
        Assert.Equal(2500, ForkGraft.Pool(w, pc));

        // Too far to work on.
        other.Position = pc.Position + new Vector3(30, 0, 0);
        Assert.Equal(ForkGraft.TooFar, ForkGraft.Begin(w, pc, other, Eyes));
    }

    static Creature Patient(World w, Creature pc)
    {
        var other = new Creature { RulesInitialised = true, CurrentHitPoints = 30, MaxHitPoints = 30, Race = pc.Race, Name = new LocString("Patient") };
        other.Classes.Add(new CreatureClass { Class = 4, Level = 5 });
        w.AddToArea(other, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0, exact: true, enterEvent: false);
        return other;
    }

    [DataFact]
    public void A_broken_sitting_is_a_day_lost_and_nothing_more()
    {
        var (w, pc) = Setup();
        pc.Feats.Add(GraftFeat);
        pc.Gold = 1000;
        Assert.Equal(ForkGraft.Ok, ForkGraft.Begin(w, pc, pc, Cheap));
        Assert.True(ForkGraft.Working(pc));
        var sitting = Assert.IsType<ForkGraft.GraftWorkAction>(pc.Actions[^1]);
        w.Clock.AddHours(5);
        sitting.Cancel(w, pc);                                                       // another order: the five hours count for nothing
        pc.Actions.Remove(sitting);
        Assert.False(ForkGraft.Working(pc));
        Assert.Equal(16, ForkGraft.Work(w, pc));
        Assert.Equal(0, pc.Gold);

        Assert.Equal(ForkGraft.Ok, ForkGraft.Resume(w, pc));                         // the day's work can be tried again
        w.Clock.AddHours(8);
        Assert.Equal(8, ForkGraft.Work(w, pc));
        Assert.False(ForkGraft.Working(pc));
        Assert.Equal(ForkGraft.TooSoon, ForkGraft.Resume(w, pc));                    // eight hours a day
        w.Clock.AddHours(16);
        Assert.Equal(ForkGraft.Ok, ForkGraft.Resume(w, pc));
        Assert.Equal(ForkGraft.Ok, ForkGraft.Resume(w, pc));                         // already at it
        Assert.False(ForkGraft.Has(pc, Cheap));
        w.Clock.AddHours(8);
        Assert.Equal(0, ForkGraft.Work(w, pc));
        Assert.True(ForkGraft.Has(pc, Cheap));

        // The body walking off breaks the sitting too.
        var other = Patient(w, pc);
        Assert.Equal(ForkGraft.Ok, ForkGraft.BeginRemoval(w, pc, pc, Cheap));
        Assert.True(ForkGraft.Cancel(pc));
        Assert.Equal(ForkGraft.Ok, ForkGraft.BeginRemoval(w, pc, other, Cheap) == ForkGraft.NotWorn ? ForkGraft.Install(w, other, Legs) : 0);
        Assert.Equal(ForkGraft.Ok, ForkGraft.BeginRemoval(w, pc, other, Legs));
        var removal = (ForkGraft.GraftWorkAction)pc.Actions[^1];
        other.Position += new Vector3(30, 0, 0);
        Assert.Equal(ActionStatus.Failed, removal.Step(w, pc, 0.1f));
        Assert.False(ForkGraft.Working(pc));
        Assert.True(ForkGraft.Has(other, Legs));
        Assert.Equal(ForkGraft.TooFar, ForkGraft.Resume(w, pc));
        other.Position = pc.Position + new Vector3(1, 0, 0);
        Assert.True(ForkGraft.Skip(w, pc, force: true));
        Assert.False(ForkGraft.Has(other, Legs));
    }

    [DataFact]
    public void An_unfinished_graft_left_alone_dies_and_one_day_kinds_pay_xp_at_the_end()
    {
        var (w, pc) = Setup();
        pc.Feats.Add(GraftFeat);
        pc.Gold = 3000;
        int xp = pc.Experience;
        Assert.Equal((1500, 120, 0, 8), ForkGraft.Cost(w, pc, pc, Wing));           // one day whatever the price
        Assert.Equal(ForkGraft.Ok, ForkGraft.Begin(w, pc, pc, Wing));
        Assert.Equal(xp, pc.Experience);                                             // not before it is in
        Assert.Equal(1500, pc.Gold);
        Assert.True(ForkGraft.Skip(w, pc, force: true));
        Assert.True(ForkGraft.Has(pc, Wing));
        Assert.Equal(xp - 120, pc.Experience);
        Assert.Equal(ForkGraft.Ok, ForkGraft.Remove(w, pc, Wing));

        Assert.Equal(ForkGraft.Ok, ForkGraft.Begin(w, pc, pc, Wing));
        ((ForkGraft.GraftWorkAction)pc.Actions[^1]).Cancel(w, pc);
        w.Clock.AddHours(6 * 24);
        Assert.Equal(8, ForkGraft.Work(w, pc));
        w.Clock.AddHours(25);                                                        // seven days without work
        Assert.Equal(0, ForkGraft.Work(w, pc));
        Assert.Null(ForkGraft.Job(w, pc));
        Assert.False(ForkGraft.Has(pc, Wing));
        Assert.Equal(0, pc.Gold);
        Assert.Equal(xp - 120, pc.Experience);
    }

    [DataFact]
    public void The_making_uses_up_the_spells_it_asks_at_each_sitting()
    {
        var (w, pc) = Setup();
        pc.Feats.Add(GraftFeat);
        pc.Gold = 5000;
        pc.Classes[0].KnownSpells[1].Remove(Spell);
        Assert.Equal(Spell, ForkGraft.MissingSpell(w, pc, Scales));
        Assert.Equal(ForkGraft.NoSpell, ForkGraft.Begin(w, pc, pc, Scales));
        Assert.Equal(5000, pc.Gold);
        Assert.Equal(-1, ForkGraft.MissingSpell(w, pc, Cheap));

        pc.Abilities[NwRules.AbilityCha] = 16;
        pc.Classes[0].KnownSpells[1].Add(Spell);
        int ready = CreatureRules.SpellCount(w, pc, Spell);
        Assert.True(ready > 1);
        Assert.Equal(ForkGraft.Ok, ForkGraft.Begin(w, pc, pc, Scales));
        Assert.Equal(ready - 1, CreatureRules.SpellCount(w, pc, Spell));            // one casting went into it
        Assert.True(ForkGraft.Skip(w, pc, force: true));
        Assert.True(ForkGraft.Has(pc, Scales));
        Assert.Equal(ready - 1, CreatureRules.SpellCount(w, pc, Spell));

        // Known but none left today: the sitting cannot start.
        Assert.Equal(ForkGraft.Ok, ForkGraft.Remove(w, pc, Scales));
        for (int i = 0; i < 20 && CreatureRules.SpellCount(w, pc, Spell) > 0; i++) CreatureRules.SpendSpell(w, pc, Spell);
        Assert.Equal(ForkGraft.NoSpell, ForkGraft.Begin(w, pc, pc, Scales));
        Assert.Equal(4500, pc.Gold);
    }

    [DataFact]
    public void A_graft_on_the_wrong_body_withers_and_drops_off()
    {
        var (w, pc) = Setup();
        ForkGraft.Die = _ => 4;
        try
        {
            Assert.Equal(5, ForkGraft.Roll("1d4+1"));
            Assert.Equal(8, ForkGraft.Roll("2d4"));
            Assert.Equal(3, ForkGraft.Roll("3"));
        }
        finally { ForkGraft.Die = null; }

        Assert.False(ForkGraft.Suits(w, pc, Tentacle));                              // not one of the aboleths' own
        Assert.False(ForkGraft.Suits(w, pc, 6));
        Assert.Equal(ForkGraft.BearerRace, ForkGraft.Fits(w, pc, 6));               // no withering for that kind: refused
        Assert.Equal(ForkGraft.Ok, ForkGraft.Install(w, pc, Tentacle));
        Assert.Equal(72, ForkGraft.WitherLeft(w, pc, Tentacle));
        w.Clock.AddHours(71);
        Assert.Equal(0, ForkGraft.Wither(w, pc));
        Assert.Equal(1, ForkGraft.WitherLeft(w, pc, Tentacle));
        w.Clock.AddHours(1);
        Assert.Equal(1, ForkGraft.Wither(w, pc));
        Assert.False(ForkGraft.Has(pc, Tentacle));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkGraft.WitheringLocal));

        pc.Locals.Ints[ForkGraft.HostLocal + "ABOL"] = 1;                            // a body the aboleths made their own
        Assert.True(ForkGraft.Suits(w, pc, Tentacle));
        Assert.Equal(ForkGraft.Ok, ForkGraft.Install(w, pc, Tentacle));
        Assert.Equal(0, ForkGraft.WitherLeft(w, pc, Tentacle));
        Assert.True(ForkGraft.SetWither(w, pc, Tentacle, 2));                        // a script's own count
        Assert.Equal(2, ForkGraft.WitherLeft(w, pc, Tentacle));
        Assert.True(ForkGraft.SetWither(w, pc, Tentacle, 0));
        w.Clock.AddHours(5);
        Assert.Equal(0, ForkGraft.Wither(w, pc));
        Assert.True(ForkGraft.Has(pc, Tentacle));
        pc.Locals.Ints[ForkGraft.UnfitLocal] = 1;
        Assert.False(ForkGraft.Suits(w, pc, Tentacle));
        Assert.True(ForkGraft.Suits(w, pc, Cheap));                                  // that kind asks nothing of the body
    }

    [DataFact]
    public void A_graft_taken_out_with_care_goes_into_another_body_within_a_day()
    {
        var (w, pc) = Setup();
        pc.Feats.Add(GraftFeat);
        pc.Gold = 100;
        int xp = pc.Experience;
        var other = Patient(w, pc);
        other.Abilities[NwRules.AbilityCon] = 18;
        Assert.Equal(ForkGraft.Ok, ForkGraft.Install(w, pc, Wing));
        Assert.Equal(ForkGraft.Ok, ForkGraft.BeginRemoval(w, pc, pc, Wing));
        Assert.True(ForkGraft.Skip(w, pc, force: true));
        Assert.False(ForkGraft.Has(pc, Wing));
        Assert.Equal(24, ForkGraft.Spare(w, pc, Wing));

        Assert.Equal((0, 0, 0, 8), ForkGraft.Cost(w, pc, other, Wing));             // one sitting, nothing paid
        ForkGraft.Die = _ => 3;
        try
        {
            Assert.Equal(ForkGraft.Ok, ForkGraft.Begin(w, pc, other, Wing));
            Assert.Equal(0, ForkGraft.Spare(w, pc, Wing));
            Assert.True(ForkGraft.Skip(w, pc, force: true));
        }
        finally { ForkGraft.Die = null; }
        Assert.True(ForkGraft.Has(other, Wing));
        Assert.Equal(100, pc.Gold);
        Assert.Equal(xp, pc.Experience);
        var harm = Assert.Single(other.Effects, e => e.Type == NwRules.EffectAbilityDecrease);
        Assert.Equal((NwRules.AbilityCon, 12), (harm.Ints[0], harm.Ints[1]));      // 4d6 Constitution damage

        // Ripped out, or left a day: nothing to use again. A kind without Reuse leaves no spare.
        Assert.Equal(ForkGraft.Ok, ForkGraft.Remove(w, other, Wing));
        Assert.Equal(0, ForkGraft.Spare(w, pc, Wing));
        ForkGraft.SetSpare(w, pc, Wing, 24);
        w.Clock.AddHours(24);
        Assert.Equal(0, ForkGraft.Spare(w, pc, Wing));
        Assert.Equal(ForkGraft.NoGold, ForkGraft.Refusal(w, pc, other, Wing));
        Assert.Equal(ForkGraft.Ok, ForkGraft.Install(w, pc, Cheap));
        Assert.Equal(ForkGraft.Ok, ForkGraft.BeginRemoval(w, pc, pc, Cheap));
        Assert.True(ForkGraft.Skip(w, pc, force: true));
        Assert.Equal(0, ForkGraft.Spare(w, pc, Cheap));
    }

    [DataFact]
    public void The_panel_is_told_what_can_be_made_what_is_worn_and_how_the_work_stands()
    {
        var (w, pc) = Setup();
        var status = w.System<OpenWinter.Game.Players.ForkStatus>();
        w.Step(0.1f);
        pc.Feats.Add(GraftFeat);
        pc.Gold = 1500;
        Assert.Empty(OpenWinter.Game.Players.ForkGraftPanel.Rows(w, pc));

        // What the maker could make, with the price and why not now.
        var offers = System.Text.Json.JsonSerializer.SerializeToElement(OpenWinter.Game.Players.ForkGraftPanel.Offers(w, pc, pc));
        Assert.Equal(pc.Id, offers.GetProperty("bearer").GetUInt32());
        Assert.Equal(-1, offers.GetProperty("job").GetInt32());
        var list = offers.GetProperty("offers").EnumerateArray().ToList();
        Assert.DoesNotContain(list, o => o.GetProperty("graft").GetInt32() == BoneArm);     // a kind it does not know
        var cheap = list.Single(o => o.GetProperty("graft").GetInt32() == Cheap);
        Assert.Equal(("Cheap", "SILTH", "SKIN", 1000, 80, 16, ForkGraft.Ok),
            (cheap.GetProperty("label").GetString(), cheap.GetProperty("kind").GetString(), cheap.GetProperty("slot").GetString(),
             cheap.GetProperty("gold").GetInt32(), cheap.GetProperty("xp").GetInt32(), cheap.GetProperty("hours").GetInt32(), cheap.GetProperty("code").GetInt32()));
        Assert.Equal(ForkGraft.NoGold, list.Single(o => o.GetProperty("graft").GetInt32() == Bones).GetProperty("code").GetInt32());
        var scales = list.Single(o => o.GetProperty("graft").GetInt32() == Scales);
        Assert.Equal((ForkGraft.NoSpell, Spell), (scales.GetProperty("code").GetInt32(), scales.GetProperty("missingSpell").GetInt32()));

        // The panel's own requests start the work; a graft it cannot make is refused as a script's call is.
        Assert.True(OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "graft-offers", "{}"));
        Assert.True(OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "graft-begin", "{\"graft\":" + Bones + "}"));
        Assert.Null(ForkGraft.Job(w, pc));
        Assert.True(OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "graft-begin", "{\"graft\":" + Cheap + "}"));
        Assert.Equal(Cheap, ForkGraft.Job(w, pc)!.Value.Graft);
        Assert.Equal(500, pc.Gold);

        // The work is a bar with its hours as an argument, and three buttons.
        var rows = OpenWinter.Game.Players.ForkGraftPanel.Rows(w, pc).ToList();
        var job = rows.Single(r => r.Id == "graft/job");
        Assert.Equal((OpenWinter.Game.Players.StatusKind.Bar, "Cheap", "16", 16.0, true), (job.Kind, job.Title, job.ValueArgs[0], job.Max, job.On));
        Assert.Equal([pc.Id], job.Objects);
        Assert.Equal("Already at work", rows.Single(r => r.Id == "graft/job/resume").Disabled);
        Assert.Contains(status.Rows(pc).Own, r => r.Id == "graft/job/cancel");

        // Passing the time from the panel finishes it; the graft is then a row of its own.
        Assert.True(OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "status-act", "{\"act\":\"graft-skip\",\"id\":\"graft/job/skip\"}"));
        Assert.Null(ForkGraft.Job(w, pc));
        Assert.True(ForkGraft.Has(pc, Cheap));
        var own = Assert.Single(OpenWinter.Game.Players.ForkGraftPanel.Rows(w, pc));
        Assert.Equal(("graft/own/" + Cheap, "{0} hit points given up", "1"), (own.Id, own.Value, own.ValueArgs[0]));
        var worn = System.Text.Json.JsonSerializer.SerializeToElement(OpenWinter.Game.Players.ForkGraftPanel.Offers(w, pc, pc)).GetProperty("worn");
        Assert.Equal(Cheap, Assert.Single(worn.EnumerateArray()).GetProperty("graft").GetInt32());

        // Taking it out, then giving the work up.
        Assert.True(OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "graft-remove", "{\"graft\":" + Cheap + "}"));
        Assert.True(ForkGraft.Job(w, pc)!.Value.Removal);
        Assert.Equal("Taking it out: {0} hours of work left", OpenWinter.Game.Players.ForkGraftPanel.Rows(w, pc).Single(r => r.Id == "graft/job").Value);
        Assert.True(OpenWinter.Game.Requests.ClientRequests.Handle(w, pc, "status-act", "{\"act\":\"graft-cancel\",\"id\":\"graft/job/cancel\"}"));
        Assert.Null(ForkGraft.Job(w, pc));
        Assert.True(ForkGraft.Has(pc, Cheap));
    }

    [DataFact]
    public void The_hud_tells_whether_the_player_can_make_grafts()                     // 接口 334
    {
        var (w, pc) = Setup(out var f, out var client);
        bool last = false;
        bool Hud()                                                                     // sent only when something changed
        {
            f.Server.Tick(.3f);
            var hud = ModuleTransitionTests.Fixture.Drain(client).Select(b => new OpenWinter.Net.MessageReader(b))
                .Where(r => r.Type == OpenWinter.Net.MessageType.Notify).Select(OpenWinter.Net.NotifyMessage.Read).Where(n => n.Kind == "hud").ToList();
            if (hud.Count > 0) last = System.Text.Json.JsonDocument.Parse(hud[^1].Json).RootElement.GetProperty("self").GetProperty("canGraft").GetBoolean();
            return last;
        }
        Assert.False(ForkGraft.CanMakeAny(w, pc));
        Assert.False(Hud());
        pc.Feats.Add(GraftFeat);                                                       // a kind by its feat
        Assert.True(ForkGraft.CanMakeAny(w, pc));
        Assert.True(Hud());
        pc.Feats.Remove(GraftFeat);
        pc.Locals.Ints[ForkGraft.KnowLocal + "ELEM"] = 1;                              // a kind a script taught
        Assert.True(ForkGraft.CanMakeAny(w, pc));
        pc.Locals.Ints.Remove(ForkGraft.KnowLocal + "ELEM");
        Assert.False(ForkGraft.CanMakeAny(w, pc));
        Assert.False(Hud());
        ForkGraft.SetSpare(w, pc, Wing, 24);                                           // a spare at hand
        Assert.True(ForkGraft.CanMakeAny(w, pc));
        Assert.True(Hud());
        w.Clock.AddHours(25);
        Assert.False(ForkGraft.CanMakeAny(w, pc));
        Assert.False(Hud());
    }

    // ---- Request 465: a grafter hired for gold ----

    static Creature Hire(World w, Creature pc, string know = "SILTH")
    {
        var g = w.Creatures.FromTemplate(new GffStruct());
        w.Register(g);
        g.MaxHitPoints = g.CurrentHitPoints = 30;
        CreatureRules.EnsureInit(w, g);
        w.AddToArea(g, pc.Area!, pc.Position + new Vector3(1, 0, 0), 0, exact: true);
        g.Locals.Ints[ForkGraft.KnowLocal + know] = 1;
        return g;
    }

    [DataFact]
    public void AHiredGrafterTakesTheWholePriceAndNoExperienceAndMakesTheGraft()
    {
        var (w, pc) = Setup();
        var g = Hire(w, pc);
        pc.Gold = 5000;
        int xp = pc.Experience;
        Assert.Equal(2000, ForkGraftShop.Price(w, g, Cheap));
        Assert.Equal(ForkGraft.UnknownKind, ForkGraftShop.Refusal(w, pc, Hire(w, pc, "NONE"), pc, Cheap));
        Assert.Equal(ForkGraft.Ok, ForkGraftShop.Commission(w, pc, g, pc, Cheap));
        Assert.Equal(3000, pc.Gold);
        Assert.Equal(xp, pc.Experience);                                                       // the grafter bears the experience
        Assert.Equal(Cheap, ForkGraft.Job(w, g)?.Graft);
        Assert.Equal(pc, ForkGraft.Job(w, g)?.Bearer);
        Assert.Equal(ForkGraft.Busy, ForkGraftShop.Refusal(w, pc, g, pc, Scales));             // one graft at a time
        Assert.True(ForkGraft.Skip(w, g, force: true));
        Assert.True(ForkGraft.Has(pc, Cheap));
        Assert.Null(ForkGraft.Job(w, g));
        Assert.Equal(0u, ForkGraftShop.Payer(g));
    }

    [DataFact]
    public void ACommissionNeedsTheGoldAndTheShopListNarrowsAndPricesWhatIsMade()
    {
        var (w, pc) = Setup();
        var g = Hire(w, pc);
        pc.Gold = 100;
        Assert.Equal(ForkGraft.NoGold, ForkGraftShop.Refusal(w, pc, g, pc, Cheap));
        ForkBeholderTests.Table(w, ForkGraftShop.Table, "   Shop Graft PriceMult RemovePrice\n0 S1 Cheap 1.5 300\n1 S1 TYPE:UNDEAD **** ****\n");
        g.Locals.Strings[ForkGraftShop.ShopLocal] = "S1";
        Assert.Equal(3000, ForkGraftShop.Price(w, g, Cheap));                                   // 2000 x 1.5
        Assert.False(ForkGraftShop.Entry(w, g, Scales).Offered);                                // not on the list
        Assert.Equal(ForkGraft.UnknownKind, ForkGraftShop.Refusal(w, pc, g, pc, Scales));
        Assert.Equal(300, ForkGraftShop.Entry(w, g, Cheap).RemovePrice);
    }

    [DataFact]
    public void GivingUpAHiredWorkBringsBackThePartNotWorked()
    {
        var (w, pc) = Setup();
        var g = Hire(w, pc);
        pc.Gold = 4000;
        Assert.Equal(ForkGraft.Ok, ForkGraftShop.Commission(w, pc, g, pc, Cheap));
        Assert.Equal(2000, pc.Gold);
        Assert.Equal(2000, ForkGraftShop.Cancel(w, pc, g));                                      // nothing was worked yet
        Assert.Equal(4000, pc.Gold);
        Assert.Null(ForkGraft.Job(w, g));
        Assert.Equal(-1, ForkGraftShop.Cancel(w, pc, g));
    }


    // ---- Request 468: the grafters of the handbook ----

    const string Shops468 = "   Shop Graft PriceMult RemovePrice Name\n0 S1 Cheap 1.5 300 Fleshwarper\n1 S1 TYPE:UNDEAD **** **** ****\n2 S2 Cheap **** **** Illithid\n";

    [DataFact]
    public void AWorkshopGrafterIsMadeForEachPlayerAndShopAndTakesACommissionWithoutBeingNear()
    {
        var (w, pc) = Setup();
        ForkBeholderTests.Table(w, ForkGraftShop.Table, Shops468);
        Assert.True(ForkGraftWorkshop.Available(w));
        Assert.Equal(["S1", "S2"], ForkGraftWorkshop.Shops(w).Select(s => s.Shop));
        Assert.Equal("Fleshwarper", ForkGraftWorkshop.Shops(w)[0].Name);
        Assert.Equal(["UNDEAD"], ForkGraftWorkshop.Shops(w)[0].Kinds);
        var g1 = ForkGraftWorkshop.Of(w, pc, "s1")!;
        Assert.Same(g1, ForkGraftWorkshop.Of(w, pc, "S1"));
        Assert.NotSame(g1, ForkGraftWorkshop.Of(w, pc, "S2"));
        Assert.Null(ForkGraftWorkshop.Of(w, pc, "NOPE"));
        Assert.True(ForkGraftWorkshop.IsMine(g1, pc));
        pc.Gold = 5000;
        Assert.Equal(3000, ForkGraftShop.Price(w, g1, Cheap));                                  // the shop's own price
        Assert.Equal(ForkGraft.Ok, ForkGraftShop.Commission(w, pc, g1, pc, Cheap));              // no grafter standing at hand
        Assert.Equal(2000, pc.Gold);
        Assert.Equal(ForkGraft.Ok, ForkGraftShop.Commission(w, pc, ForkGraftWorkshop.Of(w, pc, "S2")!, pc, Cheap)); // another shop, another one
        Assert.True(ForkGraft.Near(w, g1, pc));
        pc.InCombat = true;
        Assert.False(ForkGraft.Near(w, g1, pc));                                                 // not while in a fight
    }

    [DataFact]
    public void AWorkshopCommissionComesBackFromThePlayerAfterTheGrafterIsLost()
    {
        var (w, pc) = Setup();
        ForkBeholderTests.Table(w, ForkGraftShop.Table, Shops468);
        var g = ForkGraftWorkshop.Of(w, pc, "S2")!;
        pc.Gold = 5000;
        Assert.Equal(ForkGraft.Ok, ForkGraftShop.Commission(w, pc, g, pc, Cheap));
        ForkGraftWorkshop.SaveAll(w, pc);
        Assert.Contains("OW_GRAFT_WS_S2", pc.Locals.Strings.Keys);
        w.Destroy(g);
        var back = ForkGraftWorkshop.Of(w, pc, "S2")!;
        Assert.NotSame(g, back);
        Assert.Equal(Cheap, ForkGraft.Job(w, back)?.Graft);
        Assert.Equal(pc, ForkGraft.Job(w, back)?.Bearer);
        Assert.Equal(2000, ForkGraftShop.Cancel(w, pc, back));
        ForkGraftWorkshop.Save(w, back, pc);
        Assert.DoesNotContain("OW_GRAFT_WS_S2", pc.Locals.Strings.Keys);
    }

    [DataFact]
    public void AGraftMasteryFeatLetsAMakerMakeAKindWhateverItsRace()
    {
        var (w, pc) = Setup();
        const int Mastery = 29207;
        ForkBeholderTests.Table(w, ForkGraft.TypeTable,
            "   Label Feat CreatorRace Limit Exclusive OneDay IdleDays Reuse WitherDays NotRaces Host Lab KnowFeat\n" +
            $"0 SILTH {GraftFeat} 200 2 1 **** **** **** **** **** **** **** {Mastery}\n");
        Assert.Equal(0, ForkGraft.Knows(w, pc, 0));
        pc.Feats.Add(Mastery);
        Assert.Equal(2, ForkGraft.Knows(w, pc, 0));
    }
}
