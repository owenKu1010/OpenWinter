using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Players;

/// <summary>
/// One creature's soul in another's body (a fork addition, request 98: PHB p.250 magic jar, MM ghost malevolence,
/// Complete Divine pp.57–58 exorcism). Not the same as domination: GetPossessor / GetPossessed tell it apart.
/// The host is driven by the possessor: a player's possessor's player takes the host over as she would a familiar
/// (her own body lies as if dead where it was); a player character host held by a creature keeps by and fights for it
/// as a dominated one does (<see cref="ForkDomination"/>); a creature host held by a creature goes over to the
/// possessor's faction. A creature possessor's body may leave the scene (ghost-like: unseen, untouchable, still),
/// and comes out beside the host when it ends. It ends when either dies or is gone, when the effect it hangs on is
/// gone, when a script ends it (an exorcism), or when a player's possessor's player is no longer driving the host.
/// "Not again for N hours" is a local on the host the engine checks. Locals on both, so a save keeps it.
/// Classic rules: nothing.
/// </summary>
public sealed class ForkPossession : IWorldSystem
{
    /// <summary>Creature local object on the host: who possesses it.</summary>
    public const string PossessorLocal = "OW_POSSESSED_BY";
    /// <summary>Creature local object on the possessor: whom it possesses.</summary>
    public const string HostLocal = "OW_POSSESSING";
    /// <summary>Creature local string on the host: the tag of the effect the possession hangs on ("" until a script ends it).</summary>
    public const string TagLocal = "OW_POSSESSION_TAG";
    /// <summary>Creature local int on the host: its own faction plus one, while a creature possessor's faction holds it.</summary>
    public const string FactionLocal = "OW_POSSESSION_FACTION";
    /// <summary>Creature local int on the possessor: 1 its body left the scene.</summary>
    public const string LeftLocal = "OW_POSSESSION_LEFT";
    /// <summary>
    /// Creature local int on the host: until which hour of the calendar (<see cref="GameClock.TotalHours"/>) that
    /// possessor (OW_POSSESS_BAR_ and its object id in hex) or any (OW_POSSESS_BAR_ALL) can't possess it.
    /// </summary>
    public const string BarPrefix = "OW_POSSESS_BAR_", BarAll = "OW_POSSESS_BAR_ALL";
    /// <summary>The tag of the effects that hold the possessor's body.</summary>
    public const string BodyTag = "OW_POSSESSION";
    /// <summary>Creature local int on the host: the DC the possession was cast at, kept for the break-free save (request 461, 5).</summary>
    public const string DcLocal = "OW_POSSESSION_DC";
    /// <summary>Magic jar (不照书清单·追加五, request 98): an int on the possessor, set before the possession begins: not 0 = it keeps its own Intelligence, Wisdom and Charisma in the host's body, and the host's own soul is held in the jar (<see cref="JarLocal"/> on the host) until it ends.</summary>
    public const string MindLocal = "OW_POSSESS_MIND";
    /// <summary>On the host while a possessor with <see cref="MindLocal"/> holds it: its soul is in the jar and the possessor's mind is in its body.</summary>
    public const string JarLocal = "OW_SOUL_IN_JAR";

    /// <summary>The possessor whose mind a host has now (its Intelligence, Wisdom and Charisma are the possessor's), or null.</summary>
    public static Creature? JarredMind(World w, Creature host) =>
        host.Locals.Ints.ContainsKey(JarLocal) && host.Locals.Objects.ContainsKey(PossessorLocal) ? Possessor(w, host) : null;

    public const int Done = 1, Classic = 2, BadPair = 3, Barred = 4, Resisted = 5, Immune = 6;
    public const string BeginMessage = "Another soul has taken your body.";
    const float Every = 0.5f, FindEvery = 5f;

    readonly World _world;
    readonly HashSet<uint> _hosts = [];
    float _wait, _find;

    public ForkPossession(World world) => _world = world;

    /// <summary>Who possesses the creature, or null.</summary>
    public static Creature? Possessor(World w, Creature host) =>
        host.Locals.Objects.TryGetValue(PossessorLocal, out uint id) ? w.Get(id) as Creature : null;

    /// <summary>Whom the creature possesses, or null.</summary>
    public static Creature? Host(World w, Creature possessor) =>
        possessor.Locals.Objects.TryGetValue(HostLocal, out uint id) ? w.Get(id) as Creature : null;

    public static bool IsPossessed(Creature c) => c.Locals.Objects.ContainsKey(PossessorLocal);
    public static bool IsPossessing(Creature c) => c.Locals.Objects.ContainsKey(HostLocal);

    /// <summary>
    /// <paramref name="host"/> can't be possessed by <paramref name="possessor"/> (null: by anyone) for <paramref name="hours"/>
    /// hours of the calendar from now; 0 or less lifts it.
    /// </summary>
    public void Bar(Creature host, Creature? possessor, int hours)
    {
        string key = possessor == null ? BarAll : BarPrefix + possessor.Id.ToString("X");
        if (hours > 0) host.Locals.Ints[key] = (int)Math.Min(int.MaxValue, _world.Clock.TotalHours + hours);
        else host.Locals.Ints.Remove(key);
    }

    /// <summary>Whether a bar keeps <paramref name="possessor"/> out of <paramref name="host"/> now.</summary>
    public bool IsBarred(Creature host, Creature possessor)
    {
        long now = _world.Clock.TotalHours;
        return host.Locals.Ints.GetValueOrDefault(BarAll) > now
            || host.Locals.Ints.GetValueOrDefault(BarPrefix + possessor.Id.ToString("X")) > now;
    }

    /// <summary>
    /// <paramref name="possessor"/> tries to take <paramref name="host"/>. <paramref name="dc"/> above 0: the host
    /// rolls a Will save against it first (against <paramref name="spell"/> when 0 or more, so its spell bonuses count,
    /// and with what it adds against possession, <see cref="CreatureRules.ForkPossessionBonus"/>); a save keeps it out,
    /// and for <paramref name="barHours"/> hours more (the ghost's 24). <paramref name="tag"/>: the effect on the host
    /// it hangs on (apply it first), "" until it is ended. <paramref name="leaves"/>: a creature possessor's body leaves
    /// the scene (a player's lies where it was). Returns <see cref="Done"/>, <see cref="Classic"/>, <see cref="BadPair"/>
    /// (the same, dead or gone, either already in a possession, a player's possessor and a player's host, a DM, or a
    /// player's host not in her area), <see cref="Barred"/>, <see cref="Resisted"/> or <see cref="Immune"/>.
    /// </summary>
    public int Begin(Creature possessor, Creature host, int dc = 0, int spell = -1, string tag = "", bool leaves = true, int barHours = 0)
    {
        if (!ForkRaceGaps.Tabletop(_world)) return Classic;
        if (possessor == host || Gone(possessor) || Gone(host) || host.IsDMAvatar || possessor.IsDMAvatar
            || IsPossessed(host) || IsPossessing(host) || IsPossessed(possessor) || IsPossessing(possessor)) return BadPair;
        var session = possessor.Player is { IsDM: false } s && s.Creature == possessor && s.FamiliarMaster == null ? s : null;
        if (possessor.Player != null && session == null) return BadPair;
        if (session != null && (host.IsPC || host.Player != null || host.FamiliarController != null || host.Area != possessor.Area)) return BadPair;
        if (IsBarred(host, possessor)) return Barred;
        if (dc > 0)
        {
            int bonus = CreatureRules.ForkPossessionBonus(_world, host);
            int saved = spell >= 0
                ? CreatureRules.RollSpellSave(_world, host, NwRules.SaveWill, dc, NwRules.SaveTypeAll, possessor, spell, bonus)
                : CreatureRules.RollSave(_world, host, NwRules.SaveWill, dc, NwRules.SaveTypeAll, possessor, extra: bonus);
            if (saved == CreatureRules.SaveImmune) return Immune;
            if (saved == CreatureRules.SaveSucceeded)
            {
                if (barHours > 0) Bar(host, possessor, barHours);
                return Resisted;
            }
        }

        if (session != null && !_world.System<FamiliarPossession>().PossessCreature(session, host)) return BadPair;
        if (dc > 0) host.Locals.Ints[DcLocal] = dc; else host.Locals.Ints.Remove(DcLocal);
        host.Locals.Objects[PossessorLocal] = possessor.Id;
        if (possessor.Locals.Ints.GetValueOrDefault(MindLocal) != 0) host.Locals.Ints[JarLocal] = 1; else host.Locals.Ints.Remove(JarLocal);
        possessor.Locals.Objects[HostLocal] = host.Id;
        if (tag.Length > 0) host.Locals.Strings[TagLocal] = tag; else host.Locals.Strings.Remove(TagLocal);
        if (session == null)
        {
            if (host.IsPC) _world.System<ForkDomination>().Begin(host, possessor);
            else
            {
                host.Locals.Ints[FactionLocal] = host.Faction + 1;
                host.Faction = possessor.Faction;
                ActionQueues.Clear(_world, host);
            }
        }
        bool away = leaves && session == null;
        if (away) possessor.Locals.Ints[LeftLocal] = 1;
        Hold(possessor, away);
        if (host.Player != null && session == null) _world.Output?.SendMessage(host, BeginMessage);
        _hosts.Add(host.Id);
        return Done;
    }

    /// <summary>
    /// Ends the possession <paramref name="either"/> is in (host or possessor; an exorcism), and keeps that possessor
    /// out of that host for <paramref name="barHours"/> hours. False: it was in none.
    /// </summary>
    public bool End(Creature either, int barHours = 0)
    {
        Creature? host = IsPossessed(either) ? either : Host(_world, either);
        Creature? possessor = host != null ? Possessor(_world, host) : null;
        if (host == null && !IsPossessing(either)) return false;
        possessor ??= IsPossessing(either) ? either : null;

        if (host != null)
        {
            _hosts.Remove(host.Id);
            host.Locals.Objects.Remove(PossessorLocal);
            host.Locals.Ints.Remove(JarLocal);
            host.Locals.Strings.Remove(TagLocal);
            if (host.Player is { FamiliarMaster: { } master } && master == possessor) _world.System<FamiliarPossession>().ReleaseControl(host);
            if (ForkDomination.Is(host) && possessor != null && ForkDomination.Lord(_world, host) == possessor) _world.System<ForkDomination>().End(host);
            if (host.Locals.Ints.Remove(FactionLocal, out int faction))
            {
                host.Faction = faction - 1;
                if (!host.IsDestroyed) ActionQueues.Clear(_world, host);
            }
            if (possessor != null && barHours > 0) Bar(host, possessor, barHours);
        }
        if (possessor != null)
        {
            possessor.Locals.Objects.Remove(HostLocal);
            bool away = possessor.Locals.Ints.Remove(LeftLocal);
            _world.System<EffectSystem>().RemoveWhere(possessor, e => e.Tag == BodyTag && e.Creator == possessor.Id, includeHidden: true);
            if (away && !possessor.IsDestroyed && host is { IsDestroyed: false, Area: { } area })
                _world.Jump(possessor, new Location(area.Id, host.Position, host.FacingDegrees), teleport: false);
        }
        return true;
    }

    /// <summary>The possessor's body lies still (and, when it left, unseen and untouchable) while it is away.</summary>
    void Hold(Creature body, bool away)
    {
        var fx = _world.System<EffectSystem>();
        var k = EffectConstants.Of(_world);
        void Put(int type) => fx.Apply(new Effect { Type = type, SubType = k.Extraordinary, Creator = body.Id, Tag = BodyTag }, k.Permanent, body, 0);
        Put(CombatK.EffectCutsceneParalyze);
        if (!away) return;
        Put(CombatK.EffectEthereal);
        Put(k["EFFECT_TYPE_CUTSCENEGHOST"]);
    }

    static bool Gone(Creature c) => c.IsDestroyed || c.IsDead;

    public void Step(float dt)
    {
        if ((_find -= dt) <= 0)
        {
            _find = FindEvery;
            foreach (var c in _world.AllObjects.OfType<Creature>())
                if (IsPossessed(c)) _hosts.Add(c.Id);
        }
        if (_hosts.Count == 0 || (_wait -= dt) > 0) return;
        _wait = Every;
        foreach (uint id in _hosts.ToList())
        {
            if (_world.Get(id) is not Creature host || !IsPossessed(host)) { _hosts.Remove(id); continue; }
            var possessor = Possessor(_world, host);
            if (possessor != null && BreaksFree(host, possessor)) { End(host); continue; }
            if (possessor == null || Gone(possessor) || Gone(host) || !Holds(host) || !ForkRaceGaps.Tabletop(_world)
                || (possessor.FamiliarController is { } s && s.Creature != host)
                || (possessor.FamiliarController == null && host.Player is { FamiliarMaster: not null }))
                End(host);
        }
    }

    readonly Dictionary<uint, double> _tried = new();

    /// <summary>
    /// Request 461, 5: a host with a bonus against possession (the Resist Possession feat, fork_class_magic POSSESSION rows) gets a Will
    /// save against the DC the possession was cast at once a round to throw the possessor out (the feat's +2 on it).
    /// </summary>
    bool BreaksFree(Creature host, Creature possessor)
    {
        int dc = host.Locals.Ints.GetValueOrDefault(DcLocal), bonus = CreatureRules.ForkPossessionBonus(_world, host);
        if (dc <= 0 || bonus <= 0) return false;
        if (_tried.TryGetValue(host.Id, out double last) && _world.Time - last < CombatSystem.RoundSeconds) return false;
        _tried[host.Id] = _world.Time;
        return CreatureRules.RollSave(_world, host, NwRules.SaveWill, dc, NwRules.SaveTypeAll, possessor, extra: bonus) == CreatureRules.SaveSucceeded;
    }

    static bool Holds(Creature host) =>
        !host.Locals.Strings.TryGetValue(TagLocal, out var tag) || tag.Length == 0 || host.Effects.Any(e => e.Tag == tag);
}
