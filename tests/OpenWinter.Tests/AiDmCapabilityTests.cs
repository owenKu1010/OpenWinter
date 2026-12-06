using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Capabilities;
using OpenWinter.Game.Objects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Requests 493 and 499: the AI dungeon master's capability cards and the collector that gathers them. No game data needed.</summary>
public sealed class AiDmCapabilityTests
{
    static World NewWorld() => new(new ResMan(new GamePaths("", "")));

    static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
    static AiDmCall Call(string name, string args) => new(name, Json(args));

    /// <summary>A card with a few tools; what they did is written to <see cref="Log"/>.</summary>
    sealed class TestCard : IAiDmCapability
    {
        public readonly List<string> Log = new();
        public string Name { get; init; } = "test_card";
        public string Summary => "A card for tests.";
        public string Guide { get; init; } = "";
        public IReadOnlyList<Type> Covers => [typeof(TestCard)];
        public List<string> SceneLines = new();
        public IReadOnlyList<AiDmToolSpec> ToolList { get; set; } = [];
        public IReadOnlyList<AiDmToolSpec> Tools => ToolList;
        public IReadOnlyList<AiDmEventSpec> Events { get; init; } = [new AiDmEventSpec("something_happened", "Something happened.")];
        public IEnumerable<string> Scene(World w, AiDmParty party) => SceneLines;
    }

    static AiDmToolSpec Tool(string name, Func<AiDmContext, AiDmArgs, AiDmDone> execute, int level = 1, Func<AiDmContext, AiDmArgs, string?>? check = null,
        params AiDmParam[] ps) => new(name, level, "Does " + name + ".", ps, check ?? ((_, _) => null), execute);

    static AiDmContext Context(World w, int maxText = 1000) => new() { World = w, Party = new AiDmParty([], null, null), Reason = "test", LevelOn = _ => true, MaxText = maxText };

    static AiDmCapabilities Collect(World w, params IAiDmCapability[] cards) => new(w, cards);

    // ---- parameter checks, done once by the collector --------------------------------------------------------

    static readonly AiDmParam[] AllKinds =
    [
        new("text", AiDmType.String, "Words.") { Max = 10 },
        new("dc", AiDmType.Integer, "A DC.") { Min = 5, Max = 40 },
        new("kind", AiDmType.String, "A kind.") { Choices = ["skill", "save"], Required = false },
        new("who", AiDmType.ObjectId, "Someone.") { Required = false },
        new("flag", AiDmType.Boolean, "A flag.") { Required = false },
        new("names", AiDmType.StringArray, "Names.") { Required = false, Max = 3 },
    ];

    static AiDmCapabilities WithAllKinds(out World w)
    {
        w = NewWorld();
        var card = new TestCard { ToolList = [Tool("all_kinds", (_, _) => AiDmDone.Ok("done"), 2, null, AllKinds)] };
        return Collect(w, card);
    }

    [Fact]
    public void AWellFormedCallPassesAndEveryKindOfMistakeIsNamed()
    {
        var caps = WithAllKinds(out _);
        bool On(int level) => true;
        Assert.Null(caps.Validate(Call("all_kinds", """{"text":"hi","dc":15,"kind":"save","who":"#1a2b","flag":true,"names":["a","b"]}"""), On, 1000));
        Assert.Contains("unknown tool", caps.Validate(Call("nope", "{}"), On, 1000));
        Assert.Contains("missing 'dc'", caps.Validate(Call("all_kinds", """{"text":"hi"}"""), On, 1000));
        Assert.Contains("not an object", caps.Validate(new("all_kinds", Json("[1]")), On, 1000));
        Assert.Contains("unknown argument 'extra'", caps.Validate(Call("all_kinds", """{"text":"hi","dc":15,"extra":1}"""), On, 1000));
        Assert.Contains("'dc' is not integer", caps.Validate(Call("all_kinds", """{"text":"hi","dc":"15"}"""), On, 1000));
        Assert.Contains("'dc' is not integer", caps.Validate(Call("all_kinds", """{"text":"hi","dc":1.5}"""), On, 1000));
        Assert.Contains("'dc' must be 5 to 40", caps.Validate(Call("all_kinds", """{"text":"hi","dc":41}"""), On, 1000));
        Assert.Contains("'dc' must be 5 to 40", caps.Validate(Call("all_kinds", """{"text":"hi","dc":4}"""), On, 1000));
        Assert.Contains("'kind' must be one of: skill, save", caps.Validate(Call("all_kinds", """{"text":"hi","dc":15,"kind":"x"}"""), On, 1000));
        Assert.Contains("'flag' is not boolean", caps.Validate(Call("all_kinds", """{"text":"hi","dc":15,"flag":"yes"}"""), On, 1000));
        Assert.Contains("'names' is not a list of strings", caps.Validate(Call("all_kinds", """{"text":"hi","dc":15,"names":[1]}"""), On, 1000));
        Assert.Contains("'names' has more than 3", caps.Validate(Call("all_kinds", """{"text":"hi","dc":15,"names":["a","b","c","d"]}"""), On, 1000));
        Assert.Contains("'who' is not an object id", caps.Validate(Call("all_kinds", """{"text":"hi","dc":15,"who":"the king"}"""), On, 1000));
        Assert.Contains("'text' is empty", caps.Validate(Call("all_kinds", """{"text":"  ","dc":15}"""), On, 1000));
    }

    [Fact]
    public void TextIsClippedByTheToolsOwnLimitAndByTheHostsLimit()
    {
        var caps = WithAllKinds(out _);
        Assert.Contains("'text' is longer than 10", caps.Validate(Call("all_kinds", """{"text":"01234567890","dc":15}"""), _ => true, 1000));
        Assert.Contains("'text' is longer than 5", caps.Validate(Call("all_kinds", """{"text":"012345","dc":15}"""), _ => true, 5));
        Assert.Null(caps.Validate(Call("all_kinds", """{"text":"01234","dc":15}"""), _ => true, 5));
    }

    [Fact]
    public void AToolOfALevelTheHostHasTurnedOffIsRefused()
    {
        var caps = WithAllKinds(out _);
        var call = Call("all_kinds", """{"text":"hi","dc":15}""");
        Assert.Contains("permission level 2 is off", caps.Validate(call, level => level != 2, 1000));
        Assert.Null(caps.Validate(call, level => level == 2, 1000));
    }

    [Fact]
    public void ObjectIdsAreReadWithOrWithoutTheHash()
    {
        var w = NewWorld();
        var area = new Area { ResRef = "cap_area" };
        w.Register(area); w.Areas.Add(area);
        var npc = new Creature { Tag = "npc" };
        w.Register(npc);
        string hex = npc.Id.ToString("x");
        var args = new AiDmArgs(w, Json($$"""{"a":"#{{hex}}","b":"{{hex}}","c":"ffffffff","d":"zz"}"""));
        Assert.Same(npc, args.Object("a"));
        Assert.Same(npc, args.Creature("b"));
        Assert.Null(args.Object("c"));        // well formed, but nothing has that id
        Assert.Null(args.Object("d"));
        Assert.Null(args.Object("missing"));
    }

    [Fact]
    public void ParametersBecomeAJsonSchemaForTheProvider()
    {
        var caps = WithAllKinds(out _);
        var spec = caps.Tool("all_kinds")!.Value.Tool;
        var props = AiDmCapabilities.Properties(spec);
        Assert.Equal(["text", "dc", "kind", "who", "flag", "names"], props.Keys);
        Assert.Equal("integer", props["dc"].GetProperty("type").GetString());
        Assert.Equal(5, props["dc"].GetProperty("minimum").GetInt32());
        Assert.Equal(["skill", "save"], props["kind"].GetProperty("enum").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("array", props["names"].GetProperty("type").GetString());
        Assert.Equal(["text", "dc"], AiDmCapabilities.Required(spec));
    }

    // ---- check, then execute --------------------------------------------------------------------------------

    [Fact]
    public void ACheckThatRefusesStopsTheToolFromRunning()
    {
        var w = NewWorld();
        int ran = 0;
        var card = new TestCard { ToolList = [Tool("careful", (_, _) => { ran++; return AiDmDone.Ok(); }, 1, (_, _) => "that target is a player")] };
        var caps = Collect(w, card);
        var ctx = Context(w);
        Assert.Equal("that target is a player", caps.Preview(ctx, Call("careful", "{}")));
        var done = caps.Run(ctx, Call("careful", "{}"));
        Assert.Equal("that target is a player", done.Error);
        Assert.Equal(0, ran);
    }

    [Fact]
    public void APreviewRunsTheChecksAndNeverTheTool()
    {
        var w = NewWorld();
        int ran = 0;
        var caps = Collect(w, new TestCard { ToolList = [Tool("t", (_, _) => { ran++; return AiDmDone.Ok(); })] });
        Assert.Null(caps.Preview(Context(w), Call("t", "{}")));
        Assert.Contains("unknown tool", caps.Preview(Context(w), Call("zzz", "{}")));
        Assert.Equal(0, ran);
    }

    [Fact]
    public void RunValidatesFirstSoABadCallNeverReachesTheCardsCode()
    {
        var w = NewWorld();
        int checks = 0;
        var caps = Collect(w, new TestCard { ToolList = [Tool("t", (_, _) => AiDmDone.Ok(), 1, (_, _) => { checks++; return null; }, new AiDmParam("n", AiDmType.Integer, "N."))] });
        Assert.Contains("missing 'n'", caps.Run(Context(w), Call("t", "{}")).Error);
        Assert.Equal(0, checks);
        Assert.Null(caps.Run(Context(w), Call("t", """{"n":1}""")).Error);
        Assert.Equal(1, checks);
    }

    [Fact]
    public void AToolThatThrowsIsRefusedAndTheNextCallStillWorks()
    {
        var w = NewWorld();
        var caps = Collect(w, new TestCard { ToolList = [Tool("boom", (_, _) => throw new InvalidOperationException("no")), Tool("fine", (_, _) => AiDmDone.Ok("fine"))] });
        var saved = Console.Error;
        Console.SetError(TextWriter.Null);
        try { Assert.Equal("tool failed", caps.Run(Context(w), Call("boom", "{}")).Error); }
        finally { Console.SetError(saved); }
        Assert.Equal("fine", caps.Run(Context(w), Call("fine", "{}")).Result);
    }

    // ---- what the model is shown ----------------------------------------------------------------------------

    [Fact]
    public void TheCatalogListsTheNonResidentCardsAndAResidentCardIsNotListed()
    {
        var w = NewWorld();
        var resident = new TestCard { Name = "narration", ToolList = [Tool("narrate", (_, _) => AiDmDone.Ok()) with { Resident = true }] };
        var other = new TestCard { Name = "planes", ToolList = [Tool("open_gate", (_, _) => AiDmDone.Ok(), 3)] };
        var info = new TestCard { Name = "age" };
        var caps = Collect(w, resident, other, info);
        Assert.Equal(["age — A card for tests.", "planes — A card for tests. *"], caps.Catalog());
        Assert.Equal(["narrate"], caps.ResidentTools(_ => true).Select(t => t.Name));
    }

    [Fact]
    public void ACardWithSceneFactsOpensItsToolsWithoutBeingAskedAndAnAskedForCardOpensToo()
    {
        var w = NewWorld();
        var planes = new TestCard { Name = "planes", ToolList = [Tool("open_gate", (_, _) => AiDmDone.Ok(), 3)] };
        var age = new TestCard { Name = "age", ToolList = [Tool("age_creature", (_, _) => AiDmDone.Ok(), 3)] };
        var caps = Collect(w, planes, age);
        var party = new AiDmParty([], null, null);
        Assert.Empty(caps.OpenCards(w, party, []));
        planes.SceneLines.Add("The party is on the Astral Plane.");
        Assert.Equal(["planes"], caps.OpenCards(w, party, []).Select(c => c.Name));
        Assert.Equal(["age", "planes"], caps.OpenCards(w, party, ["age"]).Select(c => c.Name));
        Assert.Equal(["age_creature", "open_gate"], caps.ToolsFor(w, party, ["age"], _ => true).Select(t => t.Name).OrderBy(n => n));
        Assert.Empty(caps.ToolsFor(w, party, ["age"], level => level < 3));   // level 3 is off
    }

    [Fact]
    public void SceneFactsAreClippedAndACardThatThrowsIsSkipped()
    {
        var w = NewWorld();
        var long1 = new TestCard { Name = "talky", SceneLines = ["1", "2", "3", "4", new string('x', 500)] };
        var bad = new ThrowingScene();
        var caps = Collect(w, long1, bad);
        var saved = Console.Error;
        Console.SetError(TextWriter.Null);
        List<(string Card, IReadOnlyList<string> Lines)> facts;
        try { facts = caps.SceneFacts(w, new AiDmParty([], null, null)).ToList(); }
        finally { Console.SetError(saved); }
        var only = Assert.Single(facts);
        Assert.Equal("talky", only.Card);
        Assert.Equal(["1", "2", "3"], only.Lines);
        var wide = new TestCard { Name = "wide", SceneLines = [new string('x', 500)] };
        var clipped = Collect(w, wide).SceneFacts(w, new AiDmParty([], null, null)).Single().Lines[0];
        Assert.Equal(AiDmCapabilities.MaxSceneLineChars, clipped.Length);
    }

    sealed class ThrowingScene : IAiDmCapability
    {
        public string Name => "throws";
        public string Summary => "Always throws.";
        public IReadOnlyList<Type> Covers => [typeof(ThrowingScene)];
        public IEnumerable<string> Scene(World w, AiDmParty party) => throw new InvalidOperationException("bad card");
    }

    [Fact]
    public void DescribeGivesTheSummaryTheGuideAndEachToolWithItsParameters()
    {
        var w = NewWorld();
        var caps = Collect(w, new TestCard { Guide = "Use it when something ages.", ToolList = [Tool("age_creature", (_, _) => AiDmDone.Ok(), 3, null, new AiDmParam("who", AiDmType.ObjectId, "The one to age."))] });
        string text = caps.Describe("test_card")!;
        Assert.Contains("A card for tests.", text);
        Assert.Contains("Use it when something ages.", text);
        Assert.Contains("age_creature (level 3)", text);
        Assert.Contains("who", text);
        Assert.Null(caps.Describe("nothing"));
    }

    // ---- structure of the cards themselves ------------------------------------------------------------------

    [Fact]
    public void ABadCardIsRefusedWhenItIsCollectedAndEveryProblemIsListed()
    {
        var w = NewWorld();
        var fine = Tool("ok_tool", (_, _) => AiDmDone.Ok());
        var bad = new TestCard
        {
            Name = "Bad Name",
            ToolList =
            [
                fine, fine,
                Tool("level_9", (_, _) => AiDmDone.Ok(), 9),
                Tool("dup_param", (_, _) => AiDmDone.Ok(), 1, null, new AiDmParam("a", AiDmType.String, "A."), new AiDmParam("a", AiDmType.String, "A.")),
                Tool("empty_choices", (_, _) => AiDmDone.Ok(), 1, null, new AiDmParam("a", AiDmType.String, "A.") { Choices = [] }),
                Tool("min_over_max", (_, _) => AiDmDone.Ok(), 1, null, new AiDmParam("a", AiDmType.Integer, "A.") { Min = 5, Max = 1 }),
                Tool("Bad-Tool", (_, _) => AiDmDone.Ok()),
            ],
            Events = [new AiDmEventSpec("e", "E."), new AiDmEventSpec("e", "Again.")],
        };
        var other = new TestCard { Name = "other", ToolList = [fine] };   // the same tool name in another card
        var problems = AiDmCapabilities.Problems([bad, other]);
        Assert.Contains(problems, p => p.Contains("card name 'Bad Name'"));
        Assert.Contains(problems, p => p.Contains("'ok_tool'") && p.Contains("more than once"));
        Assert.Contains(problems, p => p.Contains("'level_9'") && p.Contains("level"));
        Assert.Contains(problems, p => p.Contains("'dup_param'") && p.Contains("parameter 'a'"));
        Assert.Contains(problems, p => p.Contains("'empty_choices'") && p.Contains("choices"));
        Assert.Contains(problems, p => p.Contains("'min_over_max'") && p.Contains("Min"));
        Assert.Contains(problems, p => p.Contains("tool name 'Bad-Tool'"));
        Assert.Contains(problems, p => p.Contains("event 'e'") && p.Contains("more than once"));
        var ex = Assert.Throws<InvalidOperationException>(() => Collect(w, bad, other));
        Assert.Contains("level_9", ex.Message);
    }

    [Fact]
    public void CardsNeedASummaryNoLongerThanTheLimitAndAGuideNoLongerThanTheLimitAndSomethingTheyCover()
    {
        var long1 = new TestCard { Name = "long_guide", Guide = new string('g', AiDmCapabilities.MaxGuideChars + 1) };
        Assert.Contains(AiDmCapabilities.Problems([long1]), p => p.Contains("guide"));
        Assert.Contains(AiDmCapabilities.Problems([new LongSummary()]), p => p.Contains("summary"));
        Assert.Contains(AiDmCapabilities.Problems([new NothingCovered()]), p => p.Contains("covers"));
        Assert.Contains(AiDmCapabilities.Problems([new TestCard { Name = "same" }, new TestCard { Name = "same" }]), p => p.Contains("'same'") && p.Contains("more than once"));
        Assert.Empty(AiDmCapabilities.Problems([new TestCard()]));
    }

    sealed class LongSummary : IAiDmCapability
    {
        public string Name => "long_summary";
        public string Summary => new string('s', AiDmCapabilities.MaxSummaryChars + 1);
        public IReadOnlyList<Type> Covers => [typeof(LongSummary)];
    }

    sealed class NothingCovered : IAiDmCapability
    {
        public string Name => "nothing_covered";
        public string Summary => "Covers nothing.";
        public IReadOnlyList<Type> Covers => [];
    }

    [Fact]
    public void TheWorldFindsTheCardsOfTheAssemblyAndTheOnesInTheGameCollectWithoutProblems()
    {
        var w = NewWorld();
        var caps = w.AiCapabilities;
        Assert.Same(caps, w.AiCapabilities);                      // one collector per world
        Assert.Empty(AiDmCapabilities.Problems(caps.Cards));      // whatever cards the game has are well formed
    }

    // ---- events ---------------------------------------------------------------------------------------------

    [Fact]
    public void ACardMayOnlyNotifyWithAnEventItDeclaredAndTheListenerGetsTheNote()
    {
        var w = NewWorld();
        var caps = Collect(w, new TestCard());
        var seen = new List<AiDmNote>();
        caps.Notified += seen.Add;
        Assert.True(caps.Notify("test_card", "something_happened", "A thing happened.", null, null, 1));
        var saved = Console.Error;
        Console.SetError(TextWriter.Null);
        try
        {
            Assert.False(caps.Notify("test_card", "undeclared", "?", null, null, 0));
            Assert.False(caps.Notify("no_such_card", "something_happened", "?", null, null, 0));
        }
        finally { Console.SetError(saved); }
        var note = Assert.Single(seen);
        Assert.Equal(("test_card", "something_happened", "A thing happened.", 1), (note.Card, note.Event, note.Text, note.Weight));
    }

    [Fact]
    public void AListenerThatThrowsDoesNotStopTheOthers()
    {
        var w = NewWorld();
        var caps = Collect(w, new TestCard());
        int heard = 0;
        caps.Notified += _ => throw new InvalidOperationException("bad listener");
        caps.Notified += _ => heard++;
        var saved = Console.Error;
        Console.SetError(TextWriter.Null);
        try { Assert.True(caps.Notify("test_card", "something_happened", "x", null, null, 0)); }
        finally { Console.SetError(saved); }
        Assert.Equal(1, heard);
    }

    // ---- history and undo (499) -----------------------------------------------------------------------------

    sealed class Bank
    {
        public int Gold;
        public readonly List<uint> Made = new();
    }

    static AiDmToolSpec GiveGold(Bank bank, uint? touches = null) => Tool("give_gold", (_, args) =>
    {
        int n = args.Int("amount");
        bank.Gold += n;
        return AiDmDone.Ok($"gave {n}", $"take back {n} gold", () =>
        {
            if (bank.Gold < n) return "the gold is already spent";
            bank.Gold -= n;
            return null;
        }, touches is { } id ? [id] : []);
    }, 4, null, new AiDmParam("amount", AiDmType.Integer, "Gold.") { Min = 1, Max = 1000 });

    [Fact]
    public void AnActionWithAnUndoIsKeptAndUndoingItRunsTheUndoOnce()
    {
        var w = NewWorld();
        var bank = new Bank();
        var caps = Collect(w, new TestCard { ToolList = [GiveGold(bank)] });
        var done = caps.Run(Context(w), Call("give_gold", """{"amount":50}"""));
        Assert.Null(done.Error);
        Assert.Equal(50, bank.Gold);
        var h = Assert.Single(caps.History);
        Assert.Equal(("give_gold", "take back 50 gold", true, false), (h.Tool, h.UndoLabel, h.CanUndo, h.Undone));
        Assert.Contains("50", h.Args);
        Assert.Null(caps.Undo(h.Id));
        Assert.Equal(0, bank.Gold);
        Assert.True(caps.History[0].Undone);
        Assert.Equal("already undone", caps.Undo(h.Id));
        Assert.Equal(0, bank.Gold);
    }

    [Fact]
    public void ARefusedOrUndoLessActionLeavesNothingToUndoAndAnUndoThatCannotWorkKeepsTheRecord()
    {
        var w = NewWorld();
        var bank = new Bank();
        var caps = Collect(w, new TestCard { ToolList = [GiveGold(bank), Tool("say", (_, _) => AiDmDone.Ok("said"))] });
        caps.Run(Context(w), Call("give_gold", """{"amount":0}"""));          // refused by the parameter check
        Assert.Empty(caps.History);
        caps.Run(Context(w), Call("say", "{}"));
        var said = Assert.Single(caps.History);
        Assert.False(said.CanUndo);
        Assert.Equal("that cannot be undone", caps.Undo(said.Id));
        caps.Run(Context(w), Call("give_gold", """{"amount":50}"""));
        bank.Gold = 10;                                                         // spent in the meantime
        int id = caps.History[0].Id;
        Assert.Equal("the gold is already spent", caps.Undo(id));
        Assert.False(caps.History[0].Undone);                                   // still there; nothing changed
        Assert.Equal("no such record", caps.Undo(999));
    }

    [Fact]
    public void OnlyTheLastTenActionsAreKeepedNewestFirst()
    {
        var w = NewWorld();
        var bank = new Bank();
        var caps = Collect(w, new TestCard { ToolList = [GiveGold(bank)] });
        for (int i = 1; i <= 12; i++) caps.Run(Context(w), Call("give_gold", $$"""{"amount":{{i}}}"""));
        Assert.Equal(AiDmCapabilities.HistorySize, caps.History.Count);
        Assert.Equal(12, caps.History[0].Id);
        Assert.Equal(3, caps.History[^1].Id);
        Assert.Equal("no such record", caps.Undo(1));                           // fell off the end
    }

    [Fact]
    public void AnUndoIsRefusedWhileALaterActionDependsOnTheSameThingAndAllowedOnceThatIsUndone()
    {
        var w = NewWorld();
        var bank = new Bank();
        var caps = Collect(w, new TestCard { ToolList = [GiveGold(bank, touches: 77), Tool("spawn", (_, _) => AiDmDone.Ok("spawned", "remove it", () => null, [77u]))] });
        caps.Run(Context(w), Call("spawn", "{}"));                              // id 1 makes thing 77
        caps.Run(Context(w), Call("give_gold", """{"amount":5}"""));            // id 2 touches thing 77 as well
        string? why = caps.Undo(1);
        Assert.NotNull(why);
        Assert.Contains("a later action", why);
        Assert.Contains("#2", why);
        Assert.False(caps.History.First(h => h.Id == 1).Undone);                // refused, and nothing chained
        Assert.Equal(5, bank.Gold);
        Assert.Null(caps.Undo(2));                                              // undo the later one first
        Assert.Null(caps.Undo(1));                                              // now the first may go
    }

    [Fact]
    public void ActionsThatTouchDifferentThingsDoNotBlockEachOther()
    {
        var w = NewWorld();
        var bank = new Bank();
        var caps = Collect(w, new TestCard { ToolList = [GiveGold(bank, touches: 1), Tool("spawn", (_, _) => AiDmDone.Ok("spawned", "remove it", () => null, [2u]))] });
        caps.Run(Context(w), Call("spawn", "{}"));
        caps.Run(Context(w), Call("give_gold", """{"amount":5}"""));
        Assert.Null(caps.Undo(1));                                              // the later one is on something else
        Assert.Equal(5, bank.Gold);
    }

    [Fact]
    public void IrreversibleIsTheToolsOwnFlagAndAHostCanOnlyAddToIt()
    {
        var w = NewWorld();
        var hard = Tool("kill", (_, _) => AiDmDone.Ok()) with { Irreversible = true };
        var soft = Tool("wave", (_, _) => AiDmDone.Ok());
        Assert.True(AiDmCapabilities.IsIrreversible(hard, []));
        Assert.False(AiDmCapabilities.IsIrreversible(soft, []));
        Assert.True(AiDmCapabilities.IsIrreversible(soft, ["wave"]));           // the host's own table makes it stricter
        Assert.True(AiDmCapabilities.IsIrreversible(hard, ["wave"]));           // and never looser
    }

    [Fact]
    public void RefreshReadsTheToolsAgainAndStillChecksTheStructure()
    {
        var w = NewWorld();
        var card = new TestCard { ToolList = [Tool("one", (_, _) => AiDmDone.Ok())] };
        var caps = Collect(w, card);
        Assert.NotNull(caps.Tool("one"));
        card.ToolList = [Tool("two", (_, _) => AiDmDone.Ok())];
        Assert.NotNull(caps.Tool("one"));                                        // not read again by itself
        caps.Refresh();
        Assert.Null(caps.Tool("one"));
        Assert.NotNull(caps.Tool("two"));
        card.ToolList = [Tool("two", (_, _) => AiDmDone.Ok()), Tool("two", (_, _) => AiDmDone.Ok())];
        Assert.Throws<InvalidOperationException>(caps.Refresh);
    }
}
