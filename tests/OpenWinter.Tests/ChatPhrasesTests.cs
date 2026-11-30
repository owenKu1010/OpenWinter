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
        ["Select your Deity's favoured weapon."] = "选择你的神祇偏好的武器。",
        ["This will grant you proficiency and weapon focus in that weapon."] = "这会让你在该武器上获得擅长与武器专攻。",
        ["You have selected {0} as your deity's chosen weapon."] = "你已选择 {0} 作为你神祇的偏好武器。",
        ["Is this correct?"] = "这样对吗？",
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
    [InlineData("Select your Deity's favoured weapon.", "选择你的神祇偏好的武器。")]
    [InlineData("牧師測試: Select your Deity's favoured weapon.", "牧師測試: 选择你的神祇偏好的武器。")]
    [InlineData("This will grant you proficiency and weapon focus in that weapon.", "这会让你在该武器上获得擅长与武器专攻。")]
    [InlineData("You have selected 长剑 as your deity's chosen weapon.", "你已选择 长剑 作为你神祇的偏好武器。")]
    [InlineData("牧師測試: You have selected 长剑 as your deity's chosen weapon.", "牧師測試: 你已选择 长剑 作为你神祇的偏好武器。")]
    [InlineData("Is this correct?", "这样对吗？")]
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
}
