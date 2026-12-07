using System.Text.Json;
using OpenWinter.Game.AiDm;
using Xunit;

namespace OpenWinter.Tests;

public partial class AiDmTests
{
    static AiDmReply Ruling(uint player, string verdict) => new(AiDmStop.Ok, "",
        [Call("give_ruling", $$"""{"player":"{{player:x}}","verdict":"{{verdict}}","text":"星光落下。"}""")], 10, 5);

    static void Settle(Game g, OpenWinter.Game.Objects.Creature pc)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (AiDmSystem.RulingWaits(pc) && DateTime.UtcNow < until) { g.Tick(12); Thread.Sleep(5); }
    }

    [DataFact]
    public void A_scripts_request_is_ruled_on_by_the_dm()
    {
        using var g = new Game();
        var pc = g.Join();
        g.Provider.Answer = r => Task.FromResult(r.Scene.Contains("我愿城墙倒下") && r.Tools.Any(t => t.Name == "give_ruling")
            ? Ruling(pc.Id, "partial") : new AiDmReply(AiDmStop.Ok, "", [], 1, 1));
        Assert.True(g.Sys.RulingReady);
        Assert.Equal(AiDmSystem.RulingTaken, g.Sys.AskRuling(pc, "Wish", "我愿城墙倒下", 17, ""));
        Assert.Equal(AiDmSystem.RulingAlreadyWaiting, g.Sys.AskRuling(pc, "Wish", "再来一个", 17, ""));
        Settle(g, pc);
        Assert.False(AiDmSystem.RulingWaits(pc));
        Assert.Equal(AiDmSystem.GrantedInPart, pc.Locals.Ints[AiDmSystem.RulingVerdictLocal]);
        Assert.Equal("星光落下。", pc.Locals.Strings[AiDmSystem.RulingAnswerLocal]);
        g.Tick();
        Assert.Contains(g.Seen, s => s.Contains("部分实现") && s.Contains("星光落下"));
    }

    [DataFact]
    public void A_request_the_model_never_rules_on_is_given_up()
    {
        using var g = new Game();
        var pc = g.Join();
        g.Provider.Answer = _ => Task.FromResult(AiDmReply.Failed("down"));
        Assert.Equal(AiDmSystem.RulingTaken, g.Sys.AskRuling(pc, "Miracle", "请救他", 17, ""));
        Settle(g, pc);
        Assert.False(AiDmSystem.RulingWaits(pc));
        Assert.Equal(AiDmSystem.NotJudged, pc.Locals.Ints[AiDmSystem.RulingVerdictLocal]);
    }

    [DataFact]
    public void Without_the_dm_the_player_is_told_and_nothing_is_kept()
    {
        using var g = new Game(s => s.ProposeOnly = true);
        var pc = g.Join();
        Assert.False(g.Sys.RulingReady);
        Assert.Equal(AiDmSystem.RulingUnavailable, g.Sys.AskRuling(pc, "Wish", "我愿", 17, ""));
        Assert.False(AiDmSystem.RulingWaits(pc));
        g.Tick();
        Assert.Contains(g.Seen, s => s.Contains("无法使用"));
    }
}
