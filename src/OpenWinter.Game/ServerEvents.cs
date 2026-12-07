using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Net;

namespace OpenWinter.Game;

/// <summary>
/// Request 489: what happens in the world, for the server's own systems (<see cref="IWorldSystem"/>s such as the AI dungeon master)
/// to subscribe to without a module script. Every event is raised on the game thread, after the thing has really happened;
/// a handler that throws is reported and the others still run. <c>world.Events</c>.
/// </summary>
public sealed class ServerEvents
{
    /// <summary>
    /// A player's chat line was really sent: the module's OnPlayerChat and the NWNX chat script let it through and it reached its
    /// listeners. A message that was muted, silenced (a singer), swallowed or emptied by a script, a /command or a Message-spell
    /// whisper does not raise it. <c>text</c> is the line as sent (a script may have changed it). The DM channel is raised too
    /// (<c>pc</c> is the DM's avatar), so a listener that wants players only skips <see cref="ChatChannel.Dm"/>.
    /// </summary>
    public event Action<Creature, ChatChannel, string>? PlayerChatted;

    /// <summary>
    /// A player came into an area (the area's OnEnter ran for it): arriving from another area, logging in, jumping. <c>firstTime</c> is true
    /// when this character had never been in the area before (kept on the character, <see cref="SeenLocal"/>); DMs and their avatars are not players here.
    /// </summary>
    public event Action<Creature, Area, bool>? PlayerEnteredArea;

    /// <summary>
    /// Requests 489 and 498: a fight began in an area (no player of it was in combat, and now one is), and it is over (no player of the area has been
    /// in combat for a round, six seconds). The list is the players who fought in it (for <c>CombatEnded</c>, from the start to the end).
    /// </summary>
    public event Action<Area, IReadOnlyList<Creature>>? CombatStarted, CombatEnded;

    /// <summary>Rest of a player (the module's OnPlayerRest types): it began, was cancelled, or finished (hit points and spells are back).</summary>
    public event Action<Creature>? PlayerRestStarted, PlayerRestCancelled, PlayerRested;

    /// <summary>A creature died (any creature, a player too: <c>dead.IsPC</c>); <c>killer</c> is who did it, or null.</summary>
    public event Action<Creature, GameObject?>? CreatureDied;

    /// <summary>A player character fell to 0 hit points or fewer without being dead yet (dying; OnPlayerDying), <c>killer</c> as for <see cref="CreatureDied"/>.</summary>
    public event Action<Creature, GameObject?>? PlayerDowned;

    /// <summary>A conversation began between a player and an NPC (or placeable): the dialogue's first line passed its conditions.</summary>
    public event Action<Creature, GameObject>? ConversationStarted;

    /// <summary>
    /// A player's journal changed: a module quest (AddJournalQuestEntry, RemoveJournalQuestEntry) or a dynamic one (request 490). <c>state</c> is the entry id now
    /// (a dynamic quest: 0 going, 1 done, 2 failed); <c>removed</c> when the quest left the journal.
    /// </summary>
    public event Action<Creature, string, int, bool>? QuestChanged;

    /// <summary>The character's local string that lists the areas it has been in: <c>|resref|resref|</c>, lower case.</summary>
    public const string SeenLocal = "OW_AREAS_SEEN";

    readonly World _world;
    public ServerEvents(World world) => _world = world;

    internal void ChatSent(Creature pc, ChatChannel channel, string text) =>
        Raise(PlayerChatted, h => ((Action<Creature, ChatChannel, string>)h)(pc, channel, text));

    internal void AreaEntered(Area area, uint who)
    {
        if (_world.Get(who) is not Creature { IsPC: true, DMOwner: null } pc || pc.Area != area || pc.Player is { IsDM: true }) return;
        string mark = "|" + area.ResRef.ToLowerInvariant() + "|";
        pc.Locals.Strings.TryGetValue(SeenLocal, out string? seen);
        bool first = seen == null || !seen.Contains(mark, StringComparison.Ordinal);
        if (first) pc.Locals.Strings[SeenLocal] = seen is { Length: > 0 } ? seen + mark[1..] : mark;
        Raise(PlayerEnteredArea, h => ((Action<Creature, Area, bool>)h)(pc, area, first));
    }

    internal void FightStarted(Area area, IReadOnlyList<Creature> players) => Raise(CombatStarted, h => ((Action<Area, IReadOnlyList<Creature>>)h)(area, players));
    internal void FightEnded(Area area, IReadOnlyList<Creature> players) => Raise(CombatEnded, h => ((Action<Area, IReadOnlyList<Creature>>)h)(area, players));

    /// <summary>The module's OnPlayerRest type (1 started, 2 finished, 3 cancelled) of a player.</summary>
    internal void Rest(Creature pc, int type)
    {
        var e = type switch { 1 => PlayerRestStarted, 2 => PlayerRested, 3 => PlayerRestCancelled, _ => null };
        Raise(e, h => ((Action<Creature>)h)(pc));
    }

    /// <summary>677 C: someone is trying a shut door: the door, who (null unknown), how, and the spells.2da row for
    /// <see cref="DoorAttempt.Spell"/> (-1 otherwise). A handler answering true stops an Open or Unlock; a spell has already landed.</summary>
    public event Func<GameObject, GameObject?, DoorAttempt, int, bool>? DoorTried;

    internal bool Tried(GameObject door, GameObject? by, DoorAttempt how, int spell = -1)
    {
        bool stop = false;
        Raise(DoorTried, h => stop |= ((Func<GameObject, GameObject?, DoorAttempt, int, bool>)h)(door, by, how, spell));
        return stop;
    }

    internal void Died(Creature dead, uint killer) =>
        Raise(CreatureDied, h => ((Action<Creature, GameObject?>)h)(dead, _world.Get(killer)));

    internal void Downed(Creature pc, uint killer) =>
        Raise(PlayerDowned, h => ((Action<Creature, GameObject?>)h)(pc, _world.Get(killer)));

    internal void TalkStarted(Creature pc, GameObject npc) =>
        Raise(ConversationStarted, h => ((Action<Creature, GameObject>)h)(pc, npc));

    internal void Quest(Creature pc, string tag, int state, bool removed) =>
        Raise(QuestChanged, h => ((Action<Creature, string, int, bool>)h)(pc, tag, state, removed));

    // ------------------------------------------------------------------ game-time alarms

    /// <summary>The calendar as a number of game hours: whole days of 24 hours since the calendar's year 0, plus the hour of the day. It does not change when the time scale does.</summary>
    public double GameHours => _world.Clock.DayNumber * 24.0 + _world.Clock.HourOfDay;

    readonly List<(double At, Action Call)> _alarms = new();

    /// <summary>
    /// Request 498: calls <paramref name="call"/> once on the game thread when the module's calendar reaches <paramref name="gameHours"/> (<see cref="GameHours"/>;
    /// already past: at the next step). Setting the time forward (SetTime, DM) runs the alarms it passes; setting it back does not undo them. Alarms are not
    /// saved: the system that set one sets it again after a load.
    /// </summary>
    public void At(double gameHours, Action call) => _alarms.Add((gameHours, call));

    /// <summary>Calls <paramref name="call"/> after <paramref name="hours"/> game hours from now.</summary>
    public void AfterGameHours(double hours, Action call) => At(GameHours + Math.Max(0, hours), call);

    internal void RunAlarms()
    {
        if (_alarms.Count == 0) return;
        double now = GameHours;
        var due = _alarms.Where(a => a.At <= now).OrderBy(a => a.At).ToList();
        if (due.Count == 0) return;
        _alarms.RemoveAll(a => a.At <= now);
        foreach (var a in due) Raise(a.Call, h => ((Action)h)());
    }

    // ------------------------------------------------------------------ fights

    sealed class Fight { public readonly HashSet<uint> Players = new(); public double QuietSince = -1; }
    readonly Dictionary<Area, Fight> _fights = new();

    /// <summary>Once a second: which players are in combat, area by area, and when a fight begins or has been over for a round.</summary>
    internal void WatchFights()
    {
        foreach (var area in _world.Areas)
        {
            var fighting = area.Objects.OfType<Creature>().Where(c => c.IsPC && c.DMOwner == null && !c.IsDead && c.InCombat).ToList();
            _fights.TryGetValue(area, out var fight);
            if (fighting.Count > 0)
            {
                bool begun = fight == null;
                if (begun) _fights[area] = fight = new Fight();
                foreach (var c in fighting) fight!.Players.Add(c.Id);
                fight!.QuietSince = -1;
                if (begun) FightStarted(area, fighting);
            }
            else if (fight != null)
            {
                if (fight.QuietSince < 0) fight.QuietSince = _world.GameTime;
                if (_world.GameTime - fight.QuietSince < 6) continue;
                _fights.Remove(area);
                FightEnded(area, fight.Players.Select(id => _world.Get<Creature>(id)).Where(c => c != null).Select(c => c!).ToList());
            }
        }
    }

    static void Raise(Delegate? e, Action<Delegate> call)
    {
        if (e == null) return;
        foreach (var h in e.GetInvocationList())
            try { call(h); }
            catch (Exception ex) { Console.Error.WriteLine($"[events] a handler failed: {ex}"); }
    }
}

/// <summary>677 C: the ways of <see cref="ServerEvents.DoorTried"/>.</summary>
public enum DoorAttempt { Open, Unlock, Spell }

public sealed partial class World
{
    /// <summary>Request 489: the world's events for server-side systems.</summary>
    public ServerEvents Events => _events ??= new ServerEvents(this);
    ServerEvents? _events;
}

/// <summary>Drives <see cref="ServerEvents"/>' alarms and its fight watch.</summary>
public sealed class ServerEventsSystem : IWorldSystem
{
    readonly World _world;
    float _timer;
    public ServerEventsSystem(World world) => _world = world;
    public int Order => 300;

    public void Step(float dt)
    {
        _world.Events.RunAlarms();
        _timer -= dt;
        if (_timer > 0) return;
        _timer = 1f;
        _world.Events.WatchFights();
    }
}
