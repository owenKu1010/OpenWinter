using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Riding a mount that stays a creature of its own (request 56, stage 1: the rules; the look is left as it is). Tabletop
/// rules (PHB p.80 "Ride", p.157 "Mounted Combat"): a creature mounts one at least a size larger than itself that is next
/// to it (a move action); while it rides, the mount stands under it every frame and the rider moves at the mount's land
/// speed. The mount keeps its own hit points, attacks and turn. The rider gets off when <see cref="Dismount"/> is called,
/// when either of them dies or is destroyed; through an area transition the mount goes along. The pair is kept in the rider's local
/// string <see cref="MountLocal"/> and the mount's local string <see cref="RiderLocal"/> (each other's UUID), so it
/// survives a saved game. Under classic rules (x3_inc_horse) these functions do nothing for now.
/// </summary>
public sealed class ForkMountSystem : IWorldSystem
{
    /// <summary>Rider's local string: the UUID of the creature it rides.</summary>
    public const string MountLocal = "OW_MOUNT";
    /// <summary>Mount's local string: the UUID of the creature riding it.</summary>
    public const string RiderLocal = "OW_RIDER";
    /// <summary>Area local int 1: nobody may mount here (indoors, a cave).</summary>
    public const string NoMountingLocal = "OW_NO_MOUNTING";
    /// <summary>
    /// Creature int 1 (request 469, a clockwork steed; PnP): it acts only while a rider who can act sits on it. With nobody on it,
    /// or a rider who is dead or helpless (held, stunned, asleep, petrified...), it stands still and does not swing.
    /// </summary>
    public const string NeedsRiderLocal = "OW_NEEDS_RIDER";
    public const string MountEvent = "OW_ON_MOUNT", DismountEvent = "OW_ON_DISMOUNT";
    public const int OldRules = 0, Mounted = 1, CantMount = -1, TooSmall = -2, TooFar = -3, NotHere = -4, Refused = -5;
    public const int ReasonScript = 0, ReasonDeath = 1, ReasonApart = 2;
    const float ReachMetres = 5 * CreatureRules.FeetToMeters;
    const float RescanSeconds = 1f;

    readonly World _world;
    readonly Dictionary<uint, uint> _mountOf = new();   // rider -> mount
    float _rescan;
    int _needRider;   // how many creatures carry NeedsRiderLocal (counted at each rescan)

    readonly Func<GameObject, ActHold> _gate;

    public ForkMountSystem(World world) { _world = world; _gate = Gate; }
    public int Order => 57;

    public Creature? MountOf(Creature rider) => _mountOf.TryGetValue(rider.Id, out var m) ? _world.Get<Creature>(m) : null;

    public Creature? RiderOf(Creature mount)
    {
        foreach (var (rider, m) in _mountOf)
            if (m == mount.Id) return _world.Get<Creature>(rider);
        return null;
    }

    bool Busy(Creature c) => _mountOf.ContainsKey(c.Id) || _mountOf.ContainsValue(c.Id);

    /// <summary>
    /// <paramref name="rider"/> gets on <paramref name="mount"/>. 1 mounted, 0 classic rules, -1 it can't (dead, the same
    /// creature, either already riding or ridden, different areas), -2 the mount isn't at least a size larger, -3 not next
    /// to it, -4 the area forbids it (<see cref="NoMountingLocal"/>), -5 an OW_ON_MOUNT_BEFORE script skipped it.
    /// </summary>
    public int Mount(Creature rider, Creature mount)
    {
        if (!ForkClassRules.Pnp(_world)) return OldRules;
        if (rider == mount || rider.IsDead || mount.IsDead || rider.IsDestroyed || mount.IsDestroyed || rider.Area == null
            || rider.Area != mount.Area || Busy(rider) || Busy(mount)) return CantMount;
        if (CreatureRules.CreatureSize(_world, mount) <= CreatureRules.CreatureSize(_world, rider)) return TooSmall;
        if (!ForkOwnedMounts.CanBeRidden(_world, mount)) return CantMount;   // request 705: young, pack saddle, donkey
        if (rider.Area.Locals.Ints.GetValueOrDefault(NoMountingLocal) != 0) return NotHere;
        float reach = ReachMetres + 0.15f * (Math.Max(1, rider.Size) + Math.Max(1, mount.Size));
        if (Vector2.Distance(new(rider.Position.X, rider.Position.Y), new(mount.Position.X, mount.Position.Y)) > reach) return TooFar;
        var ev = Nwnx.NwnxEvent.Begin(_world, MountEvent, rider)?.AddObject("MOUNT", mount.Id);
        if (ev != null && !ev.Before()) return Refused;
        TurnEconomy.Note(_world, rider, TurnEconomy.Move);
        Link(rider, mount);
        Place(rider, mount);
        ev?.After();
        return Mounted;
    }

    /// <summary>How far above its foe a creature must stand for higher ground, in metres: a steep step or slope (request 777).</summary>
    public const float HigherBy = 0.75f;

    /// <summary>
    /// +1 on a melee attack from higher ground (PHB p.151 table 8-5; tabletop rules): the attacker stands at least
    /// <see cref="HigherBy"/> above its foe (neither flying), or it rides and its foe is on foot and smaller than the mount
    /// (PHB p.157 "Mounted Combat"). The two do not add up.
    /// </summary>
    public static int HigherGround(World w, AttackContext a) =>
        !a.Ranged && IsHigher(w, a) && !(a.Target is Creature t && OpenWinter.Game.Rules.ForkBonuses.Extra(w, t, "NoHigherGround") > 0) ? 1 : 0;   // Mountain Warrior (Races of Stone)

    /// <summary>Whether the attacker stands higher than its foe, for a blow or a shot: what the "Higher" condition of a bonus asks.</summary>
    public static bool IsHigher(World w, AttackContext a)
    {
        if (a.Target is not Creature t || !ForkClassRules.Pnp(w)) return false;
        if (a.Attacker.Position.Z - t.Position.Z >= HigherBy && !CreatureRules.IsFlying(a.Attacker) && !CreatureRules.IsFlying(t)) return true;
        if (w.Systems.OfType<ForkMountSystem>().FirstOrDefault() is not { } mounts) return false;
        return !a.Ranged && mounts.MountOf(a.Attacker) is { } mount && mount != a.Attacker && mounts.MountOf(t) == null && t.Size < mount.Size;
    }

    /// <summary>Mounted Archery (the game's feat).</summary>
    public const int FeatMountedArchery = 1088;

    /// <summary>
    /// A rider's shot while its mount is on the move: -4 (PHB p.157, a mount's double move), halved by Mounted Archery
    /// (PHB p.98). Tabletop rules; 0 standing still.
    /// </summary>
    public static int ShotFromSaddle(World w, AttackContext a)
    {
        if (!a.Ranged || !ForkClassRules.Pnp(w) || w.Systems.OfType<ForkMountSystem>().FirstOrDefault() is not { } mounts) return 0;
        if (mounts.MountOf(a.Attacker) is not { } mount || mount == a.Attacker || a.Attacker.MoveDirection == Vector3.Zero) return 0;
        return CreatureRules.HasFeat(w, a.Attacker, FeatMountedArchery, ignoreUses: true) ? -2 : -4;
    }

    /// <summary>Ride (skills.2da row 27) and the check that lands a thrown rider softly (PHB p.80 "Ride": fall from mount, DC 15).</summary>
    public const int SkillRide = 27, SoftFallDC = 15;

    /// <summary>
    /// The rider comes off against its will: its mount went down or died, or it was knocked or pulled from the saddle.
    /// Tabletop rules: a DC 15 Ride check lands it on its feet; failing, it falls (1d6, as ten feet: G3's
    /// <see cref="ForkFall.Fall"/>, a release) and lies prone the next half round, unless it can't be knocked down.
    /// Returns -1 when it wasn't riding, 1 when it landed softly, 0 when it fell. Classic rules: only gets off.
    /// </summary>
    public int Throw(Creature rider, int reason = ReasonScript)
    {
        int saddle = ForkOwnedMounts.RideAdjust(_world, rider, staying: true);   // request 705
        var thrownBy = MountOf(rider);
        if (!Dismount(rider, reason)) return -1;
        ForkOwnedMounts.Thrown(_world, rider, thrownBy);
        if (!ForkClassRules.Pnp(_world) || rider.IsDead) return 1;
        if (Combat.Dice.Roll(20) + CreatureRules.SkillRank(_world, rider, SkillRide) + saddle >= SoftFallDC) return 1;
        ForkFall.Fall(_world, rider, 10 * CreatureRules.FeetToMeters, FallSource.Released);
        if (!rider.IsDead && !ForkProne.Prone(rider)) Combat.Knockdown(rider, rider);
        return 0;
    }

    CombatSystem Combat => _world.System<CombatSystem>();

    /// <summary>The rider gets off and stands beside its mount. False when it wasn't riding.</summary>
    public bool Dismount(Creature rider) => Dismount(rider, ReasonScript);

    bool Dismount(Creature rider, int reason)
    {
        if (!_mountOf.Remove(rider.Id, out var mountId)) return false;
        var mount = _world.Get<Creature>(mountId);
        rider.Locals.Strings.Remove(MountLocal);
        mount?.Locals.Strings.Remove(RiderLocal);
        if (mount is { Area: not null } && mount.Area == rider.Area && !rider.IsDestroyed)
        {
            float angle = mount.Facing + MathF.PI / 2;
            rider.Position = mount.Position + new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0) * (0.15f * (Math.Max(1, rider.Size) + Math.Max(1, mount.Size)));
            mount.Area.CreatureGrid.Update(rider);
            _world.MarkChanged(rider);
        }
        var ev = Nwnx.NwnxEvent.Begin(_world, DismountEvent, rider)?.AddObject("MOUNT", mountId).Add("REASON", reason.ToString());
        ev?.Before();
        ev?.After();
        return true;
    }

    void Link(Creature rider, Creature mount)
    {
        var p = _world.System<PersistenceSystem>();
        _mountOf[rider.Id] = mount.Id;
        rider.Locals.Strings[MountLocal] = p.GetUuid(mount);
        mount.Locals.Strings[RiderLocal] = p.GetUuid(rider);
    }

    /// <summary>The mount stands where its rider is, facing the same way.</summary>
    void Place(Creature rider, Creature mount)
    {
        if (rider.Area == null) return;
        if (mount.Area != rider.Area)
        {
            _world.AddToArea(mount, rider.Area, rider.Position, rider.Facing, true);
            return;
        }
        if (Vector3.DistanceSquared(mount.Position, rider.Position) < 0.0001f && mount.Facing == rider.Facing) return;
        mount.Position = rider.Position;
        mount.Facing = rider.Facing;
        rider.Area.CreatureGrid.Update(mount);
        _world.MarkChanged(mount);
    }

    /// <summary>After a saved game is loaded the pairs are found again from the locals.</summary>
    void Rescan()
    {
        var p = _world.System<PersistenceSystem>();
        int needs = 0;
        foreach (var o in _world.AllObjects.ToList())
        {
            if (o is Creature { IsDestroyed: false } n && n.Locals.Ints.GetValueOrDefault(NeedsRiderLocal) != 0) needs++;
            if (o is not Creature rider || rider.IsDestroyed || _mountOf.ContainsKey(rider.Id)) continue;
            if (rider.Locals.Strings.GetValueOrDefault(MountLocal) is not { Length: > 0 } uuid) continue;
            if (p.ByUuid(uuid) is Creature mount && !mount.IsDestroyed && !_mountOf.ContainsValue(mount.Id)) _mountOf[rider.Id] = mount.Id;
            else rider.Locals.Strings.Remove(MountLocal);
        }
        _needRider = needs;
    }

    /// <summary>Whether a creature that needs a rider has none who can act (see <see cref="NeedsRiderLocal"/>).</summary>
    public bool Unridden(Creature mount)
    {
        if (mount.Locals.Ints.GetValueOrDefault(NeedsRiderLocal) == 0 || !ForkClassRules.Pnp(_world)) return false;
        var rider = RiderOf(mount);
        return rider == null || rider.IsDead || rider.IsDestroyed || CreatureRules.IsHelpless(rider);
    }

    ActHold Gate(GameObject o) => o is Creature c && Unridden(c) ? ActHold.Hold : ActHold.None;

    void KeepGate()
    {
        bool want = _needRider > 0 && ForkClassRules.Pnp(_world);
        bool has = _world.ActGates.Asks(_gate);
        if (want && !has) _world.ActGates.Add(_gate);
        else if (!want && has) _world.ActGates.Remove(_gate);
    }

    public void Step(float dt)
    {
        if ((_rescan -= dt) <= 0)
        {
            _rescan = RescanSeconds;
            Rescan();
            KeepGate();
        }
        if (_mountOf.Count == 0) return;
        foreach (var (riderId, mountId) in _mountOf.ToList())
        {
            var rider = _world.Get<Creature>(riderId);
            var mount = _world.Get<Creature>(mountId);
            if (rider == null) { _mountOf.Remove(riderId); mount?.Locals.Strings.Remove(RiderLocal); continue; }
            if (mount == null || mount.IsDestroyed || rider.IsDestroyed) { Dismount(rider, ReasonApart); continue; }
            if (rider.IsDead) { Dismount(rider, ReasonDeath); continue; }
            if (mount.IsDead) { Throw(rider, ReasonDeath); continue; }
            if (rider.Area == null || mount.Area == null) { Dismount(rider, ReasonApart); continue; }
            Place(rider, mount);
        }
    }
}
