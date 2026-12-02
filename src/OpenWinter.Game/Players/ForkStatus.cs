using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Players;

/// <summary>How a status row is drawn (requests 38 and 50).</summary>
public enum StatusKind
{
    /// <summary>A title and a value.</summary>
    Text = 0,
    /// <summary>Current out of Max.</summary>
    Bar = 1,
    /// <summary>Runs out at Until (game time): the client counts down by itself.</summary>
    Countdown = 2,
    /// <summary>On or off; with an action it is a switch.</summary>
    Toggle = 3,
    /// <summary>A button.</summary>
    Action = 4,
    /// <summary>A few short lines (Lines).</summary>
    List = 5,
}

/// <summary>How serious a status is: the client draws the frame from it (request 55).</summary>
public enum StatusSeverity { Normal = 0, Warning = 1, Danger = 2 }

/// <summary>
/// One line of what a fork system tells a player about their own character (requests 38, 50 and 55): a row of the
/// small status strip, or with a <see cref="Group"/> a row of that group's panel. Every text is an English key the
/// client translates; nothing here changes a rule.
/// </summary>
public sealed record StatusRow
{
    /// <summary>The row's name, unique for the player ("heat", "fly", "class:dragonkith/breath").</summary>
    public required string Id { get; init; }
    /// <summary>The panel it belongs to ("class:dragonkith"); empty: the status strip.</summary>
    public string Group { get; init; } = "";
    /// <summary>The panel's title, on any one row of the group.</summary>
    public string GroupName { get; init; } = "";
    public StatusKind Kind { get; init; }
    /// <summary>The icon's code ("heat", "thirst", "fly"); the client picks the picture from its own set, or shows the text.</summary>
    public string Icon { get; init; } = "";
    public StatusSeverity Severity { get; init; }
    public string Title { get; init; } = "";
    /// <summary>The short text beside the title ("38 °C", "10/adamantine").</summary>
    public string Value { get; init; } = "";
    /// <summary>
    /// What fills {0}, {1}… of the title once the client has translated the key (request 247): numbers and names as
    /// they are, never a text that itself needs translating.
    /// </summary>
    public IReadOnlyList<string> TitleArgs { get; init; } = [];
    /// <summary>The same for the value.</summary>
    public IReadOnlyList<string> ValueArgs { get; init; } = [];
    /// <summary>What the pointer shows: what it does, where the protection comes from, how to end it.</summary>
    public IReadOnlyList<string> Detail { get; init; } = [];
    /// <summary>The lines of a <see cref="StatusKind.List"/>.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [];
    /// <summary>
    /// The object each of the <see cref="Lines"/> stands for, one for one; 0: none (request 247). A click on a line
    /// picks that object. A shorter list leaves the last lines without one.
    /// </summary>
    public IReadOnlyList<uint> Objects { get; init; } = [];
    public double Current { get; init; }
    public double Max { get; init; }
    /// <summary>The game time (<see cref="World.GameTime"/>) it runs out at; 0: none. The message carries the time now.</summary>
    public double Until { get; init; }
    public bool On { get; init; }
    /// <summary>Pressed, the client sends use-feat with this feat (and <see cref="Sub"/>, <see cref="Arg"/>); -1: none.</summary>
    public int Feat { get; init; } = -1;
    public int Sub { get; init; }
    /// <summary>A number handed to the feat's script (use-feat's "arg": the local OW_UI_ARG on the user).</summary>
    public int Arg { get; init; }
    /// <summary>What the press aims at: 0 nothing, 1 a creature, 2 a place.</summary>
    public int Target { get; init; }
    /// <summary>
    /// The one creature or object the press is aimed at; 0: the player picks as <see cref="Target"/> says (request
    /// 247). Pressed, the client sends use-feat {feat, sub, arg, target} with it, without asking.
    /// </summary>
    public uint TargetId { get; init; }
    /// <summary>
    /// The one place the press is aimed at (x, y, z), sent as use-feat's "pos"; null: none (request 247). With
    /// both, <see cref="TargetId"/> wins.
    /// </summary>
    public IReadOnlyList<float>? At { get; init; }
    /// <summary>Pressed, the client sends status-act with this name instead of a feat; whoever took the name with <see cref="ForkStatus.OnAction"/> answers.</summary>
    public string Act { get; init; } = "";
    /// <summary>Why it cannot be pressed now (a key); empty: it can.</summary>
    public string Disabled { get; init; } = "";
}

/// <summary>
/// The one channel fork systems tell a player their own state through (requests 38, 50 and 55). A system adds a
/// source; once a client has asked ("status"), the rows are worked out about once a second, or at once after
/// <see cref="Soon"/>, and sent as a "status" notify to that player alone when they changed. Shared rows are one
/// list for everyone in an area (an initiative order). Nothing is saved: after a load the sources say it again.
/// A client that never asks is sent nothing.
/// </summary>
public sealed class ForkStatus : IWorldSystem
{
    const float Interval = 1f;
    readonly World _world;
    readonly Dictionary<uint, string> _sent = new();
    readonly List<Func<World, Creature, IEnumerable<StatusRow>>> _sources = new();
    readonly List<Func<World, Creature, IEnumerable<StatusRow>>> _shared = new();
    readonly Dictionary<uint, Dictionary<string, StatusRow>> _told = new();
    readonly Dictionary<string, Action<Creature, string, int>> _acts = new(StringComparer.Ordinal);
    float _timer;

    public ForkStatus(World world) { _world = world; }

    public int Order => 102;

    /// <summary>Adds what one system has to say about a player's own creature (nothing: an empty list).</summary>
    public void Add(Func<World, Creature, IEnumerable<StatusRow>> source) => _sources.Add(source);

    /// <summary>
    /// Adds rows that are the same for everyone they concern (asked once per player: the source answers from where
    /// the player is). They go out under "shared" and must hold nothing only one player may know.
    /// </summary>
    public void AddShared(Func<World, Creature, IEnumerable<StatusRow>> source) => _shared.Add(source);

    public void Remove(Func<World, Creature, IEnumerable<StatusRow>> source) { _sources.Remove(source); _shared.Remove(source); }

    /// <summary>Tells one creature's player a row until <see cref="Clear"/> (what scripts use). The same id replaces.</summary>
    public void Tell(Creature c, StatusRow row)
    {
        if (!_told.TryGetValue(c.Id, out var rows)) _told[c.Id] = rows = new(StringComparer.Ordinal);
        rows[row.Id] = row;
        Soon(c);
    }

    /// <summary>A row told with <see cref="Tell"/> and not yet taken back, or null.</summary>
    public StatusRow? Told(Creature c, string id) => _told.TryGetValue(c.Id, out var rows) ? rows.GetValueOrDefault(id) : null;

    /// <summary>Takes back a row told with <see cref="Tell"/>; an empty id: all of them.</summary>
    public void Clear(Creature c, string id = "")
    {
        if (!_told.TryGetValue(c.Id, out var rows)) return;
        if (id.Length == 0) rows.Clear(); else rows.Remove(id);
        if (rows.Count == 0) _told.Remove(c.Id);
        Soon(c);
    }

    /// <summary>
    /// Answers the presses of rows whose <see cref="StatusRow.Act"/> is this name (the player's creature, the row's
    /// id, the number sent with it). The one who answers checks that the press is allowed now.
    /// </summary>
    public void OnAction(string act, Action<Creature, string, int> handler) => _acts[act] = handler;

    /// <summary>Check again shortly (something just changed).</summary>
    public void Soon(Creature c) { if (_sent.ContainsKey(c.Id)) _timer = Math.Min(_timer, 0.1f); }

    /// <summary>The rows a player would be sent now: their own, then the shared ones.</summary>
    public (List<StatusRow> Own, List<StatusRow> Shared) Rows(Creature pc)
    {
        var own = new List<StatusRow>();
        foreach (var source in _sources) own.AddRange(source(_world, pc));
        if (_told.TryGetValue(pc.Id, out var told))
            own.AddRange(told.Values.Where(r => r.Until <= 0 || r.Until > _world.GameTime));
        var shared = new List<StatusRow>();
        foreach (var source in _shared) shared.AddRange(source(_world, pc));
        return (own, shared);
    }

    static object Wire(StatusRow r) => new
    {
        id = r.Id, group = r.Group, groupName = r.GroupName, kind = (int)r.Kind, icon = r.Icon, severity = (int)r.Severity,
        title = r.Title, value = r.Value, detail = r.Detail, lines = r.Lines, current = r.Current, max = r.Max, until = r.Until,
        on = r.On, feat = r.Feat, sub = r.Sub, arg = r.Arg, target = r.Target, act = r.Act, disabled = r.Disabled,
        titleArgs = r.TitleArgs, valueArgs = r.ValueArgs, objects = r.Objects, targetId = r.TargetId,
        at = r.At is { Count: >= 3 } at ? new[] { at[0], at[1], at[2] } : null,
    };

    void Send(Creature pc, bool always)
    {
        var (own, shared) = Rows(pc);
        var rows = own.Select(Wire).ToList();
        var all = shared.Select(Wire).ToList();
        string json = JsonSerializer.Serialize(new { rows, shared = all });
        if (!always && _sent.GetValueOrDefault(pc.Id) == json) return;
        _sent[pc.Id] = json;
        // The time now goes with it so that the client can count the "until" of a row down by itself.
        _world.Output?.Notify("status", pc, new { now = _world.GameTime, rows, shared = all }, pc);
    }

    public void Step(float dt)
    {
        // A row told with a time runs out by itself.
        if (_told.Count > 0)
            foreach (var (id, rows) in _told.ToList())
            {
                if (_world.Get<Creature>(id) is not { IsDestroyed: false }) { _told.Remove(id); continue; }
                foreach (var gone in rows.Values.Where(r => r.Until > 0 && r.Until <= _world.GameTime).Select(r => r.Id).ToList()) rows.Remove(gone);
                if (rows.Count == 0) _told.Remove(id);
            }
        _timer -= dt;
        if (_timer > 0 || _sent.Count == 0) return;
        _timer = Interval;
        if (_world.Output == null) return;
        foreach (var id in _sent.Keys.ToList())
        {
            if (_world.Get<Creature>(id) is not { HasPlayer: true, IsDestroyed: false } pc) { _sent.Remove(id); continue; }
            Send(pc, false);
        }
    }

    /// <summary>The client's status strip asks for the rows; from then on it is told when they change.</summary>
    [ClientRequest("status")]
    static void Ask(Request r) => r.World.System<ForkStatus>().Send(r.Player, true);

    /// <summary>A press of a row with an act: {act, id, arg}.</summary>
    [ClientRequest("status-act")]
    static void Press(Request r)
    {
        var status = r.World.System<ForkStatus>();
        string act = r.Str("act"), id = r.Str("id");
        if (!status._acts.TryGetValue(act, out var handler)) return;
        // Only a row the player is being shown, and not one that says it cannot be pressed.
        var (own, shared) = status.Rows(r.Player);
        if (own.Concat(shared).FirstOrDefault(x => x.Id == id && x.Act == act) is not { Disabled: "" }) return;
        handler(r.Player, id, r.Int("arg"));
        status.Soon(r.Player);
    }
}
