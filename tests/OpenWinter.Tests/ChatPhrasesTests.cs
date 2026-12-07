using OpenWinter.Client.Gameplay;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Server chat lines through the translation table, without rewriting anyone's name.</summary>
public class ChatPhrasesTests
{
    static readonly Dictionary<string, string> Table = new()
    {
        ["{0} damages {1}: {2} ({3})"] = "{0} 对 {1} 造成 {2} 点伤害（{3}）", ["Fire"] = "火焰", ["Cold"] = "寒冷",
        ["{0} killed {1}"] = "{0} 击杀了 {1}", ["Loaded: {0}"] = "已读取：{0}", ["Quick Save"] = "快速存档",
        ["You resisted the spell."] = "你抵抗了该法术。",
        ["{0} has been scribed into the {1} spellbook."] = "{0} 已抄录进{1}的法术书。",
        ["Lore check failed (DC {0}); you cannot learn this spell yet."] = "知识检定失败（DC {0}），这个法术暂时学不会。",
    };

    static string Zh(string s) => Table.GetValueOrDefault(s, s);

    [Theory]
    [InlineData("Fire Giant damages Cold Troll: 15 (12 Fire 3 Cold)", "Fire Giant 对 Cold Troll 造成 15 点伤害（12 火焰 3 寒冷）")]
    [InlineData("Aribeth killed Fire Beetle", "Aribeth 击杀了 Fire Beetle")]
    [InlineData("Loaded: Quick Save", "已读取：快速存档")]
    [InlineData("Loaded: My Fire Run", "已读取：My Fire Run")]
    [InlineData("You resisted the spell.", "你抵抗了该法术。")]
    [InlineData("Fireball has been scribed into the Archivist spellbook.", "Fireball 已抄录进Archivist的法术书。")]
    [InlineData("Lore check failed (DC 17); you cannot learn this spell yet.", "知识检定失败（DC 17），这个法术暂时学不会。")]
    [InlineData("The Fire Temple is closed.", "The Fire Temple is closed.")]
    public void TranslatesTheLineAndKeepsNames(string line, string shown) => Assert.Equal(shown, ChatPhrases.Line(line, Zh));

    [Theory]
    [InlineData("A damages B: 5 (5 Fire)")]
    [InlineData("A killed B")]
    [InlineData("Game saved: Auto Save")]
    public void StaysAsItWasWithoutATable(string line) => Assert.Equal(line, ChatPhrases.Line(line, s => s));

    [Fact]
    public void FallsBackToAnyTableTemplate()
    {
        const string key = "Preparation cooldown: {0} min {1} s left.";
        ChatPhrases.Templates = new[] { key };
        try
        {
            string Tr(string k) => k == key ? "准备冷却：还剩 {0} 分 {1} 秒。" : k;
            Assert.Equal("准备冷却：还剩 3 分 20 秒。", ChatPhrases.Line("Preparation cooldown: 3 min 20 s left.", Tr));
            Assert.Equal("Something else entirely.", ChatPhrases.Line("Something else entirely.", Tr));
        }
        finally { ChatPhrases.Templates = Array.Empty<string>(); }
    }

    [Fact]
    public void AConversationIsTranslatedLineByLine()
    {
        // Request 25: a script writes its conversation in English; each line is looked up whole, then by template
        var table = new Dictionary<string, string>
        {
            ["Select a feat:"] = "选择一个专长：", ["{0} is known."] = "已掌握{0}。", ["Uses left: {0} of {1}"] = "剩余次数：{0}／{1}",
            ["{0} {1}"] = "{1}{0}", ["{0} wins"] = "{0}获胜",
        };
        string Tr(string k) => table.GetValueOrDefault(k, k);
        ChatPhrases.DialogTemplates = table.Keys.Where(k => k.Contains('{') && ChatPhrases.Literal(k) >= 4).OrderByDescending(k => k.Length).ToList();
        try
        {
            Assert.Equal("选择一个专长：\n已掌握Fireball。\r\n  剩余次数：2／3\nThe module's own line.",
                ChatPhrases.Dialog("Select a feat:\nFireball is known.\r\n  Uses left: 2 of 3\nThe module's own line.", Tr));
            Assert.Equal("已经是中文", ChatPhrases.Dialog("已经是中文", Tr));
            Assert.Equal("", ChatPhrases.Dialog("", Tr));
            Assert.Equal("Two words", ChatPhrases.Dialog("Two words", Tr));                       // "{0} {1}" has no words of its own
            Assert.Equal("已掌握Mordenkainen。", ChatPhrases.Line("Mordenkainen is known.", Tr));   // system lines take it too
            Assert.Equal("Bob wins", ChatPhrases.Line("Bob wins", Tr));                            // too few words for a system line
            Assert.Equal("Bob获胜", ChatPhrases.Dialog("Bob wins", Tr));                            // enough for a conversation
        }
        finally { ChatPhrases.DialogTemplates = Array.Empty<string>(); }
    }
    [Fact]
    public void ADetectionLineIsTranslatedWithItsWords()
    {
        var table = new Dictionary<string, string> { ["{0} {1} aura, {2} m {3}."] = "{3}:{2}:{0}:{1}", ["{0} x {1}"] = "{0}*{1}", ["aura:strong"] = "强", ["aura:life"] = "生", ["aura:north-east"] = "东北" };
        Assert.Equal("2*东北:5:强:生", ChatPhrases.Line("2 x strong life aura, 5 m north-east.", k => table.GetValueOrDefault(k, k)));
    }
}
