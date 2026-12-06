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

    static void Raise(Delegate? e, Action<Delegate> call)
    {
        if (e == null) return;
        foreach (var h in e.GetInvocationList())
            try { call(h); }
            catch (Exception ex) { Console.Error.WriteLine($"[events] a handler failed: {ex}"); }
    }
}

public sealed partial class World
{
    /// <summary>Request 489: the world's events for server-side systems.</summary>
    public ServerEvents Events => _events ??= new ServerEvents(this);
    ServerEvents? _events;
}
