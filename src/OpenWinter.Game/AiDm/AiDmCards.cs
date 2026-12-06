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

    public string Name => "narration";
    public string Summary => "The Dungeon Master's own voice: narration to the area, a private word to one player, and opening other capabilities.";
    public IReadOnlyList<Type> Covers => [typeof(AiDmSystem)];
    public IReadOnlyList<AiDmToolSpec> Tools => Specs;

    public static readonly IReadOnlyList<AiDmToolSpec> Specs =
    [
        new("narrate", 1, "Describe the scene or what happens, to every player in the area. Use for scene-setting and consequences, not for an NPC's words.",
            [new AiDmParam("text", AiDmType.String, "Narration in Simplified Chinese.")],
            Check: (ctx, a) => ctx.World.Output == null ? "the world has no output" : a.Str("text").Trim().Length == 0 ? "'text' is empty"
                : ctx.Party.Players.Count == 0 ? "no player to narrate to" : null,
            Execute: (ctx, a) =>
            {
                string text = a.Str("text").Trim();
                foreach (var pc in ctx.Party.Players) ctx.World.Output!.SendMessage(pc, $"【{Narrator}】{text}");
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
                ctx.World.Output!.SendMessage(pc, $"【{Narrator}·私语】{text}");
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
    public IReadOnlyList<Type> Covers => [typeof(DungeonMaster.DMActions)];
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

    static readonly DungeonMaster.DmActor Dm = new(NarrationCard.Narrator);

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
