using System.Text;
using System.Text.Json;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Capabilities;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 494: tools for the AI dungeon master from the table fork_ai_tools and a module script.</summary>
public sealed class AiDmModuleToolsTests
{
    const string Header = "2DA V2.0\n\n Name Label Description Params Level Script\n";

    static World NewWorld(string? table, out MemorySource source)
    {
        var rm = new ResMan(new GamePaths("", ""));
        source = new MemorySource("ai tools");
        if (table != null) source.Set(ResKey.Of("fork_ai_tools", ResType.TwoDA), Encoding.UTF8.GetBytes(table));
        rm.AddFirst(source);
        return new World(rm);
    }

    static AiDmContext Context(World w, Creature? about = null) => new()
    {
        World = w, Party = new AiDmParty(about == null ? [] : [about], about, null), Reason = "test", LevelOn = _ => true, MaxText = 1000,
    };

    static AiDmCall Call(string name, string args) => new(name, JsonDocument.Parse(args).RootElement.Clone());

    const string Guards =
        "0 wake_guards 唤醒卫兵 \"Call the captain's guards.\" \"[{'name':'who','type':'object','description':'The captain.'},{'name':'times','type':'integer','description':'How often.','min':1,'max':5,'required':false},{'name':'how','type':'string','description':'How loudly.','choices':['whistle','shout'],'required':false}]\" 1 ai_wake\n";

    [Fact]
    public void WithNoTableThereAreNoModuleTools()
    {
        var w = NewWorld(null, out _);
        var card = new ModuleToolsCard(w);
        Assert.Empty(card.Tools);
        Assert.Empty(card.Skipped);
        Assert.Empty(w.AiCapabilities.Cards.Single(c => c.Name == "module_tools").Tools);
    }

    [Fact]
    public void ARowBecomesAToolWithItsParametersAndNeverBelowLevelThree()
    {
        var w = NewWorld(Header + Guards + "1 shut_door 关门 \"Shut a door.\" **** 4 ai_shut\n", out _);
        var tools = new ModuleToolsCard(w).Tools;
        Assert.Equal(["wake_guards", "shut_door"], tools.Select(t => t.Name));
        var wake = tools[0];
        Assert.Equal(3, wake.Level);                         // the row said 1: a module script's tool is level 3 at the least
        Assert.Equal(4, tools[1].Level);
        Assert.All(tools, t => Assert.True(t.Irreversible));  // a script cannot be taken back, so a player confirms it
        Assert.Equal("Call the captain's guards.", wake.Description);
        Assert.Equal(["who", "times", "how"], wake.Params.Select(p => p.Name));
        Assert.Equal([AiDmType.ObjectId, AiDmType.Integer, AiDmType.String], wake.Params.Select(p => p.Type));
        Assert.Equal([true, false, false], wake.Params.Select(p => p.Required));
        Assert.Equal((1, 5), (wake.Params[1].Min, wake.Params[1].Max));
        Assert.Equal(["whistle", "shout"], wake.Params[2].Choices);
        Assert.Empty(tools[1].Params);
    }

    [Fact]
    public void RowsThatAreWrongAreLeftOutWithTheReasonAndTheGoodOnesStay()
    {
        string bad = Header +
            "0 Bad-Name x \"d\" **** 3 s\n" +
            "1 no_desc x **** **** 3 s\n" +
            "2 no_level x \"d\" **** 7 s\n" +
            "3 no_script x \"d\" **** 3 ****\n" +
            "4 bad_json x \"d\" \"[{'name':\" 3 s\n" +
            "5 bad_type x \"d\" \"[{'name':'a','type':'color','description':'d'}]\" 3 s\n" +
            "6 no_param_desc x \"d\" \"[{'name':'a','type':'string'}]\" 3 s\n" +
            "7 not_list x \"d\" \"{'name':'a'}\" 3 s\n" +
            "8 fine x \"d\" **** 3 s\n" +
            "9 fine x \"again\" **** 3 s\n";
        var w = NewWorld(bad, out _);
        var card = new ModuleToolsCard(w);
        var saved = Console.Error;
        Console.SetError(TextWriter.Null);
        try { Assert.Equal(["fine"], card.Tools.Select(t => t.Name)); }
        finally { Console.SetError(saved); }
        Assert.Equal(9, card.Skipped.Count);
        Assert.Contains(card.Skipped, s => s.StartsWith("row 0:") && s.Contains("snake_case"));
        Assert.Contains(card.Skipped, s => s.StartsWith("row 1:") && s.Contains("Description"));
        Assert.Contains(card.Skipped, s => s.StartsWith("row 2:") && s.Contains("Level"));
        Assert.Contains(card.Skipped, s => s.StartsWith("row 3:") && s.Contains("Script"));
        Assert.Contains(card.Skipped, s => s.StartsWith("row 4:") && s.Contains("JSON"));
        Assert.Contains(card.Skipped, s => s.StartsWith("row 5:") && s.Contains("color"));
        Assert.Contains(card.Skipped, s => s.StartsWith("row 6:") && s.Contains("description"));
        Assert.Contains(card.Skipped, s => s.StartsWith("row 7:") && s.Contains("not a list"));
        Assert.Contains(card.Skipped, s => s.StartsWith("row 9:") && s.Contains("earlier row"));
    }

    [Fact]
    public void AToolWhoseNameAnotherCardHasIsLeftOutAndTheCollectorStillWorks()
    {
        var w = NewWorld(Header + Guards + "1 narrate x \"Clashes.\" **** 3 s\n", out _);
        var other = new OtherCard();
        var saved = Console.Error;
        Console.SetError(TextWriter.Null);
        try
        {
            var caps = new AiDmCapabilities(w, [other, new ModuleToolsCard(w)]);
            Assert.NotNull(caps.Tool("wake_guards"));
            Assert.Same(other, caps.Tool("narrate")!.Value.Card);
        }
        finally { Console.SetError(saved); }
    }

    sealed class OtherCard : IAiDmCapability
    {
        public string Name => "other";
        public string Summary => "Has a tool the module also names.";
        public IReadOnlyList<Type> Covers => [typeof(OtherCard)];
        public IReadOnlyList<AiDmToolSpec> Tools =>
            [new("narrate", 1, "Narrates.", [], (_, _) => null, (_, _) => AiDmDone.Ok())];
    }

    [Fact]
    public void ATableThatArrivesLaterIsPickedUpWithoutBeingToldAndItsLevelBindsLikeAnyOther()
    {
        var w = NewWorld(null, out var source);
        var caps = w.AiCapabilities;
        Assert.Null(caps.Tool("wake_guards"));
        source.Set(ResKey.Of("fork_ai_tools", ResType.TwoDA), Encoding.UTF8.GetBytes(Header + Guards));
        w.Resources.ClearCaches();
        Assert.NotNull(caps.Tool("wake_guards"));
        Assert.Contains(caps.Catalog(), l => l.StartsWith("module_tools — ") && l.EndsWith(" *"));
        Assert.Contains("wake_guards (level 3)", caps.Describe("module_tools"));
        // Level 3 is off: the row's own level 1 does not get it round that.
        Assert.Contains("permission level 3 is off", caps.Validate(Call("wake_guards", """{"who":"#1"}"""), level => level != 3, 1000));
        Assert.Null(caps.Validate(Call("wake_guards", """{"who":"#1"}"""), level => level == 3, 1000));
    }

    [Fact]
    public void AMissingScriptIsRefusedBeforeAnythingRuns()
    {
        var w = NewWorld(Header + Guards, out _);
        var caps = w.AiCapabilities;
        var saved = Console.Error;
        Console.SetError(TextWriter.Null);
        try
        {
            Assert.Equal("scripts are off in this game", caps.Preview(Context(w), Call("wake_guards", """{"who":"#1"}""")));
        }
        finally { Console.SetError(saved); }
    }

    // ---- running the script (needs the game's script definitions) -----------------------------------------

    static (World W, Creature Pc, Creature Captain) Scripted(string table, string script)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame();
        var source = new MemorySource("ai tools");
        source.Set(ResKey.Of("fork_ai_tools", ResType.TwoDA), Encoding.UTF8.GetBytes(table));
        rm.AddFirst(source);
        var w = new World(rm);
        w.EnableScripts();
        w.Register(w.Module);
        var pc = new Creature { Tag = "pc" }; w.Register(pc);
        var captain = new Creature { Tag = "captain" }; w.Register(captain);
        var code = NssCompiler.Compile(script, "ai_wake", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register("ai_wake", new NcsProgram("ai_wake", code!));
        return (w, pc, captain);
    }

    [DataFact]
    public void TheScriptSeesTheArgumentsAsLocalsAndItsAnswerGoesBackToTheModel()
    {
        var (w, pc, captain) = Scripted(Header + Guards, """
            void main()
            {
                object me = OBJECT_SELF;
                object who = GetLocalObject(me, "OW_AI_ARG_who");
                int times = GetLocalInt(me, "OW_AI_ARG_times");
                SetLocalString(me, "OW_AI_RESULT", GetTag(who) + " called " + IntToString(times) + " times by " + GetLocalString(me, "OW_AI_ARG_how"));
            }
            """);
        using var _ = w.Resources;
        var caps = w.AiCapabilities;
        var ctx = Context(w, pc);
        var done = caps.Run(ctx, Call("wake_guards", $$"""{"who":"#{{captain.Id:x}}","times":3,"how":"shout"}"""));
        Assert.Null(done.Error);
        Assert.Equal("captain called 3 times by shout", done.Result);
        // Nothing is left on the player: not the arguments, not the answer.
        Assert.DoesNotContain(pc.Locals.Objects.Keys.Concat(pc.Locals.Ints.Keys).Concat(pc.Locals.Strings.Keys), k => k.StartsWith("OW_AI_"));
        Assert.Equal("module_tools", caps.History[0].Card);       // where it came from is in the record
    }

    [DataFact]
    public void ALeftOutOptionalArgumentIsNotSetAndAScriptThatRefusesIsRefused()
    {
        var (w, pc, captain) = Scripted(Header + Guards, """
            void main()
            {
                object me = OBJECT_SELF;
                if (!GetLocalInt(me, "OW_AI_ARG_times")) SetLocalString(me, "OW_AI_REFUSE", "the captain is asleep and nobody can wake him");
            }
            """);
        using var _ = w.Resources;
        var caps = w.AiCapabilities;
        var done = caps.Run(Context(w, pc), Call("wake_guards", $$"""{"who":"#{{captain.Id:x}}"}"""));
        Assert.Equal("the captain is asleep and nobody can wake him", done.Error);
        Assert.Empty(caps.History);                                // a refusal is not an action
        Assert.Empty(pc.Locals.Strings.Keys.Where(k => k.StartsWith("OW_AI_")));
    }

    [DataFact]
    public void ARowWhoseScriptDoesNotExistIsRefusedByItsCheck()
    {
        var (w, pc, captain) = Scripted(Header + Guards.Replace("ai_wake", "no_such_script"), "void main(){}");
        using var _ = w.Resources;
        Assert.Equal("the module's script for this tool is missing", w.AiCapabilities.Preview(Context(w, pc), Call("wake_guards", $$"""{"who":"#{{captain.Id:x}}"}""")));
    }

    [DataFact]
    public void AnAnswerThatIsMissingOrLongIsFilledInOrClipped()
    {
        var (w, pc, captain) = Scripted(Header + Guards, """
            void main()
            {
                if (GetLocalInt(OBJECT_SELF, "OW_AI_ARG_times") == 2) SetLocalString(OBJECT_SELF, "OW_AI_RESULT", "x");
            }
            """);
        using var _ = w.Resources;
        var caps = w.AiCapabilities;
        Assert.Equal("wake_guards done", caps.Run(Context(w, pc), Call("wake_guards", $$"""{"who":"#{{captain.Id:x}}"}""")).Result);
        Assert.Equal("x", caps.Run(Context(w, pc), Call("wake_guards", $$"""{"who":"#{{captain.Id:x}}","times":2}""")).Result);
    }
}
