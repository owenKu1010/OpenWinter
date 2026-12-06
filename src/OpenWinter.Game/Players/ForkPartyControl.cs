using System.Text.Json;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Conversations;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Society;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Players;

/// <summary>
/// Party control (a fork addition, off unless switched on: the character selection screen, or a module variable;
/// entries on the radial menus): a player takes direct control of one of
/// her own companions (henchman, animal companion, familiar, summoned creature, and theirs in turn), switches from one
/// to another, and gets her own character back. The engine's <see cref="FamiliarPossession.ControlCompanion"/> does
/// the switching and keeps her own character the player character; this system decides who may be taken over, gives
/// the character left behind a stand-in (<see cref="ForkStandIn"/>: follow the companion, fight back) and gives control
/// back when it may no longer be held.
/// </summary>
public sealed class ForkPartyControl : IWorldSystem
{
    /// <summary>The module variable (docs/FORK_API.md): 1 always on, -1 never, unset leaves it to the host (<see cref="HostChoice"/>).</summary>
    public const string Switch = "OW_PARTY_CONTROL";
    /// <summary>The host's wish, a module variable so that it goes with saved games; only read while <see cref="Switch"/> is unset.</summary>
    public const string HostChoice = "OW_PARTY_CONTROL_HOST";
    /// <summary>An area variable: nonzero forbids party control in that area.</summary>
    public const string AreaVeto = "OW_NO_PARTY_CONTROL";
    /// <summary>Variables on a player's character, saved with it: nonzero, the stand-in waits where it is, or doesn't fight back.</summary>
    public const string StandInStay = "OW_PARTY_STANDIN_STAY", StandInHoldFire = "OW_PARTY_STANDIN_NO_ATTACK";

    /// <summary>A variable on a companion, saved with it: nonzero, the computer takes its turns in turn-based combat.</summary>
    public const string TurnsByComputer = "OW_PARTY_TURN_COMPUTER";

    readonly World _world;
    /// <summary>The characters whose control the turns moved, each with what it controlled before the encounter.</summary>
    readonly Dictionary<uint, uint> _beforeTurns = new();
    /// <summary>Characters this system gave a stand-in, so that it takes away only its own.</summary>
    readonly HashSet<Creature> _standIns = new();

    public ForkPartyControl(World world) => _world = world;

    public static bool Enabled(World w)
    {
        int v = w.Module.Locals.Ints.GetValueOrDefault(Switch);
        return v == 1 || v == 0 && w.Module.Locals.Ints.GetValueOrDefault(HostChoice) == 1;
    }

    public static bool Enabled(World w, Area? area) =>
        Enabled(w) && (area == null || area.Locals.Ints.GetValueOrDefault(AreaVeto) == 0);

    /// <summary>The module decides (1 or -1), so the host can't.</summary>
    public static bool FixedByModule(World w) => w.Module.Locals.Ints.GetValueOrDefault(Switch) != 0;

    /// <summary>The host turns party control on or off where the module leaves it open.</summary>
    public static void Choose(World w, bool on)
    {
        if (on) w.Module.Locals.Ints[HostChoice] = 1;
        else w.Module.Locals.Ints.Remove(HostChoice);
        w.Module.Locals.Touch(HostChoice);
    }

    /// <summary>The campaign's next module keeps the host's choice, unless that module sets the switch itself.</summary>
    public static void Carry(World old, World next)
    {
        if (!FixedByModule(next) && old.Module.Locals.Ints.GetValueOrDefault(HostChoice) == 1) Choose(next, true);
    }

    /// <summary>The companion this connection controls, or null.</summary>
    public Creature? Controlled(PlayerSession session) => FamiliarPossession.Companion(session);

    /// <summary>The companion this player character's connection is driving under party control, or null (saved games record it, 接口 505).</summary>
    public static Creature? DrivenBy(Creature owner) =>
        owner.FamiliarController is { PartyControl: true, Creature: { IsDestroyed: false } driven } && driven != owner ? driven : null;

    /// <summary>The player character whose connection controls this creature as a companion, or null.</summary>
    public static Creature? ControllerOf(Creature c) =>
        c.Player is { PartyControl: true, FamiliarMaster: { } owner } && owner != c ? owner : null;

    /// <summary>Whether a creature serves this character, directly or through a companion of hers (a henchman's summon).</summary>
    public static bool Serves(World w, Creature owner, Creature c)
    {
        for (int depth = 0; depth < 8; depth++)
        {
            if (c.Master == GameObject.InvalidId || w.Get<Creature>(c.Master) is not { } master) return false;
            if (master == owner) return true;
            c = master;
        }
        return false;
    }

    /// <summary>Dominated (by an effect, a cutscene, or the domination of request 151) or charmed: its will is someone else's,
    /// so its player can't drive it (an enslaving aboleth, a vampire's gaze on a henchman). With <paramref name="owner"/>,
    /// a domination by her or by one who serves her is her own will and doesn't count: a creature she dominated or
    /// enslaved (a dominated associate) is hers to drive. Charm never is (a charmed creature is a friend, not a servant).</summary>
    public static bool Ruled(World w, Creature c, Creature? owner = null)
    {
        var k = Scripting.EffectConstants.Of(w);
        int dominated = k["EFFECT_TYPE_DOMINATED"], cutscene = k["EFFECT_TYPE_CUTSCENE_DOMINATED"], charmed = k["EFFECT_TYPE_CHARMED"];
        if (ForkDomination.Is(c)) return true;
        foreach (var e in c.Effects)
        {
            if (e.Type == dominated && owner != null && w.Get<Creature>(e.Creator) is { } lord
                && (lord == owner || Serves(w, owner, lord))) continue;
            if (e.Type == dominated || e.Type == cutscene || e.Type == charmed) return true;
        }
        return false;
    }

    /// <summary>Why this connection can't take control of a creature now; null when it can.</summary>
    public static RuleError? Refusal(World w, PlayerSession? session, Creature? target)
    {
        if (session?.PlayerCreature is not { } owner || session.Creature is not { } current) return new("partyControl", "You can't do that.");
        if (!Enabled(w, owner.Area)) return new("partyControl", "Party control is off here.");
        if (session.IsDM) return new("partyControl", "A Dungeon Master possesses creatures another way.");
        if (session.FamiliarMaster != null && !session.PartyControl) return new("partyControl", "Not while you possess your familiar.");
        if (target == null || target.IsDestroyed || target == owner || target == current) return new("partyControl", "You can't control that.");
        // Down but not dead (dying): she may still take a companion over to come to her rescue (user's decision 4).
        if (owner.IsDead || owner.IsDestroyed) return new("partyControl", "Not while your character is dead.");
        if (Ruled(w, owner)) return new("partyControl", "Not while your will is not your own.");
        if (!Serves(w, owner, target)) return new("partyControl", "That isn't your companion.");
        if (target.AssociateType is not (AssociateService.Henchman or AssociateService.AnimalCompanion or AssociateService.Familiar
            or AssociateService.Summoned or AssociateService.Dominated)) return new("partyControl", "You can't control that companion.");
        if (target.Player != null || target.FamiliarController != null) return new("partyControl", "Someone is controlling it already.");
        if (target.IsDead) return new("partyControl", "Your companion is dead.");
        if (Ruled(w, target, owner)) return new("partyControl", "Your companion is not in its own mind.");
        if (target.Area == null || target.Area != owner.Area) return new("partyControl", "Your companion isn't here.");
        // A creature she dominated is locked by that domination, which the engine lifts while she drives it (request 191).
        if (!w.System<FamiliarPossession>().DrivableBy(session, target) || !current.Commandable) return new("partyControl", "Not now.");
        var talk = w.System<ConversationService>();
        return talk.IsInConversation(target) || talk.IsInConversation(current) || talk.IsInConversation(owner)
            ? new("partyControl", "Not during a conversation.") : null;
    }

    /// <summary>The player character at the top of a companion's chain of masters, or null.</summary>
    static Creature? OwnerOf(World w, Creature c) => AssociateService.PlayerMaster(w, w.Get<Creature>(c.Master));

    static bool LeftToComputer(Creature c) => c.Locals.Ints.GetValueOrDefault(TurnsByComputer) != 0;

    /// <summary>
    /// Who gives a creature its orders in turn-based combat: the character of the player who operates it, or may take it
    /// over for the turn; null when the computer does (or nobody can: her own character down while she drives another).
    /// </summary>
    public static Creature? Commander(World w, Creature c)
    {
        if (c.Player is { } operating) return operating.PlayerCreature ?? c;
        if (c.FamiliarController is { PartyControl: true }) return c.CurrentHitPoints > 0 ? c : null;
        if (c.IsPC || LeftToComputer(c) || OwnerOf(w, c) is not { } owner || FamiliarPossession.SessionOf(owner) is not { } session) return null;
        return Refusal(w, session, c) == null ? owner : null;
    }

    /// <summary>
    /// A turn of turn-based combat begins: its player's control goes over to the one to act, back to her own character
    /// when that is it. Nothing happens for a companion left to the computer, or one she can't take over.
    /// </summary>
    public void TurnStart(Creature c)
    {
        if (!Enabled(_world, c.Area)) return;
        Hook();
        if (c.FamiliarController is { PartyControl: true } away)
        {
            if (c.CurrentHitPoints <= 0) return;
            _beforeTurns.TryAdd(c.Id, away.Creature!.Id);
            if (Release(away)) AwaitOrders(c);
            return;
        }
        if (c.IsPC || c.Player != null || LeftToComputer(c) || OwnerOf(_world, c) is not { } owner
            || FamiliarPossession.SessionOf(owner) is not { Creature: { } current } session) return;
        // One that can't act any more is no place to switch from (the same refusal a switch by hand gets): home first.
        if (session.PartyControl && !current.Commandable) Release(session);
        if (Refusal(_world, session, c) != null) return;
        _beforeTurns.TryAdd(owner.Id, current.Id);
        if (Take(session, c)) AwaitOrders(c);
    }

    // One just switched to waits for her orders: the switch emptied its queue, this lets go of the foe it was set on.
    void AwaitOrders(Creature c) => _world.System<CombatSystem>().Stop(c, leaveCombat: false);

    // The encounter is over: each player gets back what she controlled when the turns first moved her.
    void AfterTurns()
    {
        if (_beforeTurns.Count == 0 || _world.System<ForkTurnBased>().Order != null) return;
        var back = _beforeTurns.ToArray();
        _beforeTurns.Clear();
        foreach (var (ownerId, id) in back)
        {
            if (_world.Get<Creature>(ownerId) is not { } owner || FamiliarPossession.SessionOf(owner) is not { } session
                || session.Creature?.Id == id) continue;
            if (id == ownerId || _world.Get<Creature>(id) is not { } before || !Take(session, before)) Release(session);
        }
    }

    /// <summary>Whether the computer takes a companion's turns; null when the viewer has no say over it (or turns are off).</summary>
    public static bool? TurnSetting(World w, Creature viewer, Creature c)
    {
        var own = viewer.Player?.PlayerCreature ?? viewer;
        if (!ForkTurnBased.Enabled(w) || !Enabled(w, own.Area) || c == own || c.IsPC || !Serves(w, own, c)) return null;
        return c.AssociateType is AssociateService.Henchman or AssociateService.AnimalCompanion or AssociateService.Familiar
            or AssociateService.Summoned or AssociateService.Dominated ? LeftToComputer(c) : null;
    }

    /// <summary>Hooks this system's rules into the engine's own check (<see cref="FamiliarPossession.CanControl"/>, the party roster's canControl).</summary>
    void Hook()
    {
        var possession = _world.System<FamiliarPossession>();
        possession.ControlGate ??= (s, t) => Refusal(_world, s, t) == null;
    }

    /// <summary>Takes control of a companion, from her own character or straight from another companion.</summary>
    public bool Take(PlayerSession session, Creature target)
    {
        Hook();
        if (Refusal(_world, session, target) != null || session.PlayerCreature is not { } owner) return false;
        if (!_world.System<FamiliarPossession>().ControlCompanion(session, target)) return false;
        ApplyStandIn(owner, target);
        _standIns.Add(owner);
        ShowTraps(target);
        return true;
    }

    void ApplyStandIn(Creature owner, Creature leader) =>
        _world.System<ForkStandIn>().Set(owner, leader, Flag(owner, StandInStay) ? StandInMode.Stay : StandInMode.Follow,
            attack: !Flag(owner, StandInHoldFire));

    public static bool Flag(Creature c, string name) => c.Locals.Ints.GetValueOrDefault(name) != 0;

    static void SetFlag(Creature c, string name, bool on)
    {
        if (on) c.Locals.Ints[name] = 1;
        else c.Locals.Ints.Remove(name);
        c.Locals.Touch(name);
    }

    /// <summary>What the character left behind does: follows or waits, fights back or not. Null leaves that one as it is.</summary>
    public bool SetStandIn(PlayerSession session, bool? stay, bool? attack)
    {
        if (session.PlayerCreature is not { } owner || !Enabled(_world, owner.Area)) return false;
        if (stay is { } wait) SetFlag(owner, StandInStay, wait);
        if (attack is { } fight) SetFlag(owner, StandInHoldFire, !fight);
        if (!_standIns.Contains(owner) || !session.PartyControl || session.Creature is not { } driven) return true;
        if (attack == false) ActionQueues.Clear(_world, owner);   // an attack the stand-in began stops too
        ApplyStandIn(owner, driven);
        return true;
    }

    /// <summary>The traps the creature now being played sees, sent again: the client was told them for the one before.</summary>
    void ShowTraps(Creature viewer)
    {
        if (_world.Output == null || viewer.Area == null) return;
        foreach (var o in viewer.Area.Objects.ToList())
            if (TrapSystem.Shows(_world, o, viewer))
                _world.Output.Notify("trap-detected", o, TrapSystem.DetectedData(_world, o, viewer, true), viewer);
    }

    /// <summary>
    /// After a loaded game (接口 505): takes control of the companion the save says she was driving, once every object is
    /// loaded and her connection holds her own character. When it is gone, dead, no longer her companion or otherwise
    /// can't be driven, she stays with her own character and is told so. Each player is restored on her own.
    /// </summary>
    public bool Resume(PlayerSession session, Creature? creature)
    {
        if (creature != null && session.PartyControl && session.Creature == creature) return true;
        if (creature == null || creature.IsDestroyed) { Lose(session, "Your companion is gone."); return false; }
        Hook();
        if (Refusal(_world, session, creature) is { } no) { Lose(session, creature.IsDead ? "Your companion is gone." : no.Message); return false; }
        return Take(session, creature);
    }

    // Back to her own character (a save that has no control, or can't hold it any more).
    void Lose(PlayerSession session, string why)
    {
        if (session.PartyControl) Release(session);
        if (session.PlayerCreature is { } owner) _world.Output?.SendMessage(owner, why);
    }

    /// <summary>Gives the player her own character back. False when she wasn't controlling a companion.</summary>
    public bool Release(PlayerSession session)
    {
        if (!session.PartyControl || session.FamiliarMaster is not { } owner) return false;
        _world.System<FamiliarPossession>().Release(session);
        DropStandIn(owner);
        ShowTraps(owner);
        return true;
    }

    void DropStandIn(Creature owner)
    {
        if (_standIns.Remove(owner)) _world.System<ForkStandIn>().Clear(owner);
    }

    /// <summary>Control goes back when it may no longer be held: switched off, the player's character dead (dying keeps it), the companion gone, dismissed or elsewhere.</summary>
    public void Step(float dt)
    {
        Hook();
        AfterTurns();
        foreach (var owner in _standIns.ToArray())
        {
            // Control given back some other way (disconnect, the original unpossess, a script): the stand-in goes too.
            if (owner.FamiliarController is not { PartyControl: true } session) { DropStandIn(owner); ShowTraps(owner); continue; }
            if (Lost(owner, session.Creature) is not { } why) continue;
            Release(session);
            _world.Output?.SendMessage(owner, why);
        }
    }

    string? Lost(Creature owner, Creature? c)
    {
        if (!Enabled(_world, owner.Area)) return "Party control is off here.";
        // Dying keeps control so the companion can save her; only death gives it back (user's decision 4).
        if (owner.IsDead || owner.IsDestroyed) return "Your character has died.";
        // Her own character under another's will: control comes back to it, where its orders are refused (request 151).
        if (Ruled(_world, owner)) return "Your will is not your own.";
        if (c == null || c.IsDestroyed || c.IsDead) return "Your companion is gone.";
        if (!Serves(_world, owner, c)) return "That is no longer your companion.";
        // A creature she dominated is freed (dispelled, run out, the slave's save): it leaves her service and Serves fails above.
        if (Ruled(_world, c, owner)) return "Your companion has been taken over.";
        return c.Area != owner.Area ? "Your companion has left the area." : null;
    }

    [ClientRequest("party-control")]
    static void RequestTake(Request r)
    {
        if (r.Player.Player is not { } session) return;
        var system = r.World.System<ForkPartyControl>();
        var target = r.Obj<Creature>("target");
        if (target != null && target == session.FamiliarMaster && session.PartyControl) { system.Release(session); return; }
        if (Refusal(r.World, session, target) is { } no) { r.World.Output?.SendMessage(r.Player, no.Message); return; }
        system.Take(session, target!);
    }

    [ClientRequest("party-control-standin")]
    static void RequestStandIn(Request r)
    {
        bool? Wish(string name) => r.Element(name) is { ValueKind: JsonValueKind.True or JsonValueKind.False } e ? e.GetBoolean() : null;
        if (r.Player.Player is { } session) r.World.System<ForkPartyControl>().SetStandIn(session, Wish("stay"), Wish("attack"));
    }

    [ClientRequest("party-control-turns")]
    static void RequestTurns(Request r)
    {
        if (r.Obj<Creature>("target") is not { } target || TurnSetting(r.World, r.Player, target) == null) return;
        if (r.Element("computer") is { ValueKind: JsonValueKind.True or JsonValueKind.False } e) SetFlag(target, TurnsByComputer, e.GetBoolean());
    }

    [ClientRequest("party-control-release")]
    static void RequestRelease(Request r)
    {
        if (r.Player.Player is { } session) r.World.System<ForkPartyControl>().Release(session);
    }
}
