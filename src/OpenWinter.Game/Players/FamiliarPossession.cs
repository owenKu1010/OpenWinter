using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Society;
using OpenWinter.Net;

namespace OpenWinter.Game.Players;

/// <summary>Player control of an owned familiar. The connection's character identity stays the master.</summary>
public sealed class FamiliarPossession : IWorldSystem
{
    readonly World _world;
    public FamiliarPossession(World world)
    {
        _world = world;
        world.ObjectRemoved += o =>
        {
            if (o is Creature c && c.IsDestroyed)
            {
                if (c.Player is { FamiliarMaster: not null } session) Release(session);
                else if (c.FamiliarController is { } owner) Release(owner);
            }
        };
    }

    public void Step(float dt) { }

    public static bool CanPossess(World world, Creature master, Creature familiar) =>
        master.Player is { IsDM: false, FamiliarMaster: null } s && s.Creature == master
        && !master.IsDead && !master.IsDestroyed && master.Commandable
        && !familiar.IsDead && !familiar.IsDestroyed && familiar.Player == null
        && familiar.Area != null && familiar.Area == master.Area
        && familiar.Master == master.Id && familiar.AssociateType == AssociateService.Familiar
        && AssociateService.Get(world, master, AssociateService.Familiar, 1) == familiar;

    public bool Possess(PlayerSession session, Creature familiar)
    {
        if (session.Creature is not { } master || !CanPossess(_world, master, familiar)) return false;
        Take(session, master, familiar);
        return true;
    }

    /// <summary>
    /// NWNX_Player_PossessCreature: a player takes control of any living NPC in her area as she would of her familiar
    /// (with or without a familiar of her own); UnpossessFamiliar and the usual releases give it back.
    /// </summary>
    public bool PossessCreature(PlayerSession session, Creature target)
    {
        if (session.Creature is not { } master || master.Player != session || session.FamiliarMaster != null || session.IsDM
            || master.IsDead || master.IsDestroyed) return false;
        if (target == master || target.IsPC || target.Player != null || target.FamiliarController != null || target.IsDead
            || target.IsDestroyed || target.Area == null || target.Area != master.Area) return false;
        Take(session, master, target);
        return true;
    }

    /// <summary>
    /// Party control: the player drives <paramref name="target"/> while her own character stays her player character
    /// (<see cref="Creature.IsPC"/>, dying rules, module events, saves). Unlike possession, the character being hurt
    /// does not take control back, the player may go from one companion straight to another, and the companion's
    /// own inventory opens. Who may drive whom is the caller's to decide; <see cref="Release"/> gives control back.
    /// </summary>
    public bool ControlCompanion(PlayerSession session, Creature target)
    {
        if (session.IsDM || session.PlayerCreature is not { IsDestroyed: false } master) return false;
        if (session.FamiliarMaster != null && !session.PartyControl) return false;
        if (target == master || target == session.Creature || target.IsPC || target.Player != null || target.FamiliarController != null
            || target.IsDead || target.IsDestroyed || target.Area == null) return false;
        if (session.FamiliarMaster != null && session.Creature is { } previous && previous != master)
        {
            previous.Player = null;
            Stop(previous);
            _world.System<Rules.EffectSystem>().DriveRelock(previous);
            _world.MarkChanged(previous);
        }
        session.PartyControl = true;
        Take(session, master, target);
        if (Dominates(_world, session, target)) _world.System<Rules.EffectSystem>().DriveUnlock(target);
        if (target.Area is { } area && session.Area != area && _world.Output is GameServer server)
            server.EnterArea(session, area, target.Position, target.Facing, alreadyPlaced: true);
        return true;
    }

    /// <summary>
    /// Who may take whom over, asked by <see cref="CanControl"/> after the engine's own conditions (a fork addition for
    /// the line that owns party control); null lets anyone in the party. Not saved: set it again after a load.
    /// </summary>
    public Func<PlayerSession, Creature, bool>? ControlGate;

    /// <summary>
    /// <paramref name="session"/> could go over to <paramref name="target"/> now: <see cref="ControlCompanion"/> would
    /// take it, it is in her character's party, and <see cref="ControlGate"/> agrees. The party roster reports it.
    /// </summary>
    public bool CanControl(PlayerSession session, Creature target)
    {
        if (session.IsDM || session.PlayerCreature is not { IsDestroyed: false } master) return false;
        if (session.FamiliarMaster != null && !session.PartyControl) return false;
        if (target == master || target == session.Creature || target.IsPC || target.Player != null || target.FamiliarController != null
            || target.IsDead || target.IsDestroyed || target.Area == null || target.Faction != master.Faction) return false;
        return ControlGate?.Invoke(session, target) ?? true;
    }

    /// <summary>
    /// Whether <paramref name="target"/> would take <paramref name="session"/>'s orders once she drives it (a fork
    /// addition, request 191): it is commandable, or all that holds it is a domination by her own character or one of
    /// her character's party (a dominated associate at the end of her chain of masters). Stun, paralysis, sleep and
    /// the rest, and a script's SetCommandable(FALSE) from before the domination, still refuse.
    /// <see cref="ControlCompanion"/> lifts that lock while she drives it and <see cref="Release"/> puts it back.
    /// </summary>
    public bool DrivableBy(PlayerSession session, Creature target)
    {
        if (target.Commandable) return true;
        return Dominates(_world, session, target) && _world.System<Rules.EffectSystem>().HeldOnlyByDomination(target);
    }

    /// <summary>The creature is a dominated associate of the session's own character or of one in her chain of associates.</summary>
    public static bool Dominates(World world, PlayerSession session, Creature target) =>
        target.AssociateType == AssociateService.Dominated && session.PlayerCreature is { } own
        && AssociateService.PlayerMaster(world, world.Get<Creature>(target.Master)) == own;

    /// <summary>The creature <paramref name="session"/> drives under party control, or null.</summary>
    public static Creature? Companion(PlayerSession session) =>
        session is { PartyControl: true, FamiliarMaster: not null } ? session.Creature : null;

    void Take(PlayerSession session, Creature master, Creature familiar)
    {
        session.FamiliarMaster = master;
        master.FamiliarController = session;
        master.PossessedFamiliar = familiar.Id;
        master.Player = null;
        familiar.Player = session;
        session.Creature = familiar;
        Stop(master); Stop(familiar);
        Publish(session, master, familiar);
    }

    public void Release(PlayerSession session)
    {
        if (session.FamiliarMaster is not { } master) return;
        // A familiar still loading into another area arrives there before control returns.
        (_world.Output as GameServer)?.SettleAreaEntry(session);
        var familiar = session.Creature;
        session.FamiliarMaster = null;
        session.PartyControl = false;
        master.FamiliarController = null;
        master.PossessedFamiliar = GameObject.InvalidId;
        if (familiar != null && familiar != master)
        {
            familiar.Player = null;
            Stop(familiar);
            _world.System<Rules.EffectSystem>().DriveRelock(familiar);
        }
        master.Player = session;
        session.Creature = master;
        Stop(master);
        if (master.Area is { } area && session.Area != area && _world.Output is GameServer server)
            server.EnterArea(session, area, master.Position, master.Facing, alreadyPlaced: true);
        Publish(session, master, familiar);
    }

    // Native accepts the possessed familiar; the original master argument is a measured no-op.
    public void Unpossess(Creature creature)
    {
        if (creature.Player is { FamiliarMaster: not null } session) Release(session);
    }

    /// <summary>Ends possession whichever side <paramref name="creature"/> is on (the possessed familiar or its
    /// master), so damage and death rules see the master as a player character again.</summary>
    public void ReleaseControl(Creature creature)
    {
        if (creature.Player is { FamiliarMaster: not null } session) Release(session);
        else if (creature.FamiliarController is { } owner) Release(owner);
    }

    /// <summary>
    /// The player's own character behind <paramref name="c"/> when it is a companion she drives under party control;
    /// <paramref name="c"/> itself otherwise. Rules, story and saves ask this one.
    /// </summary>
    public static Creature Own(Creature c) => c.Player is { PartyControl: true, FamiliarMaster: { IsDestroyed: false } own } ? own : c;

    /// <summary>A companion a player drives under party control (not her own character, not a possessed familiar).</summary>
    public static bool Driven(Creature c) => c.Player is { PartyControl: true, FamiliarMaster: { } own } && own != c;

    /// <summary>
    /// The connection that is told what happens to <paramref name="c"/>: its own, or under party control the one of
    /// the player whose character it is. A master whose familiar is possessed is told nothing, as in the original.
    /// </summary>
    public static PlayerSession? Told(Creature c) => c.Player ?? (c.FamiliarController is { PartyControl: true } s ? s : null);

    /// <summary>The connection a character belongs to, also while that player is controlling its familiar.</summary>
    public static PlayerSession? SessionOf(Creature creature) => creature.Player ?? creature.FamiliarController;

    void Stop(Creature c)
    {
        ActionQueues.Clear(_world, c);
        c.MoveDirection = Vector3.Zero;
        c.DriveInput = null;
        c.MoveGoal = null;
    }

    void Publish(PlayerSession session, Creature master, Creature? familiar)
    {
        _world.MarkChanged(master);
        if (familiar != null) _world.MarkChanged(familiar);
        session.Send(new ControlObjectMessage { ObjectId = session.Creature!.Id }.Write());
        _world.System<HudFeed>().Resend(session.Creature!);
        PartyService.Of(_world).Refresh(master);
    }

    /// <summary>Original characters, rather than the familiars they currently control.</summary>
    public static IEnumerable<Creature> Players(World world) => world.AllObjects.OfType<Creature>()
        .Where(c => c.IsPC && !c.IsDestroyed).Select(c => c.Player?.PlayerCreature ?? c)
        .Distinct().OrderBy(c => c.Id);

    [ClientRequest("possess-familiar")]
    static void RequestPossess(Request r)
    {
        if (r.Player.Player is not { } session || r.Obj<Creature>("target") is not { } familiar) return;
        // NWNX_ON_POSSESS_FAMILIAR; a skip keeps control where it is.
        var ev = Nwnx.NwnxEvent.Begin(r.World, "NWNX_ON_POSSESS_FAMILIAR", r.Player)?.Add("FAMILIAR", familiar);
        if (ev?.Before() == true) { ev.After(); return; }
        r.World.System<FamiliarPossession>().Possess(session, familiar);
        ev?.After();
    }

    [ClientRequest("unpossess-familiar")]
    static void RequestRelease(Request r)
    {
        // NWNX_ON_UNPOSSESS_FAMILIAR, OBJECT_SELF the player character; a skip keeps the familiar possessed.
        var master = r.Player.Player?.FamiliarMaster;
        var ev = master != null ? Nwnx.NwnxEvent.Begin(r.World, "NWNX_ON_UNPOSSESS_FAMILIAR", master)?.Add("FAMILIAR", r.Player) : null;
        if (ev?.Before() == true) { ev.After(); return; }
        r.World.System<FamiliarPossession>().Unpossess(r.Player);
        ev?.After();
    }
}
