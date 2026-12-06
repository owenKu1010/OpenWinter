using System.Numerics;
using System.Text.Json;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Net;

namespace OpenWinter.Game.AiDm;

/// <summary>
/// The AI Dungeon Master in a running world. Does nothing until the host configures it with settings that are
/// switched on. Then: a player's line on the DM channel is a question to the DM; a line said aloud near an NPC that
/// has no scripted dialogue may be answered by that NPC; and a player's first step into an area gets a short scene
/// description. Every call goes through <see cref="AiDmDirector"/>'s gate and validation.
/// </summary>
public sealed class AiDmSystem : IWorldSystem
{
    /// <summary>How near an unscripted NPC must be to hear a player speak, in metres.</summary>
    public const float Earshot = 8f;
    const int RecentLines = 20;

    readonly World _world;
    readonly Dictionary<uint, List<string>> _recent = new();
    AiDmSettings _settings = new();
    string? _system;
    (AiDmTrigger Trigger, string Now)? _waiting;
    (AiDmTrigger Trigger, string Now)? _asked;
    readonly List<string> _toOpen = [];
    readonly List<string> _goOn = [];
    AiDmWorldExecutor? _executor;
    bool _listening;

    public AiDmDirector? Director { get; private set; }
    /// <summary>The players, for worlds without a server (tests).</summary>
    public Func<IEnumerable<Creature>>? PlayersOverride;
    public int Order => 60;

    public AiDmSystem(World world)
    {
        _world = world;
        world.Events.PlayerChatted += OnChat;
        world.Events.PlayerEnteredArea += OnEnter;
        world.Events.CombatStarted += (area, pcs) => { if (Director != null) Note(area, "A fight broke out."); };
        world.Events.CombatEnded += OnCombatEnded;
        world.Events.PlayerDowned += OnDowned;
        world.Events.PlayerRested += OnRested;
        world.Events.CreatureDied += (dead, killer) => { if (Director != null && dead.Area is { } a && Players().Any(p => p.Area == a)) Note(a, $"{Name(dead)} died{(killer != null ? ", killed by " + Name(killer) : "")}."); };
        world.Events.ConversationStarted += (pc, npc) => { if (Director != null) Note(pc.Area, $"{Name(pc)} began the module's scripted conversation with {Name(npc)}."); };
    }

    IEnumerable<Creature> Players() => PlayersOverride?.Invoke()
        ?? (_world.Output as GameServer)?.Sessions.Where(s => !s.IsDM && s.PlayerCreature != null).Select(s => s.PlayerCreature!)
        ?? [];

    /// <summary>Turns the DM on with these settings (or off, when they are not enabled). A null provider is made from the settings.</summary>
    public void Configure(AiDmSettings settings, IAiDmProvider? provider = null, string? logFolder = null, Func<DateTime>? clock = null)
    {
        Director?.Stop();
        Director = null;
        _settings = settings;
        _system = null;
        _waiting = null;
        _asked = null;
        _toOpen.Clear();
        _goOn.Clear();
        if (!settings.Enabled) return;
        var executor = _executor = new AiDmWorldExecutor(_world, settings, Players, Note);
        if (!_listening) { _listening = true; _world.AiCapabilities.Notified += OnNote; }   // not in the constructor: the cards are collected from the finished world
        Director = new AiDmDirector(settings, provider ?? AiDmDirector.CreateProvider(settings), executor, logFolder != null ? new AiDmLog(logFolder) : null, clock);
        Director.Answered += OnAnswered;
    }

    /// <summary>Reads the "aiDm" object of config/local.json. False when there is none, it is off or it cannot be read.</summary>
    public bool ConfigureFromFile(string? localJson, string? logFolder)
    {
        try
        {
            if (string.IsNullOrEmpty(localJson) || !File.Exists(localJson)) return false;
            using var doc = JsonDocument.Parse(File.ReadAllText(localJson), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("aiDm", out var o)) return false;
            var settings = AiDmSettings.FromJson(o);
            if (!settings.Enabled) return false;
            Configure(settings, null, logFolder);
            Console.WriteLine($"[aidm] on: {settings.Provider}, model {settings.Model}, levels {string.Join(",", Enumerable.Range(1, 4).Where(settings.LevelOn))}");
            return true;
        }
        catch (Exception e)   // a bad settings file or a provider that cannot start must not stop the game from loading
        {
            Console.Error.WriteLine($"[aidm] not started: {e.Message}");
            return false;
        }
    }

    void Note(Area? area, string line)
    {
        if (area == null) return;
        if (!_recent.TryGetValue(area.Id, out var lines)) _recent[area.Id] = lines = [];
        lines.Add(line);
        if (lines.Count > RecentLines) lines.RemoveAt(0);
    }

    /// <summary>The model opened a card (the narration card's opener calls this): its rules and tools go with a follow-up call.</summary>
    public void Open(string card)
    {
        if (!_toOpen.Contains(card)) _toOpen.Add(card);
    }

    /// <summary>A tool's result the model must see before it goes on (a check that was rolled): it goes with a follow-up call.</summary>
    public void GoOn(string result) => _goOn.Add(result);

    /// <summary>A system told the DM something through its card. It goes into the scene's record; one worth a reaction also calls the DM, through the usual gate.</summary>
    void OnNote(Capabilities.AiDmNote note)
    {
        if (Director == null || (note.Area ?? note.About?.Area) is not { } area) return;
        Note(area, $"[{note.Card}] {note.Text}");
        if (note.Weight < 1) return;
        var pc = note.About != null && Players().Contains(note.About) ? note.About : Players().FirstOrDefault(p => p.Area == area);
        if (pc != null) Ask(new AiDmTrigger(false, pc.Id, $"{note.Card}.{note.Event}"), $"This just happened, and you may react to it or let it pass: {note.Text}");
    }

    string Name(GameObject o) => o.DisplayName(_world.Resources.Talk);

    void OnChat(Creature pc, ChatChannel channel, string text)
    {
        if (Director == null || pc.Area == null || pc.Player is { IsDM: true }) return;
        switch (channel)
        {
            case ChatChannel.Dm:
                Note(pc.Area, $"{Name(pc)} (to you, the DM): {text}");
                Ask(new AiDmTrigger(true, pc.Id, "dm channel"), $"{Name(pc)} speaks to you, the DM: \"{text}\"");
                break;
            case ChatChannel.Talk or ChatChannel.Whisper or ChatChannel.Shout:
                Note(pc.Area, $"{Name(pc)}: {text}");
                if (channel == ChatChannel.Talk && _settings.LevelOn(2) && Listener(pc))
                    Ask(new AiDmTrigger(true, pc.Id, "spoke near an npc"), $"{Name(pc)} says aloud: \"{text}\". An NPC without scripted dialogue who hears this may answer, if they would.");
                break;
        }
    }

    /// <summary>Whether an NPC the DM may voice stands within earshot.</summary>
    bool Listener(Creature pc) => pc.Area!.ObjectsOf<Creature>().Any(c =>
        c != pc && c.Conversation.Length == 0 && Vector3.Distance(c.Position, pc.Position) <= Earshot
        && DungeonMaster.DMActions.CanSay(c, "x", 0) && !_world.Factions.IsEnemy(c, pc));

    void OnEnter(Creature pc, Area area, bool firstTime)
    {
        if (Director == null || !firstTime) return;
        Ask(new AiDmTrigger(false, pc.Id, "entered " + area.ResRef), $"{Name(pc)} has just entered this area for the first time. Set the scene in two or three sentences.");
    }

    void OnCombatEnded(Area area, IReadOnlyList<Creature> fought)
    {
        if (Director == null || fought.FirstOrDefault(p => p.Area == area && !p.IsDead) is not { } pc) return;
        Ask(new AiDmTrigger(false, pc.Id, "combat ended"), "The fight here has just ended. If it is worth a line, say in one or two sentences how it leaves the scene; otherwise do nothing.");
    }

    void OnDowned(Creature pc, GameObject? by)
    {
        if (Director == null) return;
        Note(pc.Area, $"{Name(pc)} fell{(by != null ? " to " + Name(by) : "")} and is dying.");
        Ask(new AiDmTrigger(false, pc.Id, "player downed"), $"{Name(pc)} has just fallen and is dying. Describe the moment in one or two sentences; do not decide whether they live.");
    }

    void OnRested(Creature pc)
    {
        if (Director == null) return;
        Note(pc.Area, $"{Name(pc)} finished resting.");
        Ask(new AiDmTrigger(false, pc.Id, "rested"), $"{Name(pc)} has just finished resting. If something would have changed meanwhile, say so briefly; otherwise do nothing.");
    }

    void Ask(AiDmTrigger trigger, string now, IReadOnlyCollection<string>? opened = null)
    {
        if (Director == null || _executor == null || _world.Get(trigger.Player) is not Creature { Area: { } area } pc) return;
        var party = new List<Creature> { pc };
        party.AddRange(Players().Where(p => p != pc && p.Area == area));
        var scene = AiDmScene.Read(_world, party);
        if (_recent.TryGetValue(area.Id, out var lines)) scene.Recent.AddRange(lines);
        scene.Now = now;
        var caps = _world.AiCapabilities;
        foreach (var (card, facts) in caps.SceneFacts(_world, _executor.Party(trigger)))
            foreach (string fact in facts) scene.Facts.Add($"{card}: {fact}");
        _system ??= AiDmPrompt.System(_settings, _world.Module.Name.Resolve(_world.Resources.Talk), "", _executor.Catalogue());
        _executor.Opened = opened ?? [];
        string? why = Director.Request(trigger, _system, scene.Render());
        _executor.Opened = [];
        if (why == null) _asked = (trigger, now);
        if (why == null || !trigger.AskedByPlayer) return;
        if (why == "busy") _waiting = (trigger, now);   // the newest question waits for the call in flight; an older one is dropped
        else if (Sorry(why) is { } sorry) _world.Output?.SendMessage(pc, sorry);
    }

    static string? Sorry(string why) => why switch
    {
        "daily token budget used up" => "【城主】今天的额度已经用完了，明天再来问我吧。",
        "too many calls this minute" => "【城主】稍等片刻，我一时应付不过来。",
        _ => null,
    };

    void OnAnswered(AiDmTrigger trigger, AiDmReply reply, int ran)
    {
        // The model opened capabilities: the same moment again, now with their rules and tools. Once only, so it cannot loop.
        if (_toOpen.Count > 0 || _goOn.Count > 0)
        {
            var names = _toOpen.ToList();
            var results = _goOn.ToList();
            _toOpen.Clear();
            _goOn.Clear();
            if (!trigger.FollowUp && _asked is { } asked && asked.Trigger == trigger)
            {
                string more = asked.Now;
                if (results.Count > 0) more += "\n" + string.Join("\n", results);
                if (names.Count > 0)
                    more += "\nYou opened these capabilities; their tools are available now:\n" + string.Join("\n", names.Select(n => _world.AiCapabilities.Describe(n)).Where(d => d != null));
                Ask(trigger with { FollowUp = true }, more, names);
                return;
            }
        }
        // A player who asked and got nothing because the call failed is told so, rather than left waiting.
        if (trigger.AskedByPlayer && reply.Stop is AiDmStop.Error or AiDmStop.Refused && _world.Get(trigger.Player) is Creature pc)
            _world.Output?.SendMessage(pc, "【城主】（暂时无法回应，请稍后再试。）");
    }

    public void Step(float dt)
    {
        if (Director == null) return;
        Director.Pump();
        if (_waiting is { } w && !Director.Busy)
        {
            _waiting = null;
            Ask(w.Trigger, w.Now);
        }
    }
}
