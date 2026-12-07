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
public sealed partial class AiDmSystem : IWorldSystem
{
    /// <summary>How near an unscripted NPC must be to hear a player speak, in metres.</summary>
    public const float Earshot = 8f;
    const int RecentLines = 20;

    readonly World _world;
    readonly Dictionary<uint, List<string>> _recent = new();
    /// <summary>What the DM has given on its own authority, by "character name|xp or gold|level", for the reward card's caps. Kept with the saved game.</summary>
    public readonly Dictionary<string, int> Given = new();
    /// <summary>The DM's notes on its campaign. Kept with the saved game.</summary>
    public AiDmCampaign Campaign = new();

    /// <summary>
    /// Everything that belongs to the host and this run rather than to the game: the settings (with the API key), the
    /// provider, the call in flight. A saved game stores every field of a world system, so none of this may be a field
    /// here: it would put the key into save files. It hangs off the instance in a static table instead.
    /// </summary>
    sealed class Host
    {
        public AiDmSettings Settings = new();
        public string? System;
        public (AiDmTrigger Trigger, string Now)? Waiting, Asked;
        public readonly List<string> ToOpen = [], GoOn = [];
        public AiDmWorldExecutor? Executor;
        public AiDmDirector? Director;
        public bool Listening, TookOver, RecapShown;
        public float ClockCheck, Quiet;
        /// <summary>The one request waiting for the player's yes or no, and for how many seconds it has waited.</summary>
        public (AiDmTrigger Trigger, AiDmToolCall Call, string Text)? Consent;
        public float ConsentAge;
        /// <summary>The host's pause, for a world without a server (tests); with one it is kept in <see cref="Setup"/>.</summary>
        public bool Paused;
        /// <summary>Why the host's attempt to switch the DM on failed; empty when it did not.</summary>
        public string StartProblem = "";
        /// <summary>Request 764: the director's clock, the calls each waiting request has had, and the timers.</summary>
        public Func<DateTime> Now = () => DateTime.Now;
        public readonly Dictionary<uint, int> Tries = new();
        public float RulingCheck, Orphaned;
    }

    /// <summary>How the host switched the DM on for a server, so the world a loaded game brings in takes it over.</summary>
    sealed record Setup(AiDmSettings Settings, IAiDmProvider? Provider, string? LogFolder, Func<DateTime>? Clock)
    {
        /// <summary>The host paused the DM (the panel). Kept here so that loading a game does not start it again.</summary>
        public bool Paused;
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AiDmSystem, Host> Hosts = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameServer, Setup> Setups = new();
    Host H => Hosts.GetOrCreateValue(this);

    AiDmSettings _settings { get => H.Settings; set => H.Settings = value; }
    string? _system { get => H.System; set => H.System = value; }
    (AiDmTrigger Trigger, string Now)? _waiting { get => H.Waiting; set => H.Waiting = value; }
    (AiDmTrigger Trigger, string Now)? _asked { get => H.Asked; set => H.Asked = value; }
    List<string> _toOpen => H.ToOpen;
    List<string> _goOn => H.GoOn;
    AiDmWorldExecutor? _executor { get => H.Executor; set => H.Executor = value; }
    bool _listening { get => H.Listening; set => H.Listening = value; }

    public AiDmDirector? Director { get => H.Director; private set => H.Director = value; }
    /// <summary>What carries the DM's actions out in this world; null while the DM is off.</summary>
    public AiDmWorldExecutor? Executor => H.Executor;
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
        world.Events.QuestChanged += OnQuest;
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
        H.StartProblem = "";
        _settings = settings;
        _system = null;
        _waiting = null;
        _asked = null;
        _toOpen.Clear();
        _goOn.Clear();
        if (_world.Output is GameServer server)
        {
            bool paused = Setups.TryGetValue(server, out var old) && old.Paused;
            Setups.Remove(server);
            if (settings.Enabled) Setups.Add(server, new Setup(settings, provider, logFolder, clock) { Paused = paused });
        }
        if (!settings.Enabled) return;
        H.Now = clock ?? (() => DateTime.Now);
        var executor = _executor = new AiDmWorldExecutor(_world, settings, Players, Note) { AskConsent = AskConsent };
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
                if (Undone(pc, text) || Answered(pc, text)) break;
                var pact = Campaign.Pact;
                if (pact.Asked && !pact.Done)
                {
                    // The first thing said after the questions is taken as the answer; the questions are not asked twice.
                    pact.Done = true;
                    if (SkipWords.Contains(text.Trim().TrimEnd('。', '.', '！', '!').ToLowerInvariant()))
                    {
                        _world.Output?.SendMessage(pc, "【城主】好，那就直接开始。想到什么随时在城主频道告诉我。");
                        break;
                    }
                    Ask(new AiDmTrigger(true, pc.Id, "session zero"), $"{Name(pc)} answers your questions before play (what kind of game they want, the tone, how hard, their character's background, what they do not want to meet): \"{text}\". Record it with set_agreement, then tell them in a sentence or two what you understood and that the game begins. If it is not an answer to those questions, just reply to it.");
                    break;
                }
                Ask(new AiDmTrigger(true, pc.Id, "dm channel"), $"{Name(pc)} speaks to you, the DM: \"{text}\"");
                break;
            case ChatChannel.Talk or ChatChannel.Whisper or ChatChannel.Shout:
                Note(pc.Area, $"{Name(pc)}: {text}");
                if (channel == ChatChannel.Talk && _settings.LevelOn(2) && Listener(pc))
                    Ask(new AiDmTrigger(true, pc.Id, "spoke near an npc"), $"{Name(pc)} says aloud: \"{text}\". An NPC without scripted dialogue, or one of the party's companions, who hears this may answer, if they would.");
                break;
        }
    }

    /// <summary>Whether an NPC the DM may voice stands within earshot.</summary>
    bool Listener(Creature pc) => pc.Area!.ObjectsOf<Creature>().Any(c =>
        c != pc && (c.Conversation.Length == 0 || c.Master == pc.Id && c.AssociateType == OpenWinter.Game.Society.AssociateService.Henchman && !c.IsDead)
        && Vector3.Distance(c.Position, pc.Position) <= Earshot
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

    /// <summary>The module's own journal moved on (the DM's own quests, which it has just written itself, are not news to it).</summary>
    void OnQuest(Creature pc, string tag, int state, bool removed)
    {
        if (Director == null || removed || pc.Area == null || !Players().Contains(pc)) return;
        if (_world.System<Players.JournalService>().Dynamic(pc, tag) is { Source: NarrationCard.Narrator }) return;
        Note(pc.Area, $"{Name(pc)}'s journal entry '{tag}' moved to stage {state}.");
        Ask(new AiDmTrigger(false, pc.Id, "quest " + tag), $"The module's own quest '{tag}' has just moved on for {Name(pc)} (stage {state}). The module tells its own story: add at most a line of colour or a companion's reaction, or do nothing.");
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
        if (Campaign.SinceSummary >= SummaryAtRest) { Summarize(pc); return; }
        Ask(new AiDmTrigger(false, pc.Id, "rested"), $"{Name(pc)} has just finished resting. If something would have changed meanwhile, say so briefly; otherwise do nothing.");
    }

    string? Ask(AiDmTrigger trigger, string now, IReadOnlyCollection<string>? opened = null)
    {
        if (Director == null || _executor == null || _world.Get(trigger.Player) is not Creature { Area: { } area } pc) return "off";
        if (Paused)
        {
            if (trigger.AskedByPlayer) _world.Output?.SendMessage(pc, "【城主】我已暂停。在城主面板按「继续」后再叫我。");
            return "paused";
        }
        var party = new List<Creature> { pc };
        party.AddRange(Players().Where(p => p != pc && p.Area == area));
        var scene = AiDmScene.Read(_world, party);
        if (_recent.TryGetValue(area.Id, out var lines)) scene.Recent.AddRange(lines);
        scene.Remembered.AddRange(Campaign.Relevant(scene.Party.Concat(scene.Nearby).Select(b => b.Name), _world.Events.GameHours));
        scene.Now = now;
        var caps = _world.AiCapabilities;
        foreach (var (card, facts) in caps.SceneFacts(_world, _executor.Party(trigger)))
            foreach (string fact in facts) scene.Facts.Add($"{card}: {fact}");
        _system ??= AiDmPrompt.System(_settings, _world.Module.Name.Resolve(_world.Resources.Talk), "", _executor.Catalogue());
        _executor.Opened = opened ?? [];
        string? why = Director.Request(trigger, _system, scene.Render());
        _executor.Opened = [];
        if (why == null) _asked = (trigger, now);
        if (why != null && trigger.AskedByPlayer && trigger.Reason != RulingReason)
        {
            if (why == "busy") _waiting = (trigger, now);   // the newest question waits for the call in flight; an older one is dropped
            else if (Sorry(why) is { } sorry) _world.Output?.SendMessage(pc, sorry);
        }
        if (why == null) H.Quiet = 0;
        return why;
    }

    /// <summary>How long a request for consent waits for the player's answer, in seconds, before it lapses.</summary>
    public const float ConsentSeconds = 300;
    static readonly HashSet<string> YesWords = ["同意", "好", "好的", "可以", "行", "是", "yes", "y", "ok", "准", "批准"];
    static readonly HashSet<string> NoWords = ["拒绝", "拒絕", "不", "不行", "不要", "不可以", "否", "no", "n", "不同意"];
    static readonly HashSet<string> UndoWords = ["撤销", "撤銷", "撤回", "undo"];
    static string Word(string text) => text.Trim().TrimEnd('。', '.', '！', '!', '~', '～').ToLowerInvariant();

    /// <summary>A tool that needs consent was called: the player is asked on the DM channel. One request at a time.</summary>
    string? AskConsent(AiDmTrigger trigger, AiDmToolCall call, string text)
    {
        if (H.Consent != null) return "another request is still waiting for the player's answer";
        if (_world.Get(trigger.Player) is not Creature pc || !Players().Contains(pc)) return "there is no player to ask";
        H.Consent = (trigger, call, text);
        H.ConsentAge = 0;
        _world.Output?.SendMessage(pc, $"【城主】（需要你的同意）{text} 在城主频道回复「同意」或「拒绝」。");
        Note(pc.Area, $"You asked {Name(pc)} for consent to {call.Name}: {text}");
        return null;
    }

    /// <summary>The player's yes or no to the waiting request. False when the line is neither.</summary>
    bool Answered(Creature pc, string text)
    {
        if (H.Consent is not { } asked || _executor == null) return false;
        string word = Word(text);
        bool yes = YesWords.Contains(word);
        if (!yes && !NoWords.Contains(word)) return false;
        H.Consent = null;
        if (!yes)
        {
            Note(pc.Area, $"{Name(pc)} refused your request ({asked.Call.Name}).");
            _world.Output?.SendMessage(pc, "【城主】好，那就不这么做。");
            Ask(new AiDmTrigger(true, pc.Id, "consent refused"), $"{Name(pc)} said no to your request ({asked.Call.Name}: {asked.Text}). It was not done and must not be asked again soon. Carry on another way, briefly.");
            return true;
        }
        string? why = _executor.RunConsented(asked.Trigger with { Player = pc.Id }, asked.Call, out string result);
        Note(pc.Area, why == null ? $"{Name(pc)} agreed; {asked.Call.Name} is done{(result.Length > 0 ? ": " + result : "")}." : $"{Name(pc)} agreed, but {asked.Call.Name} could not be done: {why}");
        if (why != null) _world.Output?.SendMessage(pc, "【城主】（没能办到，情况已经变了。）");
        Ask(new AiDmTrigger(true, pc.Id, "consent given"), why == null
            ? $"{Name(pc)} agreed to your request ({asked.Call.Name}: {asked.Text}) and it is now done{(result.Length > 0 ? ": " + result : "")}. Tell what follows in a sentence or two."
            : $"{Name(pc)} agreed to your request ({asked.Call.Name}), but it could not be done: {why}. Say so briefly and carry on.");
        return true;
    }

    /// <summary>"撤销" on the DM channel takes back the DM's last action that can be taken back. No model call.</summary>
    bool Undone(Creature pc, string text)
    {
        if (!UndoWords.Contains(Word(text))) return false;
        var caps = _world.AiCapabilities;
        var last = caps.History.FirstOrDefault(h => h.CanUndo && !h.Undone);
        string? why = last == null ? "nothing" : caps.Undo(last.Id);
        if (why == null) Note(pc.Area, $"{Name(pc)} took back your action {last!.Tool} ({last.UndoLabel}). It no longer stands.");
        _world.Output?.SendMessage(pc, last == null ? "【城主】没有可以撤销的动作。" : why == null ? "【城主】已撤销我上一个动作。" : "【城主】这个动作现在无法撤销。");
        return true;
    }

    // ---- the player's panel ---------------------------------------------------------------------------------------

    /// <summary>The host's pause: nothing is asked of the model while it is on. A request already waiting for consent can still be answered.</summary>
    public bool Paused
    {
        get => _world.Output is GameServer server && Setups.TryGetValue(server, out var setup) ? setup.Paused : H.Paused;
        set
        {
            if (_world.Output is GameServer server && Setups.TryGetValue(server, out var setup)) setup.Paused = value;
            else H.Paused = value;
            if (value) _waiting = null;
        }
    }

    /// <summary>The host switched the DM on and it could not start (no key, a provider that cannot be made): kept for the panel.</summary>
    public void StartFailed(string why)
    {
        Director?.Stop();
        Director = null;
        // Not kept as the server's switch: a start that failed must not be tried again on every step, nor after a load.
        if (_world.Output is GameServer server) Setups.Remove(server);
        H.StartProblem = why.Length > 200 ? why[..200] : why;
    }

    /// <summary>Who may pause the DM: the host of a single-player game, or a dungeon master.</summary>
    public bool MayPause(Creature pc) => pc.Player?.IsDM == true || pc.IsDMAvatar || _world.Output is not GameServer server || server.Options.SaveGames;

    /// <summary>
    /// What the panel shows a player. Only what the player may know: which kind of action the DM took (never its
    /// arguments, which can hold what is still hidden), their own agreement, the recap they were already shown.
    /// Never the key, the endpoint or a provider's error text.
    /// </summary>
    public object PanelState(Creature pc)
    {
        var budget = Director?.Budget;
        var pact = Campaign.Pact;
        string problem = Director?.LastProblem switch
        {
            null or "" => "",
            "daily token budget used up" => "budget",
            "too many calls this minute" => "rate",
            "cooling down" => "",
            _ => "error",
        };
        return new
        {
            on = Director != null,
            paused = Paused,
            canPause = MayPause(pc),
            busy = Director?.Busy == true,
            model = Director != null ? _settings.Model : "",
            tokens = budget?.TokensToday ?? 0,
            budget = Director != null ? _settings.DailyTokenBudget : 0,
            calls = budget?.CallsSession ?? 0,
            problem,
            // The host's own machine said this; other players are told only that the DM is not there.
            startProblem = MayPause(pc) ? H.StartProblem : "",
            consent = H.Consent is { } c ? new { text = c.Text } : null,
            history = _world.AiCapabilities.History.Select(h => new { id = h.Id, tool = h.Tool, canUndo = h.CanUndo, undone = h.Undone, at = new DateTimeOffset(h.At, TimeSpan.Zero).ToUnixTimeSeconds() }).ToList(),
            pact = new { done = pact.Done, style = pact.Style, tone = pact.Tone, difficulty = pact.Difficulty, background = pact.Background, avoid = pact.Avoid.ToList() },
            recap = Campaign.Summaries.Count > 0 ? Campaign.Summaries[^1] : "",
        };
    }

    /// <summary>A button of the panel: "yes"/"no" to the waiting request, "undo" (one action by id, or the last), "pause"/"resume".</summary>
    public void PanelAct(Creature pc, string action, int id = 0)
    {
        if (Director == null || !Players().Contains(pc) && !MayPause(pc)) return;
        switch (action)
        {
            case "yes" or "no":
                if (H.Consent != null) Answered(pc, action);
                break;
            case "undo" when id > 0:
                var caps = _world.AiCapabilities;
                var entry = caps.History.FirstOrDefault(h => h.Id == id);
                string? why = caps.Undo(id);
                if (why == null && entry != null) Note(pc.Area, $"{Name(pc)} took back your action {entry.Tool} ({entry.UndoLabel}). It no longer stands.");
                _world.Output?.SendMessage(pc, why == null ? "【城主】已撤销那个动作。" : why.StartsWith("a later action") ? "【城主】要先撤销它之后的动作。" : "【城主】这个动作现在无法撤销。");
                break;
            case "undo":
                Undone(pc, "undo");
                break;
            case "pause" or "resume" when MayPause(pc):
                Paused = action == "pause";
                foreach (var p in Players()) _world.Output?.SendMessage(p, Paused ? "【城主】已暂停。" : "【城主】我回来了。");
                break;
        }
    }

    /// <summary>Session zero: put once to a new game's player. One free answer on the DM channel covers it; the model sorts it into the agreement.</summary>
    public const string SessionZero = "【城主】开始之前，想先听听你想要怎样的冒险。请在城主频道用一两句话告诉我："
        + "①偏好探索、战斗还是剧情；②基调（英雄、黑暗、轻松……）；③难度（轻松／普通／困难）；④你的角色来自哪里、在意什么；⑤有什么内容不想遇到。"
        + "不想回答就说「跳过」，之后也随时可以改。我做的事若不合意，在城主频道说「撤销」就能收回上一个动作。";
    static readonly HashSet<string> SkipWords = ["跳过", "跳過", "skip", "略过", "不用"];

    /// <summary>How many answered calls go by before the DM is asked to write a summary (sooner when the party rests).</summary>
    public const int SummaryEvery = 20, SummaryAtRest = 6;

    /// <summary>Asks for the summary of what has happened, with the planning model when the host set one. It skips the cooldown: it is bookkeeping, not chatter.</summary>
    void Summarize(Creature pc)
    {
        if (Director == null || _executor == null || Paused || pc.Area is not { } area) return;
        var scene = AiDmScene.Read(_world, [pc]);
        if (_recent.TryGetValue(area.Id, out var lines)) scene.Recent.AddRange(lines);
        scene.Remembered.AddRange(Campaign.Relevant([], _world.Events.GameHours));
        scene.Now = $"Bookkeeping, not a scene: call {NotesCard.SummaryTool} with the summary of what has happened since \"So far\" above, and remember any fact, person or thread you have not noted yet. Say nothing to the players.";
        _system ??= AiDmPrompt.System(_settings, _world.Module.Name.Resolve(_world.Resources.Talk), "", _executor.Catalogue());
        _executor.Opened = ["notes"];
        if (Director.Request(new AiDmTrigger(false, pc.Id, "summary", AiDmTrigger.MaxDepth), _system, scene.Render(), plan: true) == null) Campaign.SinceSummary = 0;
        _executor.Opened = [];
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
            if (trigger.Depth < AiDmTrigger.MaxDepth && _asked is { } asked && asked.Trigger == trigger)
            {
                string more = asked.Now;
                if (results.Count > 0) more += "\n" + string.Join("\n", results);
                if (names.Count > 0)
                    more += "\nYou opened these capabilities; their tools are available now:\n" + string.Join("\n", names.Select(n => _world.AiCapabilities.Describe(n)).Where(d => d != null));
                Ask(trigger with { Depth = trigger.Depth + 1 }, more, names);
                return;
            }
        }
        if (trigger.Reason == RulingReason) { RulingMissed(trigger.Player); return; }
        // A player who asked and got nothing because the call failed is told so, rather than left waiting.
        if (trigger.AskedByPlayer && reply.Stop is AiDmStop.Error or AiDmStop.Refused && _world.Get(trigger.Player) is Creature pc)
            _world.Output?.SendMessage(pc, "【城主】（暂时无法回应，请稍后再试。）");
        if (ran > 0 && trigger.Reason != "summary" && ++Campaign.SinceSummary >= SummaryEvery && _world.Get(trigger.Player) is Creature who) Summarize(who);
    }

    public void Step(float dt)
    {
        if (Director == null)
        {
            // The world of a loaded game: the host's switch for this server carries over.
            if (H.TookOver || _world.Output is not GameServer server || !Setups.TryGetValue(server, out var setup)) { StepOrphanRulings(dt); return; }
            H.TookOver = true;
            try { Configure(setup.Settings, setup.Provider, setup.LogFolder, setup.Clock); }
            catch (Exception e) { StartFailed(e.Message); }   // a provider that cannot be made must not stop the loaded game
            if (Director == null) return;
        }
        Director.Pump();
        H.RulingCheck -= dt;
        StepRulings();
        if (!H.RecapShown && Players().Any(p => p.Area != null))
        {
            H.RecapShown = true;
            if (Campaign.Summaries.Count > 0)
                foreach (var pc in Players()) _world.Output?.SendMessage(pc, "【前情提要】" + Campaign.Summaries[^1]);
            else if (!Campaign.Pact.Asked)
            {
                Campaign.Pact.Asked = true;
                foreach (var pc in Players()) _world.Output?.SendMessage(pc, SessionZero);
            }
        }
        if (H.Consent is { } lapsing && (H.ConsentAge += dt) >= ConsentSeconds)
        {
            H.Consent = null;
            if (_world.Get(lapsing.Trigger.Player) is Creature who) Note(who.Area, $"Your request ({lapsing.Call.Name}) went unanswered and lapsed; it was not done.");
        }
        // A long quiet: with someone playing and no fight on, the DM is asked once whether to stir things. Silence is a fine answer.
        H.Quiet += dt;
        if (_settings.IdleMinutes > 0 && H.Quiet >= _settings.IdleMinutes * 60f)
        {
            H.Quiet = 0;
            if (Players().FirstOrDefault(p => p.Area != null && !p.IsDead && !p.InCombat) is { } idle)
                Ask(new AiDmTrigger(false, idle.Id, "quiet"), "Nothing has happened for a while. If an open thread, a clock or a companion would naturally stir now, bring it in with a line or two; if the player is simply busy, do nothing.");
        }
        if ((H.ClockCheck -= dt) <= 0)
        {
            H.ClockCheck = 3f;
            double hours = _world.Events.GameHours;
            foreach (var clock in Campaign.Clocks.Where(c => !c.Fired && c.Due <= hours).ToList())
            {
                if (Players().FirstOrDefault(p => p.Area != null) is not { } pc) break;
                Note(pc.Area, $"The clock '{clock.Id}' ran out: {clock.Text}");
                // Held by the gate: it stays unfired and is tried again, so a clock is never lost to the cooldown.
                clock.Fired = Ask(new AiDmTrigger(false, pc.Id, "clock " + clock.Id), $"Your clock '{clock.Id}' has just run out: {clock.Text}. Bring it into the world now, as the party would come to know of it; if they could not know yet, note it and say nothing.") == null;
                break;
            }
        }
        if (_waiting is { } w && !Director.Busy)
        {
            _waiting = null;
            Ask(w.Trigger, w.Now);
        }
    }
}
