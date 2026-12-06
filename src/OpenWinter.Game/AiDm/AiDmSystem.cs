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

    public AiDmDirector? Director { get; private set; }
    /// <summary>The players, for worlds without a server (tests).</summary>
    public Func<IEnumerable<Creature>>? PlayersOverride;
    public int Order => 60;

    public AiDmSystem(World world)
    {
        _world = world;
        world.Events.PlayerChatted += OnChat;
        world.Events.PlayerEnteredArea += OnEnter;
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
        if (!settings.Enabled) return;
        var executor = new AiDmWorldExecutor(_world, Players, note: Note);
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

    void Ask(AiDmTrigger trigger, string now)
    {
        if (Director == null || _world.Get(trigger.Player) is not Creature { Area: { } area } pc) return;
        var party = new List<Creature> { pc };
        party.AddRange(Players().Where(p => p != pc && p.Area == area));
        var scene = AiDmScene.Read(_world, party);
        if (_recent.TryGetValue(area.Id, out var lines)) scene.Recent.AddRange(lines);
        scene.Now = now;
        _system ??= AiDmPrompt.System(_settings, _world.Module.Name.Resolve(_world.Resources.Talk), "");
        string? why = Director.Request(trigger, _system, scene.Render());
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
