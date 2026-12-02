using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Requests;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 法术书签名必须能看见准备型职业的每个准备格。法师放完法术只把 Memorized 的 Ready 改成 false，
/// 不改变 Count 或 SpellSlotsLeft；旧签名因此不会推送 "spellbook"，法术书和快捷施法栏看起来
/// “刷新比自发施法职业慢”。
/// </summary>
public class SpellbookSignatureTests
{
    static (World World, Creature Caster) Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var w = new World(rm);
        var c = new Creature();
        var cc = new CreatureClass { Class = 10, Level = 5 };
        cc.Memorized[1].Add((17, 0, true)); // Fireball 之类，只要是一个真实 id
        c.Classes.Add(cc);
        return (w, c);
    }

    [Fact]
    public void PreparedReadyAndSlotContentChangeTheSignature()
    {
        var (w, c) = Make();
        string before = SpellbookRequests.Signature(w, c);
        c.Classes[0].Memorized[1][0] = (17, 0, false);
        string afterCast = SpellbookRequests.Signature(w, c);
        Assert.NotEqual(before, afterCast);

        c.Classes[0].Memorized[1][0] = (18, 0, true);
        Assert.NotEqual(afterCast, SpellbookRequests.Signature(w, c));
    }
}
