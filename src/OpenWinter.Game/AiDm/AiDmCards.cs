using OpenWinter.Game.Capabilities;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.AiDm;

/// <summary>
/// The Dungeon Master's own voice as a capability card (request 493): narration to the area, a private word to one
/// player, and opening another card. All resident, so every call has them.
/// </summary>
public sealed class NarrationCard : IAiDmCapability
{
    public const string OpenTool = "open_capability", Narrator = "城主";
    /// <summary>The DM as an actor without a connection (request 486), for the engine's DM actions.</summary>
    internal static readonly DungeonMaster.DmActor Dm = new(Narrator);

    public string Name => "narration";
    public string Summary => "The Dungeon Master's own voice: narration to the area, a private word to one player, and opening other capabilities.";
    public IReadOnlyList<Type> Covers => [typeof(AiDmSystem)];
    public IReadOnlyList<AiDmToolSpec> Tools => Specs;

    /// <summary>
    /// One player's copy of a passage: the <c>narrate</c> notify the client shows as a banner (request 488's shape), and the
    /// chat line as the record. Not <see cref="WorldNarration.Narrate"/> itself, whose chat line carries no name: in the
    /// log the DM's words must be told from the server's.
    /// </summary>
    static void Tell(World world, Creature pc, string text, string chat, int style)
    {
        world.Output!.Notify("narrate", pc, new { text, style, from = Narrator }, pc);
        world.Output.SendMessage(pc, chat);
    }

    public static readonly IReadOnlyList<AiDmToolSpec> Specs =
    [
        new("narrate", 1, "Describe the scene or what happens, to every player in the area. Use for scene-setting and consequences, not for an NPC's words.",
            [new AiDmParam("text", AiDmType.String, "Narration in Simplified Chinese.")],
            Check: (ctx, a) => ctx.World.Output == null ? "the world has no output" : a.Str("text").Trim().Length == 0 ? "'text' is empty"
                : ctx.Party.Players.Count == 0 ? "no player to narrate to" : null,
            Execute: (ctx, a) =>
            {
                string text = a.Str("text").Trim();
                foreach (var pc in ctx.Party.Players) Tell(ctx.World, pc, text, $"【{Narrator}】{text}", WorldNarration.Normal);
                ctx.Note(ctx.Party.Area, "You narrated: " + text);
                return AiDmDone.Ok("narrated");
            }) { Resident = true },
        new("whisper_player", 1, "Tell one player something only they notice or know.",
            [new AiDmParam("player", AiDmType.ObjectId, "The player."), new AiDmParam("text", AiDmType.String, "Simplified Chinese.")],
            Check: (ctx, a) => ctx.World.Output == null ? "the world has no output" : a.Str("text").Trim().Length == 0 ? "'text' is empty"
                : a.Creature("player") is not { } pc || !ctx.Party.Players.Contains(pc) ? "no such player here" : null,
            Execute: (ctx, a) =>
            {
                var pc = a.Creature("player")!;
                string text = a.Str("text").Trim();
                Tell(ctx.World, pc, text, $"【{Narrator}·私语】{text}", WorldNarration.Whisper);
                ctx.Note(pc.Area, $"You told {pc.DisplayName(ctx.World.Resources.Talk)} privately: {text}");
                return AiDmDone.Ok("told");
            }) { Resident = true },
        new(OpenTool, 1, "Open one capability from the catalogue to get its rules and tools on your next turn. Open one only when the moment needs it.",
            [new AiDmParam("name", AiDmType.String, "The capability's name as the catalogue lists it.")],
            Check: (ctx, a) => ctx.World.AiCapabilities.Find(a.Str("name")) == null ? $"no capability named '{a.Str("name")}'; use a name from the catalogue" : null,
            Execute: (ctx, a) =>
            {
                ctx.World.System<AiDmSystem>().Open(a.Str("name"));
                return AiDmDone.Ok("opened; its tools come with your next turn");
            }) { Resident = true },
    ];
}

/// <summary>Speaking for the module's characters that have no scripted dialogue of their own (request 487's say).</summary>
public sealed class NpcCard : IAiDmCapability
{
    public string Name => "npc";
    public string Summary => "Speak for non-player characters that have no scripted dialogue of their own.";
    public IReadOnlyList<Type> Covers => [typeof(DungeonMaster.DMActions), typeof(DungeonMaster.DungeonMasterSystem), typeof(Conversations.ConversationService)];
    public IReadOnlyList<AiDmToolSpec> Tools => Specs;

    static int Volume(AiDmArgs a) => a.Str("volume") switch { "whisper" => 1, "shout" => 2, _ => 0 };

    public static readonly IReadOnlyList<AiDmToolSpec> Specs =
    [
        new("npc_say", 2, "Have an NPC say a line aloud in character.",
            [
                new AiDmParam("npc", AiDmType.ObjectId, "The speaker."), new AiDmParam("text", AiDmType.String, "The NPC's words, Simplified Chinese."),
                new AiDmParam("volume", AiDmType.String, "talk (default), whisper or shout") { Required = false, Choices = ["talk", "whisper", "shout"] },
            ],
            Check: (ctx, a) =>
            {
                if (a.Str("text").Trim().Length == 0) return "'text' is empty";
                if (a.Object("npc") is not { } npc) return "no such object";
                if (!DungeonMaster.DMActions.CanSay(npc, a.Str("text"), Volume(a)) || npc is Creature who && (who.Player != null || ctx.Party.Players.Contains(who)))
                    return "that object cannot be made to speak";
                // The module's own characters keep their own words (the host's choice: scripted NPCs are not taken over).
                return npc is Creature { Conversation.Length: > 0 } ? "this character has its own scripted dialogue" : null;
            },
            Execute: (ctx, a) =>
            {
                var npc = a.Object("npc")!;
                string text = a.Str("text").Trim();
                ctx.World.Speak(npc, text, Volume(a));
                ctx.Note(npc.Area, $"{npc.DisplayName(ctx.World.Resources.Talk)}: {text}");
                return AiDmDone.Ok("said");
            }) { Resident = true },
    ];
}

/// <summary>Directing the module's unscripted characters (request 487's other verbs): gestures, walking, following, attacking, stopping.</summary>
public sealed class NpcActionsCard : IAiDmCapability
{
    public string Name => "npc_actions";
    public string Summary => "Direct non-player characters that have no scripted dialogue: gestures, walking somewhere, following, attacking, stopping.";
    public IReadOnlyList<Type> Covers => [typeof(DungeonMaster.DmActor)];
    public IReadOnlyList<AiDmToolSpec> Tools => Specs;

    /// <summary>NWScript's ANIMATION_* numbers; the second value is how long a looping one is held, in seconds (0 = plays once).</summary>
    static readonly Dictionary<string, (int Animation, float Seconds)> Animations = new()
    {
        ["bow"] = (105, 0), ["greet"] = (107, 0), ["salute"] = (104, 0), ["taunt"] = (108, 0), ["cheer"] = (109, 0), ["read"] = (112, 0), ["drink"] = (113, 0),
        ["laugh"] = (11, 4), ["listen"] = (2, 6), ["look_far"] = (5, 6), ["meditate"] = (3, 12), ["worship"] = (4, 12), ["sit"] = (7, 30), ["tired"] = (14, 8), ["drunk"] = (15, 8),
    };

    static DungeonMaster.DmActor Dm => NarrationCard.Dm;

    /// <summary>The character to direct, or why it may not be: scripted characters stay the module's own (the host's choice).</summary>
    static string? Mine(AiDmContext ctx, AiDmArgs a, out Creature npc)
    {
        npc = (a.Creature("npc"))!;
        if (npc == null) return "no such character";
        if (!DungeonMaster.DMActions.CanCommand(npc) || npc.Player != null || ctx.Party.Players.Contains(npc)) return "that character cannot be directed";
        return npc.Conversation.Length > 0 ? "this character is scripted by the module and is not yours to direct" : null;
    }

    static AiDmParam Npc => new("npc", AiDmType.ObjectId, "The character to direct.");

    public static readonly IReadOnlyList<AiDmToolSpec> Specs =
    [
        new("npc_emote", 2, "Have an NPC make a gesture.",
            [Npc, new AiDmParam("animation", AiDmType.String, "The gesture.") { Choices = Animations.Keys.ToList() }],
            Check: (ctx, a) => Mine(ctx, a, out _),
            Execute: (ctx, a) =>
            {
                Mine(ctx, a, out var npc);
                var (animation, seconds) = Animations[a.Str("animation")];
                if (!DungeonMaster.DMActions.Emote(ctx.World, Dm, npc, animation, seconds)) return AiDmDone.Refuse("the character could not do that");
                ctx.Note(npc.Area, $"{npc.DisplayName(ctx.World.Resources.Talk)} made a gesture: {a.Str("animation")}.");
                return AiDmDone.Ok("done");
            }),
        new("npc_move_to", 2, "Have an NPC walk or run to another object in the area.",
            [Npc, new AiDmParam("to", AiDmType.ObjectId, "Where to go: an object in the same area."), new AiDmParam("run", AiDmType.Boolean, "Run instead of walk.") { Required = false }],
            Check: (ctx, a) => Mine(ctx, a, out var npc) ?? (a.Object("to") is not { } to || to.Area != npc.Area || to == npc ? "'to' is not another object in the same area" : null),
            Execute: (ctx, a) =>
            {
                Mine(ctx, a, out var npc);
                var to = a.Object("to")!;
                if (!DungeonMaster.DMActions.MoveTo(ctx.World, Dm, npc, to.Position, a.Bool("run"))) return AiDmDone.Refuse("the character could not go there");
                ctx.Note(npc.Area, $"{npc.DisplayName(ctx.World.Resources.Talk)} went over to {to.DisplayName(ctx.World.Resources.Talk)}.");
                return AiDmDone.Ok("on the way");
            }),
        new("npc_follow", 2, "Have an NPC follow someone until told to stop.",
            [Npc, new AiDmParam("whom", AiDmType.ObjectId, "Whom to follow.")],
            Check: (ctx, a) => Mine(ctx, a, out var npc) ?? (a.Object("whom") is not { } whom || whom.Area != npc.Area || whom == npc ? "'whom' is not someone else in the same area" : null),
            Execute: (ctx, a) =>
            {
                Mine(ctx, a, out var npc);
                var whom = a.Object("whom")!;
                if (!DungeonMaster.DMActions.Follow(ctx.World, Dm, npc, whom)) return AiDmDone.Refuse("the character could not follow");
                ctx.Note(npc.Area, $"{npc.DisplayName(ctx.World.Resources.Talk)} now follows {whom.DisplayName(ctx.World.Resources.Talk)}.");
                return AiDmDone.Ok("following", "stop following", () => DungeonMaster.DMActions.Stop(ctx.World, Dm, npc) ? null : "the character is gone", [npc.Id]);
            }),
        new("npc_attack", 2, "Have an NPC attack someone. Only when the story has clearly come to blows.",
            [Npc, new AiDmParam("whom", AiDmType.ObjectId, "The victim.")],
            Check: (ctx, a) => Mine(ctx, a, out var npc) ?? (a.Object("whom") is not { } whom || whom.Area != npc.Area || whom == npc ? "'whom' is not someone else in the same area" : null),
            Execute: (ctx, a) =>
            {
                Mine(ctx, a, out var npc);
                var whom = a.Object("whom")!;
                if (!DungeonMaster.DMActions.Attack(ctx.World, Dm, npc, whom)) return AiDmDone.Refuse("the character could not attack that");
                ctx.Note(npc.Area, $"{npc.DisplayName(ctx.World.Resources.Talk)} attacked {whom.DisplayName(ctx.World.Resources.Talk)}.");
                return AiDmDone.Ok("attacking");
            }),
        new("npc_stop", 2, "Have an NPC stop what it is doing (walking, following, attacking).",
            [Npc],
            Check: (ctx, a) => Mine(ctx, a, out _),
            Execute: (ctx, a) =>
            {
                Mine(ctx, a, out var npc);
                return DungeonMaster.DMActions.Stop(ctx.World, Dm, npc) ? AiDmDone.Ok("stopped") : AiDmDone.Refuse("the character could not be stopped");
            }),
    ];
}

/// <summary>
/// Asking a player for a check (request 491). The engine rolls with the character's own bonuses and shows the roll;
/// the result goes back to the model as the second half of the same turn, so it can tell what follows.
/// </summary>
public sealed class ChecksCard(World world) : IAiDmCapability
{
    public string Name => "checks";
    public string Summary => "Ask a player for a skill check, saving throw or ability check; the engine rolls and reports the result.";
    public IReadOnlyList<Type> Covers => [typeof(Rules.ForkChecks)];
    public IReadOnlyList<AiDmToolSpec> Tools => _tools ??= Build();
    IReadOnlyList<AiDmToolSpec>? _tools;

    static readonly string[] Saves = ["fortitude", "reflex", "will"];

    /// <summary>skills.2da labels the model may name, lower case (a row without a label is no skill).</summary>
    List<(int Row, string Label)> Skills()
    {
        var table = world.Resources.TwoDA("skills");
        var list = new List<(int, string)>();
        for (int i = 0; i < table.RowCount; i++)
            if (table.Get(i, "Label") is { Length: > 0 } label && label != "****") list.Add((i, label.ToLowerInvariant()));
        return list;
    }

    /// <summary>What a name means: (kind, id) for <see cref="Rules.ForkChecks"/>, or null.</summary>
    (int Kind, int Id)? Resolve(string what)
    {
        what = what.Trim().ToLowerInvariant().Replace(' ', '_');
        int save = Array.IndexOf(Saves, what);
        if (save >= 0) return (Rules.ForkChecks.Save, save + 1);
        int ability = Array.FindIndex(Rules.ForkChecks.AbilityNames, n => n.Equals(what, StringComparison.OrdinalIgnoreCase));
        if (ability >= 0) return (Rules.ForkChecks.Ability, ability);
        foreach (var (row, label) in Skills())
            if (label.Replace(' ', '_') == what) return (Rules.ForkChecks.Skill, row);
        return null;
    }

    IReadOnlyList<AiDmToolSpec> Build()
    {
        string skills = string.Join(", ", Skills().Select(s => s.Label));
        if (skills.Length > 700) skills = skills[..700];
        string names = "A save (fortitude, reflex, will), an ability (strength, dexterity, constitution, intelligence, wisdom, charisma)" + (skills.Length > 0 ? ", or a skill: " + skills : "") + ".";
        return
        [
            new("ask_check", 1, "Have a player roll a check when the outcome is uncertain and matters. The engine rolls and shows it; you get the result before you go on, so do not describe the outcome in the same turn.",
                [
                    new AiDmParam("player", AiDmType.ObjectId, "Who rolls."), new AiDmParam("what", AiDmType.String, names),
                    new AiDmParam("dc", AiDmType.Integer, "Difficulty: 5 easy, 10 average, 15 tough, 20 hard, 25 very hard, 30 heroic.") { Min = 5, Max = 40 },
                    new AiDmParam("reason", AiDmType.String, "What the roll is for, shown to the player, Simplified Chinese."),
                ],
                Check: (ctx, a) => a.Creature("player") is not { } pc || !ctx.Party.Players.Contains(pc) ? "no such player here"
                    : pc.IsDead ? "that character is dead" : Resolve(a.Str("what")) == null ? $"'{a.Str("what")}' is not a save, an ability or a skill of this game" : null,
                Execute: (ctx, a) =>
                {
                    var pc = a.Creature("player")!;
                    var (kind, id) = Resolve(a.Str("what"))!.Value;
                    if (Rules.ForkChecks.Request(ctx.World, pc, kind, id, a.Int("dc"), a.Str("reason").Trim()) is not { } r) return AiDmDone.Refuse("the check could not be rolled");
                    string line = $"{pc.DisplayName(ctx.World.Resources.Talk)} rolled {a.Str("what").Trim().ToLowerInvariant()} against DC {r.Dc}: "
                        + (r.Immune ? "immune, so it succeeds" : $"{r.Roll} + {r.Bonus} = {r.Total}, {(r.Success ? "success" : "failure")}") + $" ({a.Str("reason").Trim()})";
                    ctx.Note(pc.Area, line);
                    ctx.World.System<AiDmSystem>().GoOn("Check result: " + line + ". Now tell what follows from it.");
                    return AiDmDone.Ok(line);
                }) { Resident = true },
        ];
    }
}

/// <summary>Quests the Dungeon Master writes into the party's journal at run time (request 490). Level 4.</summary>
public sealed class QuestsCard : IAiDmCapability
{
    public string Name => "quests";
    public string Summary => "Write and update quests of your own in the party's journal.";
    public string Guide => "A quest is a promise: write one only for something the party has actually taken on, keep its text to what the characters know, and close it (done or failed) when it is settled. Reuse the same id to update a quest.";
    public IReadOnlyList<Type> Covers => [typeof(Players.JournalService)];
    public IReadOnlyList<AiDmToolSpec> Tools => Specs;

    static readonly string[] States = ["active", "done", "failed"];

    public IEnumerable<string> Scene(World w, AiDmParty party)
    {
        if ((party.About ?? party.Players.FirstOrDefault()) is not { } pc) yield break;
        foreach (var q in w.System<Players.JournalService>().ListDynamic(pc).Where(q => q.State == Players.JournalService.DynamicGoing).TakeLast(3))
            yield return $"Your open quest '{q.Id}': {q.Title}";
    }

    public static readonly IReadOnlyList<AiDmToolSpec> Specs =
    [
        new("quest_update", 4, "Create or update a quest of yours in the party's journal.",
            [
                new AiDmParam("quest", AiDmType.String, "A short id you choose and reuse, e.g. missing_miller.") { Max = 48 },
                new AiDmParam("title", AiDmType.String, "Simplified Chinese.") { Max = 60 }, new AiDmParam("text", AiDmType.String, "What the party knows and must do, Simplified Chinese."),
                new AiDmParam("state", AiDmType.String, "active, done or failed") { Choices = States },
            ],
            Check: (ctx, a) => (ctx.Party.About ?? ctx.Party.Players.FirstOrDefault()) == null ? "no player to give the quest to"
                : a.Str("quest").Trim().Length == 0 || a.Str("title").Trim().Length == 0 ? "'quest' and 'title' must not be empty" : null,
            Execute: (ctx, a) =>
            {
                var pc = (ctx.Party.About ?? ctx.Party.Players.First());
                var journal = ctx.World.System<Players.JournalService>();
                string id = a.Str("quest").Trim();
                var before = journal.Dynamic(pc, id);
                int state = Array.IndexOf(States, a.Str("state"));
                if (journal.SetDynamic(pc, id, a.Str("title"), a.Str("text"), state, NarrationCard.Narrator, party: true) == 0) return AiDmDone.Refuse("the quest could not be written");
                ctx.Note(pc.Area, $"You {(before == null ? "wrote" : "updated")} the quest '{id}' ({a.Str("state")}): {a.Str("title")}");
                return AiDmDone.Ok("written", before == null ? "remove the quest" : "restore the quest as it was", () =>
                {
                    if (pc.IsDestroyed) return "the character is gone";
                    if (before == null) journal.RemoveDynamic(pc, id, party: true);
                    else journal.SetDynamic(pc, id, before.Title, before.Text, before.State, before.Source, party: true);
                    return null;
                }, [pc.Id]);
            }),
    ];
}

/// <summary>
/// The oracle (request 496): what the Dungeon Master should not decide alone, the engine's dice decide. The players
/// see the roll but not the question; the answer goes back for the next half of the turn.
/// </summary>
public sealed class OracleCard(World world) : IAiDmCapability
{
    public string Name => "oracle";
    public string Summary => "Let the dice answer a yes-or-no question about the world that you should not decide yourself.";
    public IReadOnlyList<Type> Covers => [typeof(Rules.Oracle)];
    public IReadOnlyList<AiDmToolSpec> Tools => _tools ??= Build();
    IReadOnlyList<AiDmToolSpec>? _tools;

    IReadOnlyList<AiDmToolSpec> Build()
    {
        var labels = Enumerable.Range(0, world.Oracle.Likelihoods).Select(i => world.Oracle.Label(i)).ToList();
        string scale = string.Join(", ", labels.Select((l, i) => $"{i} {l}"));
        return
        [
            new("ask_oracle", 1, "Ask the dice a yes-or-no question whose answer is not yours to choose: is the door guarded, does the merchant agree, does help arrive. Do not use it for what a character's skill decides (use ask_check). You get the answer before you go on, so do not describe the outcome in the same turn.",
                [
                    new AiDmParam("question", AiDmType.String, "The question, in English, for your own record; the players do not see it."),
                    new AiDmParam("likelihood", AiDmType.Integer, "How likely a yes is, judged honestly from the situation: " + scale + ".") { Min = 0, Max = Math.Max(0, labels.Count - 1) },
                ],
                Check: (ctx, a) => a.Str("question").Trim().Length == 0 ? "'question' is empty" : null,
                Execute: (ctx, a) =>
                {
                    var r = ctx.World.Oracle.Ask(a.Int("likelihood"), ctx.Party.About ?? ctx.Party.Players.FirstOrDefault());
                    string line = $"The oracle on \"{a.Str("question").Trim()}\": {r.English}" + (r.Twist >= 0 ? $", with a twist: {r.TwistWord}" : "");
                    ctx.Note(ctx.Party.Area, line);
                    ctx.World.System<AiDmSystem>().GoOn(line + ". Now tell what follows from it.");
                    return AiDmDone.Ok(line);
                }) { Resident = true },
        ];
    }
}

/// <summary>Bringing creatures into the scene within the party's encounter budget (request 497). Level 3.</summary>
public sealed class EncounterCard(World world) : IAiDmCapability
{
    public const int MaxCreatures = 8, MaxListed = 30;

    public string Name => "encounter";
    public string Summary => "Bring creatures into the area as an encounter, within the party's encounter budget.";
    public string Guide => "Call list_creatures first: it gives the blueprints you may use and the party's budget. Then spawn_encounter with blueprints from that list. The engine works out the encounter level by the 3.5 rules and refuses anything above the limit it tells you. An encounter should have a reason in the story; do not spawn one just to fill a silence.";
    public IReadOnlyList<Type> Covers => [typeof(Rules.ForkEncounterBudget)];
    public IReadOnlyList<AiDmToolSpec> Tools => _tools ??= Build();
    IReadOnlyList<AiDmToolSpec>? _tools;
    List<(string ResRef, float Cr)>? _palette;

    /// <summary>Every creature blueprint with its challenge rating, read once.</summary>
    List<(string ResRef, float Cr)> Palette()
    {
        if (_palette != null) return _palette;
        var list = new List<(string, float)>();
        foreach (var key in world.Resources.All(OpenWinter.Aurora.Resources.ResType.Utc))
        {
            try { if (world.Resources.ReadGff(key.ResRef, key.Type) is { } utc) list.Add((key.ResRef, utc.GetFloat("ChallengeRating"))); }
            catch (Exception) { }   // a damaged blueprint is not on the list
        }
        return _palette = list.OrderBy(p => p.Item2).ThenBy(p => p.Item1, StringComparer.Ordinal).ToList();
    }

    float? Cr(string resref) => Palette().FirstOrDefault(p => p.ResRef == resref.ToLowerInvariant()) is { ResRef: not null } p ? p.Cr : null;

    /// <summary>
    /// The highest encounter level the DM may bring in by itself. The book has a party of four meet up to four levels above its own, as rare
    /// "very difficult" fights; a storyteller that cannot be argued with stays at "challenging" (the party's level) plus one, and lower for a
    /// smaller company, counting the players' companions (the book gives no numbers for party size, only that fewer means easier).
    /// </summary>
    public static int Limit(World w, AiDmParty party, Rules.EncounterBudget b)
    {
        var ids = party.Players.Select(p => p.Id).ToHashSet();
        int company = party.Players.Count + (party.Area?.ObjectsOf<Creature>().Count(c => !c.IsDead && ids.Contains(c.Master)) ?? 0);
        // What the table agreed in session zero moves the limit by one either way, never past the book's "hard".
        int asked = w.System<AiDmSystem>().Campaign.Pact.Difficulty switch { "easy" => -1, "hard" => 1, _ => 0 };
        return Math.Max(1, Math.Min(b.Hard, b.Fair + (company >= 4 ? 1 : company >= 2 ? 0 : -1) + asked));
    }

    static string Budget(World w, AiDmParty party, Rules.EncounterBudget b) =>
        $"party of {b.PartySize} at average level {b.AverageLevel}: encounter level {b.Fair} is a fair challenge, and {Limit(w, party, b)} is the most you may bring in";

    IReadOnlyList<AiDmToolSpec> Build() =>
    [
        new("list_creatures", 3, "List creature blueprints you may spawn, with their challenge ratings, and the party's encounter budget.",
            [
                new AiDmParam("max_cr", AiDmType.Integer, "Highest challenge rating to list.") { Min = 0, Max = 60 },
                new AiDmParam("contains", AiDmType.String, "Only blueprints whose name contains this, e.g. goblin, wolf, skel.") { Required = false, Max = 16 },
            ],
            Check: (ctx, a) => ctx.Party.Players.Count == 0 ? "there is no party here" : null,
            Execute: (ctx, a) =>
            {
                string part = a.Str("contains").Trim().ToLowerInvariant();
                int max = a.Int("max_cr");
                var found = Palette().Where(p => p.Cr <= max && (part.Length == 0 || p.ResRef.Contains(part))).ToList();
                // The strongest that fit are the useful ones; a long list is cut from the weak end.
                var shown = found.Skip(Math.Max(0, found.Count - MaxListed)).ToList();
                string line = "Encounter budget: " + Budget(ctx.World, ctx.Party, Rules.ForkEncounterBudget.Budget(ctx.World, ctx.Party.Players)) + ". Blueprints (challenge rating): "
                    + (shown.Count == 0 ? "none match" : string.Join(", ", shown.Select(p => $"{p.ResRef} ({p.Cr:0.##})"))) + (found.Count > shown.Count ? $"; {found.Count - shown.Count} weaker ones not shown" : "");
                ctx.World.System<AiDmSystem>().GoOn(line);
                return AiDmDone.Ok(line);
            }),
        new("spawn_encounter", 3, "Bring creatures into the area near an object. Use blueprints from list_creatures; the engine refuses an encounter above the party's limit.",
            [
                new AiDmParam("blueprints", AiDmType.StringArray, $"One blueprint per creature (repeat one for several of a kind), at most {MaxCreatures}.") { Max = MaxCreatures },
                new AiDmParam("near", AiDmType.ObjectId, "Where they appear: an object in the party's area."),
            ],
            Check: (ctx, a) =>
            {
                var wanted = a.Strings("blueprints");
                if (wanted.Count == 0) return "'blueprints' is empty";
                if (ctx.Party.Area == null || a.Object("near") is not { } near || near.Area != ctx.Party.Area) return "'near' is not an object in the party's area";
                if (wanted.FirstOrDefault(b => Cr(b) == null) is { } unknown) return $"'{unknown}' is not a creature blueprint; use list_creatures";
                var budget = Rules.ForkEncounterBudget.Budget(ctx.World, ctx.Party.Players);
                int level = Rules.ForkEncounterBudget.EncounterLevel(ctx.World, wanted.Select(b => Cr(b)!.Value));
                return level <= Limit(ctx.World, ctx.Party, budget) ? null : $"that is encounter level {level}, over the limit ({Budget(ctx.World, ctx.Party, budget)}); use fewer or weaker creatures";
            },
            Execute: (ctx, a) =>
            {
                var near = a.Object("near")!;
                var area = near.Area!;
                var made = new List<Creature>();
                var wanted = a.Strings("blueprints");
                for (int i = 0; i < wanted.Count; i++)
                {
                    // A ring four metres out, so they do not stand on the party or on each other.
                    double angle = Math.PI * 2 * i / wanted.Count;
                    var pos = near.Position + new System.Numerics.Vector3((float)Math.Cos(angle) * 4f, (float)Math.Sin(angle) * 4f, 0);
                    if (DungeonMaster.DMCreator.Spawn(ctx.World, NarrationCard.Dm, "creature", wanted[i].ToLowerInvariant(), area, pos, 0) is Creature c) made.Add(c);
                }
                if (made.Count == 0) return AiDmDone.Refuse("nothing could be brought in there");
                string names = string.Join(", ", made.Select(c => $"#{c.Id:x} {c.DisplayName(ctx.World.Resources.Talk)}"));
                ctx.Note(area, "You brought in: " + names);
                return AiDmDone.Ok("spawned " + names, "remove the creatures that are still unharmed", () =>
                {
                    var left = made.Where(c => !c.IsDestroyed && !c.IsDead && c.CurrentHitPoints >= c.MaxHitPoints).ToList();
                    if (left.Count == 0) return "none of them is left unharmed";
                    foreach (var c in left) ctx.World.Destroy(c);
                    return null;
                }, made.Select(c => c.Id).ToList());
            }),
    ];
}

/// <summary>
/// Story awards on the Dungeon Master's own authority, held to the 3.5 pace (request 497's treasure table): experience
/// and gold each have a cap per award and a cap per character level. Level 4. The engine's own kill experience and
/// the module's treasure are not counted here.
/// </summary>
public sealed class RewardsCard : IAiDmCapability
{
    public string Name => "rewards";
    public string Summary => "Give story awards of experience or gold, within caps the engine enforces.";
    public string Guide => "Award experience for what the party achieved without a fight (a problem solved, a goal reached); fights already give their own. Give gold only as payment or treasure the story has earned. Each award and the total per character level are capped; a refusal tells you the most you may still give.";
    public IReadOnlyList<Type> Covers => [typeof(RewardsCard)];
    public IReadOnlyList<AiDmToolSpec> Tools => Specs;

    /// <summary>A fair encounter's share for one of four characters is 75 × level experience; that is the most one award gives.</summary>
    public static int XpPerAward(int level) => 75 * Math.Max(1, level);
    /// <summary>Story awards add up to at most half of what the level takes.</summary>
    public static int XpPerLevel(World w, int level) => Math.Max(0, Rules.CreatureRules.XPForLevel(w, level + 1) - Rules.CreatureRules.XPForLevel(w, level)) / 2;
    /// <summary>One character's share of the treasure of one encounter of their level (DMG table 3-3, a party of four): the most one gift gives.</summary>
    public static int GoldPerAward(World w, int level) => Rules.ForkEncounterBudget.TreasureCap(w, Math.Max(1, level)) / 4;
    /// <summary>Gifts add up to at most three such shares per level; a level is about thirteen encounters, so the rest stays the module's and the fights'.</summary>
    public static int GoldPerLevel(World w, int level) => GoldPerAward(w, level) * 3;

    static string Key(World w, Creature pc, string what) => $"{pc.DisplayName(w.Resources.Talk)}|{what}|{pc.TotalLevel}";
    static int Given(World w, Creature pc, string what) => w.System<AiDmSystem>().Given.GetValueOrDefault(Key(w, pc, what));
    static void Add(World w, Creature pc, string what, int amount)
    {
        var given = w.System<AiDmSystem>().Given;
        given[Key(w, pc, what)] = Math.Max(0, given.GetValueOrDefault(Key(w, pc, what)) + amount);
    }

    /// <summary>The most this character may still get, or 0.</summary>
    static int Room(World w, Creature pc, string what) => what == "xp"
        ? Math.Min(XpPerAward(pc.TotalLevel), XpPerLevel(w, pc.TotalLevel) - Given(w, pc, "xp"))
        : Math.Min(GoldPerAward(w, pc.TotalLevel), GoldPerLevel(w, pc.TotalLevel) - Given(w, pc, "gold"));

    public static readonly IReadOnlyList<AiDmToolSpec> Specs =
    [
        new("give_xp", 4, "Award story experience to every player character in the party.",
            [new AiDmParam("amount", AiDmType.Integer, "Experience per character.") { Min = 1, Max = 100000 }, new AiDmParam("reason", AiDmType.String, "What it is for, shown to the players, Simplified Chinese.")],
            Check: (ctx, a) =>
            {
                if (ctx.Party.Players.Count == 0) return "there is no party here";
                int room = ctx.Party.Players.Min(pc => Room(ctx.World, pc, "xp"));
                return a.Int("amount") <= room ? null : room <= 0 ? "the party has had all the story experience this level allows" : $"too much: at most {room} per character now";
            },
            Execute: (ctx, a) =>
            {
                int amount = a.Int("amount");
                var got = ctx.Party.Players.Where(pc => DungeonMaster.DMActions.GiveXP(ctx.World, NarrationCard.Dm, pc, amount)).ToList();
                if (got.Count == 0) return AiDmDone.Refuse("the experience could not be given");
                foreach (var pc in got)
                {
                    Add(ctx.World, pc, "xp", amount);
                    ctx.World.Output?.SendMessage(pc, $"【{NarrationCard.Narrator}】获得 {amount} 点经验：{a.Str("reason").Trim()}");
                }
                ctx.Note(ctx.Party.Area, $"You awarded {amount} experience each: {a.Str("reason").Trim()}");
                return AiDmDone.Ok("awarded", $"take back {amount} experience each", () =>
                {
                    foreach (var pc in got.Where(pc => !pc.IsDestroyed))
                    {
                        DungeonMaster.DMActions.GiveXP(ctx.World, NarrationCard.Dm, pc, -Math.Min(amount, pc.Experience));
                        Add(ctx.World, pc, "xp", -amount);
                    }
                    return null;
                }, got.Select(pc => pc.Id).ToList());
            }),
        new("give_gold", 4, "Give gold to one player character, as payment or treasure the story has earned.",
            [new AiDmParam("player", AiDmType.ObjectId, "Who gets it."), new AiDmParam("amount", AiDmType.Integer, "Gold pieces.") { Min = 1, Max = 10000000 },
             new AiDmParam("reason", AiDmType.String, "What it is for, shown to the player, Simplified Chinese.")],
            Check: (ctx, a) =>
            {
                if (a.Creature("player") is not { } pc || !ctx.Party.Players.Contains(pc)) return "no such player here";
                int room = Room(ctx.World, pc, "gold");
                return a.Int("amount") <= room ? null : room <= 0 ? "that character has had all the gold from you this level allows" : $"too much: at most {room} gold now";
            },
            Execute: (ctx, a) =>
            {
                var pc = a.Creature("player")!;
                int amount = a.Int("amount");
                if (!DungeonMaster.DMActions.GiveGold(ctx.World, NarrationCard.Dm, pc, amount)) return AiDmDone.Refuse("the gold could not be given");
                Add(ctx.World, pc, "gold", amount);
                ctx.World.Output?.SendMessage(pc, $"【{NarrationCard.Narrator}】获得 {amount} 金币：{a.Str("reason").Trim()}");
                ctx.Note(pc.Area, $"You gave {pc.DisplayName(ctx.World.Resources.Talk)} {amount} gold: {a.Str("reason").Trim()}");
                return AiDmDone.Ok("given", $"take back up to {amount} gold", () =>
                {
                    if (pc.IsDestroyed) return "the character is gone";
                    int back = Math.Min(amount, pc.Gold);
                    if (back > 0) DungeonMaster.DMActions.GiveGold(ctx.World, NarrationCard.Dm, pc, -back);
                    Add(ctx.World, pc, "gold", -amount);
                    return back < amount ? $"only {back} gold was left to take back" : null;
                }, [pc.Id]);
            }),
    ];
}

/// <summary>The Dungeon Master's campaign notes (<see cref="AiDmCampaign"/>): what it must remember past the few lines a call carries.</summary>
public sealed class NotesCard : IAiDmCapability
{
    public const string SummaryTool = "write_summary";

    public string Name => "notes";
    public string Summary => "Your campaign notes, kept with the saved game: facts, people, threads, background clocks and session summaries.";
    public string Guide => "Notes are for you; the players never read them, so write them in English and keep each to a sentence or two. Record a fact the moment you establish it (a name, who rules, what is where) so you never contradict it. A clock is something that happens in the world after some game hours whether or not the party acts; you are told when it runs out.";
    public IReadOnlyList<Type> Covers => [typeof(AiDmCampaign)];
    public IReadOnlyList<AiDmToolSpec> Tools => Specs;

    static AiDmCampaign Campaign(AiDmContext ctx) => ctx.World.System<AiDmSystem>().Campaign;

    public static readonly IReadOnlyList<AiDmToolSpec> Specs =
    [
        new("remember", 1, "Write a note for yourself so you stay consistent later: a fact you established, what a person wants and how they stand with the party, or a story thread you opened or closed. Players do not see notes.",
            [
                new AiDmParam("kind", AiDmType.String, "fact, person, thread (open or update one) or thread_closed.") { Choices = ["fact", "person", "thread", "thread_closed"] },
                new AiDmParam("key", AiDmType.String, "The person's name, or a short id for the thread; leave out for a fact.") { Required = false, Max = 48 },
                new AiDmParam("text", AiDmType.String, "The note, in English, a sentence or two.") { Max = AiDmCampaign.MaxText },
            ],
            Check: (ctx, a) => a.Str("kind") != "fact" && a.Str("key").Trim().Length == 0 ? "'key' is needed for a person or a thread"
                : a.Str("text").Trim().Length == 0 && a.Str("kind") != "thread_closed" ? "'text' is empty" : null,
            Execute: (ctx, a) =>
            {
                var c = Campaign(ctx);
                switch (a.Str("kind"))
                {
                    case "fact": c.Fact(a.Str("text")); break;
                    case "person": c.SetPerson(a.Str("key"), a.Str("text")); break;
                    default: c.SetThread(a.Str("key"), a.Str("text"), a.Str("kind") == "thread"); break;
                }
                return AiDmDone.Ok("noted");
            }) { Resident = true },
        new("set_clock", 1, "Start or move a background clock: something that will happen in the world after some game hours.",
            [
                new AiDmParam("id", AiDmType.String, "A short id you reuse to move the clock.") { Max = 48 },
                new AiDmParam("text", AiDmType.String, "What happens when it runs out, in English.") { Max = AiDmCampaign.MaxText },
                new AiDmParam("hours", AiDmType.Integer, "Game hours from now.") { Min = 1, Max = 24 * 365 },
            ],
            Check: (ctx, a) => a.Str("id").Trim().Length == 0 || a.Str("text").Trim().Length == 0 ? "'id' and 'text' must not be empty" : null,
            Execute: (ctx, a) => Campaign(ctx).SetClock(a.Str("id"), a.Str("text"), ctx.World.Events.GameHours + a.Int("hours"))
                ? AiDmDone.Ok("the clock is running") : AiDmDone.Refuse("too many clocks are running; let one run out first")),
        new(SummaryTool, 1, "Write the summary of what has happened since the last one. A returning player reads it as the recap.",
            [new AiDmParam("text", AiDmType.String, "Three to five sentences in Simplified Chinese, what the party did and what is unresolved; no rules talk.") { Max = 1200 }],
            Check: (ctx, a) => a.Str("text").Trim().Length == 0 ? "'text' is empty" : null,
            Execute: (ctx, a) => { Campaign(ctx).Summary(a.Str("text")); return AiDmDone.Ok("written"); }),
    ];
}

/// <summary>Session zero: what the player wants from the game and what must stay out of it (<see cref="AiDmCampaign.Agreement"/>).</summary>
public sealed class TableCard : IAiDmCapability
{
    public string Name => "table";
    public string Summary => "The table's agreement from session zero: play style, tone, difficulty, the character's background and the player's limits.";
    public string Guide => "Record what the player tells you about the game they want with set_agreement, and again whenever they change their mind in play (\"no more spiders\" is a limit: add it to avoid). Their limits are absolute; never argue with one.";
    public IReadOnlyList<Type> Covers => [typeof(AiDmCampaign.Agreement)];
    public IReadOnlyList<AiDmToolSpec> Tools => Specs;

    /// <summary>easy, normal or hard from what a model wrote, which may be the player's own word for it; null when it is none of them.</summary>
    public static string? Difficulty(string word) => word.Trim().ToLowerInvariant() switch
    {
        "easy" or "轻松" or "简单" or "容易" or "輕鬆" or "簡單" => "easy",
        "normal" or "普通" or "正常" or "一般" or "标准" or "medium" => "normal",
        "hard" or "困难" or "难" or "困難" or "難" or "高难度" => "hard",
        _ => null,
    };

    public static readonly IReadOnlyList<AiDmToolSpec> Specs =
    [
        new("set_agreement", 1, "Record what the player wants from this game. Give only the fields they spoke about; the rest stay as they are.",
            [
                new AiDmParam("style", AiDmType.String, "What they want most of: exploration, combat, story, puzzles, in their proportions. English.") { Required = false, Max = AiDmCampaign.MaxText },
                new AiDmParam("tone", AiDmType.String, "Heroic, dark, light-hearted and so on. English.") { Required = false, Max = 120 },
                new AiDmParam("difficulty", AiDmType.String, "easy, normal or hard.") { Required = false, Max = 24 },
                new AiDmParam("background", AiDmType.String, "Their character in two or three sentences: where from, who matters to them, what they want. English.") { Required = false, Max = AiDmCampaign.MaxText },
                new AiDmParam("avoid", AiDmType.StringArray, "Things they do not want in the game, each a few words. Added to the list.") { Required = false },
            ],
            Check: (ctx, a) => !a.Has("style") && !a.Has("tone") && !a.Has("difficulty") && !a.Has("background") && !a.Has("avoid") ? "give at least one field" : null,
            Execute: (ctx, a) =>
            {
                var p = ctx.World.System<AiDmSystem>().Campaign.Pact;
                if (a.Has("style")) p.Style = a.Str("style").Trim();
                if (a.Has("tone")) p.Tone = a.Str("tone").Trim();
                // A word that is none of the three changes nothing: refusing the call over it would lose the player's limits with it.
                if (a.Has("difficulty") && Difficulty(a.Str("difficulty")) is { } d) p.Difficulty = d;
                if (a.Has("background")) p.Background = a.Str("background").Trim();
                foreach (string no in a.Strings("avoid").Select(x => x.Trim()).Where(x => x.Length > 0))
                    if (p.Avoid.Count < AiDmCampaign.MaxAvoid && !p.Avoid.Contains(no, StringComparer.OrdinalIgnoreCase)) p.Avoid.Add(no.Length > 80 ? no[..80] : no);
                return AiDmDone.Ok("recorded");
            }) { Resident = true },
    ];
}

/// <summary>The party's AI companions (henchmen): the DM gives each a persona and lets them speak at the moments that matter. It does not fight for them.</summary>
public sealed class CompanionsCard : IAiDmCapability
{
    public string Name => "companions";
    public string Summary => "The party's companions: give each a persona and let them speak up, agree, object or remember.";
    public string Guide => "A companion is a person, not a tool. Let one speak when the moment calls for it (a decision they would care about, after a fight, something of their past) and not on every line; one sentence or two. They fight on their own: never narrate their turns. Give a companion without a persona one with set_persona before they first speak, and note with remember how they come to stand with the player.";
    public IReadOnlyList<Type> Covers => [typeof(OpenWinter.Game.Society.AssociateService)];
    public IReadOnlyList<AiDmToolSpec> Tools => Specs;

    /// <summary>The companions of these players who are with them: henchmen, alive, in the same area.</summary>
    public static IEnumerable<Creature> With(AiDmParty party)
    {
        var ids = party.Players.Select(p => p.Id).ToHashSet();
        return party.Area?.ObjectsOf<Creature>().Where(c => !c.IsDead && c.AssociateType == OpenWinter.Game.Society.AssociateService.Henchman && ids.Contains(c.Master)) ?? [];
    }

    static Creature? Companion(AiDmContext ctx, AiDmArgs a) => a.Creature("companion") is { } c && With(ctx.Party).Contains(c) ? c : null;

    public IEnumerable<string> Scene(World w, AiDmParty party)
    {
        var known = w.System<AiDmSystem>().Campaign.Companions;
        foreach (var c in With(party))
        {
            string name = c.DisplayName(w.Resources.Talk);
            yield return known.TryGetValue(name, out string? persona)
                ? $"{name} (#{c.Id:x}) travels with the party. {persona}"
                : $"{name} (#{c.Id:x}) travels with the party and has no persona yet.";
        }
    }

    public static readonly IReadOnlyList<AiDmToolSpec> Specs =
    [
        new("companion_say", 2, "Have one of the party's companions say a line aloud in character.",
            [
                new AiDmParam("companion", AiDmType.ObjectId, "The companion."),
                new AiDmParam("text", AiDmType.String, "Their words, Simplified Chinese, in their own voice."),
            ],
            Check: (ctx, a) => a.Str("text").Trim().Length == 0 ? "'text' is empty"
                : Companion(ctx, a) is not { } c ? "that is not one of the party's companions here"
                : !DungeonMaster.DMActions.CanSay(c, a.Str("text"), 0) ? "they cannot speak right now" : null,
            Execute: (ctx, a) =>
            {
                var c = Companion(ctx, a)!;
                string text = a.Str("text").Trim();
                ctx.World.Speak(c, text, 0);
                ctx.Note(c.Area, $"{c.DisplayName(ctx.World.Resources.Talk)}: {text}");
                return AiDmDone.Ok("said", touches: [c.Id]);
            }) { Resident = true },
        new("set_persona", 2, "Write or replace a companion's persona: who they are, how they talk, what they want, what they will not do. Kept with the saved game.",
            [
                new AiDmParam("companion", AiDmType.ObjectId, "The companion."),
                new AiDmParam("persona", AiDmType.String, "Two or three sentences in English.") { Max = AiDmCampaign.MaxText },
            ],
            Check: (ctx, a) => a.Str("persona").Trim().Length == 0 ? "'persona' is empty" : Companion(ctx, a) == null ? "that is not one of the party's companions here" : null,
            Execute: (ctx, a) =>
            {
                ctx.World.System<AiDmSystem>().Campaign.SetCompanion(Companion(ctx, a)!.DisplayName(ctx.World.Resources.Talk), a.Str("persona"));
                return AiDmDone.Ok("written");
            }) { Resident = true },
    ];
}
