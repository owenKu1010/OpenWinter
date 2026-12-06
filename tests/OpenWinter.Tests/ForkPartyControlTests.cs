using System.Text.Json;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;
using OpenWinter.Game.SaveGames;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Party control (a fork addition): a player takes control of her own companions, switches between them and gets her character back; off unless switched on.</summary>
public class ForkPartyControlTests
{
    static Creature Companion(World w, Creature master, int type = AssociateService.Henchman)
    {
        var c = w.Creatures.FromBlueprint("nw_fm_bat01")!;
        c.Scripts.Clear(); w.AddToArea(c, master.Area!, master.Position, 0);
        AssociateService.Add(w, master, c, type); return c;
    }
    static void Request(LoopbackConnection client, string kind, object? data = null) =>
        client.Send(new ClientRequestMessage { Kind = kind, Json = JsonSerializer.Serialize(data ?? new { }) }.Write());
    static void On(World w) => ForkPartyControl.Choose(w, true);

    [DataFact]
    public void OffByDefaultAndTheModuleVariableDecidesOverTheHost()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!;
        var hench = Companion(w, master);
        Assert.False(ForkPartyControl.Enabled(w));
        Request(client, "party-control", new { target = hench.Id }); f.Server.Tick(.01f);
        Assert.Same(master, s.Creature);                                   // off: nothing happens
        Assert.NotNull(ForkPartyControl.Refusal(w, s, hench));
        On(w);
        Assert.True(ForkPartyControl.Enabled(w)); Assert.False(ForkPartyControl.FixedByModule(w));
        Assert.Null(ForkPartyControl.Refusal(w, s, hench));
        w.Module.Locals.Ints[ForkPartyControl.Switch] = -1;                // the module forbids it whatever the host wants
        Assert.False(ForkPartyControl.Enabled(w)); Assert.True(ForkPartyControl.FixedByModule(w));
        ForkPartyControl.Choose(w, false);
        w.Module.Locals.Ints[ForkPartyControl.Switch] = 1;                 // or always has it
        Assert.True(ForkPartyControl.Enabled(w));
        master.Area!.Locals.Ints[ForkPartyControl.AreaVeto] = 1;           // but not in an area that forbids it
        Assert.False(ForkPartyControl.Enabled(w, master.Area));
        Assert.NotNull(ForkPartyControl.Refusal(w, s, hench));
    }

    [DataFact]
    public void SwitchesFromCharacterToCompanionToAnotherAndBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!; On(w);
        var hench = Companion(w, master);
        var pet = Companion(w, master, AssociateService.AnimalCompanion);
        var summon = Companion(w, hench, AssociateService.Summoned);        // a henchman's summon serves the player too
        var system = w.System<ForkPartyControl>();
        Request(client, "party-control", new { target = hench.Id }); f.Server.Tick(.01f);
        Assert.Same(hench, s.Creature); Assert.Same(master, s.PlayerCreature);
        Assert.Same(hench, system.Controlled(s)); Assert.Same(master, ForkPartyControl.ControllerOf(hench));
        Request(client, "party-control", new { target = pet.Id }); f.Server.Tick(.01f);      // straight to another companion
        Assert.Same(pet, s.Creature); Assert.Same(master, s.PlayerCreature);
        Assert.Null(hench.Player); Assert.Null(ForkPartyControl.ControllerOf(hench));
        Request(client, "party-control", new { target = summon.Id }); f.Server.Tick(.01f);
        Assert.Same(summon, s.Creature);
        Request(client, "party-control", new { target = master.Id }); f.Server.Tick(.01f);   // naming her own character gives it back
        Assert.Same(master, s.Creature); Assert.True(master.IsPC); Assert.Null(s.FamiliarMaster);
        Assert.Null(system.Controlled(s));
        Request(client, "party-control", new { target = hench.Id }); f.Server.Tick(.01f);
        Request(client, "party-control-release"); f.Server.Tick(.01f);
        Assert.Same(master, s.Creature); Assert.Null(hench.Player); Assert.Null(master.FamiliarController);
    }

    [DataFact]
    public void TheHudMarksWhoCanBeTakenOverAndHerOwnCharacterWhileDriving()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!;
        var hench = Companion(w, master);
        var pet = Companion(w, master, AssociateService.AnimalCompanion);
        JsonElement Hud(Creature? subject = null)
        {
            f.Server.Tick(.3f);            // a driven companion and her own character each get a payload; the client reads its own
            subject ??= master;
            var messages = ModuleTransitionTests.Fixture.Drain(client).Select(b => new MessageReader(b))
                .Where(r => r.Type == MessageType.Notify).Select(NotifyMessage.Read).Where(n => n.Kind == "hud" && n.Subject == subject.Id).ToList();
            return JsonDocument.Parse(messages.Last().Json).RootElement.Clone();
        }
        JsonElement Row(JsonElement hud, Creature c) => hud.GetProperty("party").EnumerateArray().Single(p => p.GetProperty("id").GetUInt32() == c.Id);
        var off = Hud();
        Assert.False(Row(off, hench).GetProperty("canControl").GetBoolean());          // off: no portrait offers it
        On(w);
        var mine = Hud();
        Assert.Equal(0u, mine.GetProperty("self").GetProperty("owner").GetUInt32());
        Assert.True(Row(mine, hench).GetProperty("canControl").GetBoolean());
        Assert.True(Row(mine, pet).GetProperty("canControl").GetBoolean());
        Request(client, "party-control", new { target = hench.Id });
        var driving = Hud(hench);
        Assert.Equal(hench.Id, driving.GetProperty("self").GetProperty("id").GetUInt32());
        Assert.Equal(master.Id, driving.GetProperty("self").GetProperty("owner").GetUInt32());
        Assert.False(Row(driving, master).GetProperty("canControl").GetBoolean());     // going back is the owner marker's job
        Assert.True(Row(driving, pet).GetProperty("canControl").GetBoolean());         // straight on to another companion
        Request(client, "party-control", new { target = master.Id });
        Assert.Equal(0u, Hud().GetProperty("self").GetProperty("owner").GetUInt32());
    }

    static JsonElement Facts(World w, Creature pc, GameObject o) =>
        JsonSerializer.SerializeToElement(AbilityRequests.DescribeTarget(w, pc, o));

    [DataFact]
    public void TheRadialFactsOfferTakingOverAndGoingBack()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, _) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!;
        var hench = Companion(w, master);
        var pet = Companion(w, master, AssociateService.AnimalCompanion);
        Assert.False(Facts(w, master, hench).GetProperty("canControl").GetBoolean());       // off: no entry
        On(w);
        Assert.True(Facts(w, master, hench).GetProperty("canControl").GetBoolean());
        Assert.False(Facts(w, master, master).GetProperty("controlling").GetBoolean());
        Assert.True(w.System<ForkPartyControl>().Take(s, hench));
        var self = Facts(w, hench, hench);                                                   // her own radial while driving
        Assert.True(self.GetProperty("controlling").GetBoolean());
        Assert.False(self.GetProperty("canUnpossessFamiliar").GetBoolean());                // not the familiar's entry
        var own = Facts(w, hench, master);                                                   // her character left behind
        Assert.True(own.GetProperty("controlOwner").GetBoolean());
        Assert.False(own.GetProperty("canControl").GetBoolean());
        Assert.Equal(JsonValueKind.Null, own.GetProperty("party").ValueKind);               // no party ring on herself
        Assert.True(Facts(w, hench, pet).GetProperty("canControl").GetBoolean());          // another companion, from the driven one
        Assert.False(Facts(w, hench, pet).GetProperty("controlOwner").GetBoolean());
    }

    [DataFact]
    public void ACompanionUnderAnothersWillIsGivenBackAndCannotBeTakenOver()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, _) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!; On(w);
        // Plain creatures: the bat blueprint is immune to mind-affecting effects.
        Creature Plain(int type)
        {
            var c = new Creature { Tag = "plain", Faction = 1, CurrentHitPoints = 8, MaxHitPoints = 8 };
            w.AddToArea(c, master.Area!, master.Position, 0); AssociateService.Add(w, master, c, type); return c;
        }
        var hench = Plain(AssociateService.Henchman);
        var enemy = w.Creatures.FromBlueprint("nw_fm_bat01")!; enemy.Scripts.Clear();
        w.AddToArea(enemy, master.Area!, master.Position, 0);
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        var system = w.System<ForkPartyControl>();
        Assert.True(system.Take(s, hench));
        // An aboleth's enslavement or a vampire's dominate on the companion she drives: control comes back to her.
        w.System<OpenWinter.Game.Rules.EffectSystem>().Apply(new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_DOMINATED"], Creator = enemy.Id }, k.Permanent, hench, 0);
        Assert.True(ForkPartyControl.Ruled(w, hench));
        w.Step(.01f);
        Assert.Same(master, s.Creature);
        Assert.NotNull(ForkPartyControl.Refusal(w, s, hench));                  // and she can't go back while it lasts
        w.System<OpenWinter.Game.Rules.EffectSystem>().RemoveWhere(hench, e => e.Type == k["EFFECT_TYPE_DOMINATED"]);
        w.Step(.01f);
        Assert.False(ForkPartyControl.Ruled(w, hench));
        if (hench.Commandable) Assert.Null(ForkPartyControl.Refusal(w, s, hench));
        var pet = Plain(AssociateService.AnimalCompanion);
        w.System<OpenWinter.Game.Rules.EffectSystem>().Apply(new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_CHARMED"], Creator = enemy.Id }, k.Permanent, pet, 0);
        Assert.NotNull(ForkPartyControl.Refusal(w, s, pet));                    // charmed too
    }

    [DataFact]
    public void ACreatureSheDominatedIsHersToDriveUntilItIsFreed()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, _) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!; On(w);
        var slave = new Creature { Tag = "slave", Faction = 1, CurrentHitPoints = 8, MaxHitPoints = 8 };
        w.AddToArea(slave, master.Area!, master.Position, 0);
        var k = OpenWinter.Game.Scripting.EffectConstants.Of(w);
        var effects = w.System<OpenWinter.Game.Rules.EffectSystem>();
        // Her own dominate (or an enslavement script's): it joins her as a dominated associate.
        effects.Apply(new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_DOMINATED"], Creator = master.Id }, k.Permanent, slave, 0);
        w.Step(.01f);
        Assert.Equal(AssociateService.Dominated, slave.AssociateType);
        Assert.True(ForkPartyControl.Ruled(w, slave));                          // someone's will, to anyone else
        Assert.False(ForkPartyControl.Ruled(w, slave, master));                 // but hers to her
        Assert.False(slave.Commandable);                                        // the domination locks it
        Assert.Null(ForkPartyControl.Refusal(w, s, slave));                     // but not against her (request 191)
        Assert.True(w.System<ForkPartyControl>().Take(s, slave));
        Assert.Same(slave, s.Creature);
        Assert.True(slave.Commandable);                                         // lifted while she drives it
        Assert.True(w.System<ForkPartyControl>().Release(s));
        Assert.False(slave.Commandable);                                        // and locked again when she lets go
        Assert.True(w.System<ForkPartyControl>().Take(s, slave));
        // Freed (dispelled, run out, the slave's save): control comes back at once.
        effects.RemoveWhere(slave, e => e.Type == k["EFFECT_TYPE_DOMINATED"]);
        w.Step(.01f);
        Assert.Same(master, s.Creature);
        Assert.NotNull(ForkPartyControl.Refusal(w, s, slave));
        // A creature she only charmed is a friend, not a servant: not hers to drive.
        var friend = new Creature { Tag = "friend", Faction = 1, CurrentHitPoints = 8, MaxHitPoints = 8 };
        w.AddToArea(friend, master.Area!, master.Position, 0); AssociateService.Add(w, master, friend, AssociateService.Dominated);
        effects.Apply(new OpenWinter.Game.Scripting.Effect { Type = k["EFFECT_TYPE_CHARMED"], Creator = master.Id }, k.Permanent, friend, 0);
        Assert.NotNull(ForkPartyControl.Refusal(w, s, friend));
    }

    [DataFact]
    public void TheHostsChoiceGoesOnToTheNextModuleUnlessItSetsItItself()
    {
        using var f = new ModuleTransitionTests.Fixture();
        f.Join("Alice"); var old = f.Server.World;
        using var rm = OpenWinter.Aurora.Resources.ResMan.ForModule(old.Resources.Paths, f.Module("source"));
        var next = new World(rm); next.LoadModule();
        ForkPartyControl.Carry(old, next);
        Assert.False(ForkPartyControl.Enabled(next));                                        // off stays off
        On(old);
        ForkPartyControl.Carry(old, next);
        Assert.True(ForkPartyControl.Enabled(next));
        var fixedOff = new World(rm); fixedOff.LoadModule(); fixedOff.Module.Locals.Ints[ForkPartyControl.Switch] = -1;
        ForkPartyControl.Carry(old, fixedOff);
        Assert.False(ForkPartyControl.Enabled(fixedOff));
    }

    [DataFact]
    public void OnlyHerOwnLivingCompanionsHereAndNotForADungeonMaster()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, client) = f.Join("Alice"); var (b, _) = f.Join("Bob");
        var w = f.Server.World; var master = a.Creature!; On(w);
        var own = Companion(w, master);
        var foreign = Companion(w, b.Creature!);
        var stranger = w.Creatures.FromBlueprint("nw_fm_bat01")!; stranger.Scripts.Clear();
        w.AddToArea(stranger, master.Area!, master.Position, 0);
        void Refused(Creature target)
        {
            Assert.NotNull(ForkPartyControl.Refusal(w, a, target));
            Request(client, "party-control", new { target = target.Id }); f.Server.Tick(.01f);
            Assert.Same(master, a.Creature);
        }
        Refused(foreign); Refused(stranger); Refused(b.Creature!); Refused(master);
        own.Commandable = false; Refused(own); own.Commandable = true;
        a.IsDM = true; Refused(own); a.IsDM = false;
        Assert.Null(ForkPartyControl.Refusal(w, a, own));
        Assert.True(w.System<ForkPartyControl>().Take(a, own));
        Assert.NotNull(ForkPartyControl.Refusal(w, b, own));                // Bob can't take what Alice controls, nor her companion at all
        w.System<ForkPartyControl>().Release(a);
        own.CurrentHitPoints = -20; own.IsDead = true; Refused(own);
    }

    [DataFact]
    public void ControlGoesBackWhenItCanNoLongerBeHeld()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, _) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!; On(w);
        var system = w.System<ForkPartyControl>();
        var hench = Companion(w, master);
        Assert.True(system.Take(s, hench));
        ForkPartyControl.Choose(w, false); w.Step(.01f);                    // switched off
        Assert.Same(master, s.Creature); Assert.Null(system.Controlled(s));
        On(w); Assert.True(system.Take(s, hench));
        AssociateService.Remove(w, master, hench); w.Step(.01f);                    // dismissed
        Assert.Same(master, s.Creature);
        var pet = Companion(w, master, AssociateService.AnimalCompanion);
        Assert.True(system.Take(s, pet));
        w.Destroy(pet); w.Step(.01f);                                       // gone
        Assert.Same(master, s.Creature); Assert.Null(system.Controlled(s));
        var third = Companion(w, master);
        Assert.True(system.Take(s, third));
        master.Area!.Locals.Ints[ForkPartyControl.AreaVeto] = 1; w.Step(.01f);
        Assert.Same(master, s.Creature);
    }

    [DataFact]
    public void FamiliarPossessionIsUntouchedAndReleasedTheOldWayIsNoticed()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!;
        var system = w.System<ForkPartyControl>();
        var familiar = Companion(w, master, AssociateService.Familiar);
        Assert.True(w.System<FamiliarPossession>().Possess(s, familiar));   // the original possession, with party control off
        Assert.Null(system.Controlled(s)); Assert.Null(ForkPartyControl.ControllerOf(familiar));
        w.Step(.01f); Assert.Same(familiar, s.Creature);                    // party control leaves it alone
        Assert.False(system.Release(s)); Assert.Same(familiar, s.Creature);
        w.System<FamiliarPossession>().Unpossess(familiar);
        On(w);
        Request(client, "party-control", new { target = familiar.Id }); f.Server.Tick(.01f);
        Assert.Same(familiar, system.Controlled(s));
        Request(client, "unpossess-familiar"); f.Server.Tick(.01f);         // the original way back works too
        Assert.Same(master, s.Creature); Assert.Null(system.Controlled(s));
    }

    [DataFact]
    public void HerOwnCharacterStaysThePlayerCharacterWithAStandInUntilItDies()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!; On(w);
        var system = w.System<ForkPartyControl>(); var standIn = w.System<ForkStandIn>();
        var hench = Companion(w, master); var pet = Companion(w, master, AssociateService.AnimalCompanion);
        Assert.True(system.Take(s, hench));
        Assert.True(master.IsPC); Assert.False(hench.IsPC); Assert.True(hench.IsControlled); Assert.True(master.HasPlayer);
        Assert.Equal((hench.Id, StandInMode.Follow, true), standIn.Of(master) is { } a ? (a.Leader, a.Mode, a.Attack) : default);
        Assert.True(system.Take(s, pet));                                    // the stand-in follows whoever she drives now
        Assert.Equal(pet.Id, standIn.Of(master)!.Value.Leader);
        master.CurrentHitPoints = Math.Max(1, master.MaxHitPoints / 2); w.Step(.01f);
        Assert.Same(pet, s.Creature);                                        // hurt but standing: control stays
        ModuleTransitionTests.Fixture.Drain(client);
        ClientRequests.Handle(w, s.Creature!, "inventory", "{}");            // the companion's own inventory opens
        var notes = ModuleTransitionTests.Fixture.Drain(client).Select(b => new MessageReader(b))
            .Where(r => r.Type == MessageType.Notify).Select(NotifyMessage.Read).ToList();
        Assert.DoesNotContain(notes, n => n.Kind == "inventory-denied");
        master.CurrentHitPoints = -3; w.Step(.01f);                          // dying: control stays so the companion can save her
        Assert.Same(pet, s.Creature); Assert.True(s.PartyControl);
        Assert.Null(ForkPartyControl.Refusal(w, s, hench));                  // and she may switch to another companion meanwhile
        master.IsDead = true; w.Step(.01f);                                  // dead: control comes back, the stand-in goes
        Assert.Same(master, s.Creature); Assert.Null(standIn.Of(master)); Assert.False(s.PartyControl);
    }

    [DataFact]
    public void TheEngineRosterAsksTheseRulesAndAReleaseByOtherMeansDropsTheStandIn()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (a, client) = f.Join("Alice"); var (b, _) = f.Join("Bob"); var w = f.Server.World; var master = a.Creature!;
        var possession = w.System<FamiliarPossession>();
        var hench = Companion(w, master); w.Step(.01f);
        Assert.False(possession.CanControl(a, hench));                       // off: the roster says no
        On(w);
        Assert.True(possession.CanControl(a, hench));
        Assert.False(possession.CanControl(b, hench));
        Assert.True(w.System<ForkPartyControl>().Take(a, hench));
        Request(client, "unpossess-familiar"); f.Server.Tick(.01f);          // given back the original way
        Assert.Same(master, a.Creature); w.Step(.01f);
        Assert.Null(w.System<ForkStandIn>().Of(master));
    }

    static List<NotifyMessage> Notes(LoopbackConnection client, string kind) => ModuleTransitionTests.Fixture.Drain(client)
        .Select(b => new MessageReader(b)).Where(r => r.Type == MessageType.Notify).Select(NotifyMessage.Read).Where(n => n.Kind == kind).ToList();

    [DataFact]
    public void SheChoosesWhatHerOwnCharacterDoesWhileSheIsAway()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!; On(w);
        var system = w.System<ForkPartyControl>(); var standIn = w.System<ForkStandIn>();
        var hench = Companion(w, master); var pet = Companion(w, master, AssociateService.AnimalCompanion);
        Assert.True(system.Take(s, hench));
        Assert.False(Facts(w, hench, master).GetProperty("standInStay").GetBoolean());
        Assert.True(Facts(w, hench, master).GetProperty("standInAttack").GetBoolean());
        Request(client, "party-control-standin", new { stay = true }); f.Server.Tick(.01f);
        Assert.Equal((StandInMode.Stay, true), standIn.Of(master) is { } a ? (a.Mode, a.Attack) : default);
        Request(client, "party-control-standin", new { attack = false }); f.Server.Tick(.01f);   // the other choice stays as it was
        Assert.Equal((StandInMode.Stay, false), standIn.Of(master) is { } b ? (b.Mode, b.Attack) : default);
        Assert.True(Facts(w, hench, master).GetProperty("standInStay").GetBoolean());
        Assert.False(Facts(w, hench, master).GetProperty("standInAttack").GetBoolean());
        Assert.True(system.Take(s, pet));                                   // kept across a switch
        Assert.Equal((pet.Id, StandInMode.Stay, false), standIn.Of(master) is { } c ? (c.Leader, c.Mode, c.Attack) : default);
        Assert.True(system.Release(s));
        Assert.Null(standIn.Of(master));
        Assert.True(system.Take(s, hench));                                 // and the next time she goes
        Assert.Equal((StandInMode.Stay, false), standIn.Of(master) is { } d ? (d.Mode, d.Attack) : default);
        Request(client, "party-control-standin", new { stay = false, attack = true }); f.Server.Tick(.01f);
        Assert.Equal((StandInMode.Follow, true), standIn.Of(master) is { } e ? (e.Mode, e.Attack) : default);
        Assert.False(ForkPartyControl.Flag(master, ForkPartyControl.StandInStay));
        Assert.False(ForkPartyControl.Flag(master, ForkPartyControl.StandInHoldFire));
    }

    [DataFact]
    public void ACompanionNeverGivenABarGetsTheGeneratedOneTheFirstTime()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!; On(w);
        var hench = Companion(w, master);
        Assert.True(w.System<ForkPartyControl>().Take(s, hench));
        JsonElement Bar()
        {
            ModuleTransitionTests.Fixture.Drain(client);
            Request(client, "quickbar"); f.Server.Tick(.01f);
            return JsonDocument.Parse(Notes(client, "quickbar").Last(n => n.Subject == hench.Id).Json).RootElement.Clone();
        }
        var first = Bar();
        Assert.False(first.GetProperty("present").GetBoolean());          // the client builds it and sends it back
        Assert.True(first.GetProperty("authoritative").GetBoolean());
        Assert.False(first.GetProperty("localCache").GetBoolean());       // never from or into the player's own disk cache
        Request(client, "quickbar-set", new { creature = hench.Id, index = 3, slot = new { Kind = "mode", Id = 1 } }); f.Server.Tick(.01f);
        var kept = Bar();
        Assert.True(kept.GetProperty("present").GetBoolean());
        Assert.Equal("mode", kept.GetProperty("slots")[3].GetProperty("Kind").GetString());
        Assert.Empty(master.QuickbarEdits);
    }

    [DataFact]
    public void CastingLinesReachHerThroughWhomeverSheDrives()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, _) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!; On(w);
        var hench = Companion(w, master);
        const int barkskin = 21;
        Dictionary<uint, bool> Cast(Creature caster) => OpenWinter.Game.Spells.CastingLines.Start(w, caster, barkskin, _ => 0)!;
        Assert.Equal([master.Id], Cast(master).Keys);
        Assert.True(w.System<ForkPartyControl>().Take(s, hench));
        Assert.True(Assert.Single(Cast(master), p => p.Key == hench.Id).Value);     // her own character's cast, named
        Assert.True(Assert.Single(Cast(hench), p => p.Key == hench.Id).Value);      // the one she drives
        Assert.DoesNotContain(master.Id, Cast(hench).Keys);
    }

    [DataFact]
    public void ASwitchResendsTheTrapsAndRevealsNothingHidden()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (s, client) = f.Join("Alice"); var w = f.Server.World; var master = s.Creature!; On(w);
        var hench = Companion(w, master);
        var trap = OpenWinter.Game.WorldObjects.TrapSystem.CreateAt(w, 0, new Location(master.Area!.Id, master.Position, 0), 1f, "owtrap", 1, "", "")!;
        trap.Trap.DetectedBy.Add(master.Id); trap.Trap.Active = false;
        var sneak = new Creature { Tag = "sneak", Faction = 1, CurrentHitPoints = 8, MaxHitPoints = 8, StealthMode = true };
        w.AddToArea(sneak, master.Area!, master.Position, 0);
        w.Step(.01f); f.Server.Tick(.01f);
        ModuleTransitionTests.Fixture.Drain(client);
        Assert.True(w.System<ForkPartyControl>().Take(s, hench));
        Assert.Contains(Notes(client, "trap-detected"), n => n.Subject == trap.Id);
        w.Step(.01f); f.Server.Tick(.01f);
        Assert.DoesNotContain(Notes(client, "stealth-visibility"),
            n => n.Subject == sneak.Id && !JsonDocument.Parse(n.Json).RootElement.GetProperty("stealth").GetBoolean());
        Assert.True(w.System<ForkPartyControl>().Release(s));
        Assert.Contains(Notes(client, "trap-detected"), n => n.Subject == trap.Id);
    }

    [DataFact]
    public void ASaveTakenWhileDrivingAHenchmanLoadsOnHerOwnCharacter()
    {
        using var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; On(w);
        var hench = Companion(w, master);
        Assert.True(w.System<ForkPartyControl>().Take(s, hench));
        var snapshot = WorldSnapshot.Capture(w, out _);
        using var rm = OpenWinter.Aurora.Resources.ResMan.ForModule(w.Resources.Paths, f.Module("source"));
        var restoredWorld = new World(rm); restoredWorld.EnableScripts(); restoredWorld.LoadModule();
        var restored = WorldSnapshot.Apply(restoredWorld, snapshot);
        var pc = Assert.Single(restored.Players).Creature;
        Assert.Equal(master.Id, pc.Id);
        f.Server.SwapWorld(restoredWorld, _ => pc);
        Assert.Same(pc, s.Creature); Assert.True(pc.IsPC); Assert.False(s.PartyControl);
        Assert.True(ForkPartyControl.Enabled(restoredWorld));               // the host's choice went with the save
    }

    // 接口 505: save while driving, load, and see who she is driving afterwards. `edit` changes the loaded world before the swap.
    static (ModuleTransitionTests.Fixture F, PlayerSession S, Creature Pc, Creature? Driven, World Loaded, WorldSnapshot.Restored Restored)
        SaveAndLoad(Func<World, Creature, Creature>? pick = null, bool dropRecord = false)
    {
        var f = new ModuleTransitionTests.Fixture(); var (s, _) = f.Join("Alice");
        var w = f.Server.World; var master = s.Creature!; On(w);
        var hench = pick?.Invoke(w, master) ?? Companion(w, master);
        Assert.True(w.System<ForkPartyControl>().Take(s, hench));
        var snapshot = WorldSnapshot.Capture(w, out _);
        if (dropRecord) foreach (var p in snapshot["players"]!.AsArray()) p!.AsObject().Remove("control");
        using var rm = OpenWinter.Aurora.Resources.ResMan.ForModule(w.Resources.Paths, f.Module("source"));
        var loaded = new World(rm); loaded.EnableScripts(); loaded.LoadModule();
        var restored = WorldSnapshot.Apply(loaded, snapshot);
        var pc = Assert.Single(restored.Players).Creature;
        f.Server.SwapWorld(loaded, _ => pc, own => restored.PartyControl.GetValueOrDefault(own));
        return (f, s, pc, loaded.Get<Creature>(hench.Id), loaded, restored);
    }

    [DataFact]
    public void ASaveTakenWhileDrivingARememberedCompanionIsDrivenAgainAfterTheLoad()
    {
        var (f, s, pc, driven, w, restored) = SaveAndLoad();
        using var _ = f;
        Assert.Same(driven, restored.PartyControl[pc]);
        Assert.True(s.PartyControl); Assert.Same(pc, s.FamiliarMaster); Assert.Same(driven, s.Creature);
        Assert.True(pc.IsPC); Assert.False(driven!.IsPC); Assert.Same(s, driven.Player); Assert.Same(s, pc.FamiliarController);
        Assert.Same(driven, w.System<ForkPartyControl>().Controlled(s));
        // her own character is left with a stand-in, and she can give herself back
        Assert.True(w.System<ForkPartyControl>().Release(s));
        Assert.Same(pc, s.Creature); Assert.False(s.PartyControl);
    }

    [DataFact]
    public void ADrivenFamiliarComesBackAsPartyControlNotAsPossession()
    {
        var (f, s, pc, driven, w, _) = SaveAndLoad((w, m) => Companion(w, m, AssociateService.Familiar));
        using var _ = f;
        Assert.True(s.PartyControl); Assert.Same(driven, s.Creature);
        Assert.True(pc.IsPC);                                              // a possessed familiar would make the master a non-PC
    }

    [DataFact]
    public void ASaveWithoutTheRecordOrWithItsTargetGoneLeavesHerOnHerOwnCharacter()
    {
        var (f, s, pc, _, _, _) = SaveAndLoad(dropRecord: true);           // a save from before: back to her own character
        using (f) { Assert.Same(pc, s.Creature); Assert.False(s.PartyControl); Assert.Null(pc.FamiliarController); }

        var (f3, s3, pc3, d3, w3, _) = SaveAndLoad();
        using (f3)
        {
            Assert.True(s3.PartyControl);
            w3.System<ForkPartyControl>().Release(s3);
            d3!.CurrentHitPoints = -20; d3.IsDead = true;
            Assert.False(w3.System<ForkPartyControl>().Resume(s3, d3));   // dead: it stays with her own character
            Assert.Same(pc3, s3.Creature); Assert.False(s3.PartyControl);
            Assert.False(w3.System<ForkPartyControl>().Resume(s3, null)); // gone
            Assert.Same(pc3, s3.Creature);
        }
    }

    [DataFact]
    public void AResumedCompanionThatIsNoLongerHersOrElsewhereIsRefusedAsInPlay()
    {
        var (f, s, pc, driven, w, _) = SaveAndLoad();
        using var _ = f;
        w.System<ForkPartyControl>().Release(s);
        driven!.Master = GameObject.InvalidId;                             // dismissed
        Assert.False(w.System<ForkPartyControl>().Resume(s, driven));
        Assert.Same(pc, s.Creature); Assert.False(s.PartyControl);
    }
}
