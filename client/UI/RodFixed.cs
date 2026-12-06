using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 不动权杖（需求 397 第四批，J，FORK_API 112）：使用后停在持有者面前一米高处，什么都推不动、捡不起来。服务端在固定、
/// 放开、被推时发通知 rod-fixed {item, fixed, x, y, z}（位置照常随物件更新而来，客户端照画）；这里只记下哪些物品
/// 正被固定，环状菜单对它们把「拾取」换成「放开」（rod-release {item}，4 米内）并加「推动」（rod-push {item}，4 米内，
/// 力量检定 30）。站不站得上去由客户端决定：菜单的「站上去」让自己的角色走到权杖底下，到了（水平 0.6 米内）就把模型
/// 画在权杖的高度（CreatureView 的抬高，跟 GroundRelief 同一处）；走开超过 2 米、权杖被放开或推走就下来。
/// 服务端的位置照旧在地上（书上可承重 8000 磅，引擎不知道谁站在上面）；别人路过不会被抬起来。
/// </summary>
public static class RodFixed
{
    /// <summary>The fixed rods the client has heard of, by item id: where the server put them (area metres).</summary>
    public static readonly Dictionary<uint, System.Numerics.Vector3> Items = new();

    public static bool Is(uint item) => Items.ContainsKey(item);

    /// <summary>The fixed rod the player's own creature has gone to stand on (0: none).</summary>
    public static uint StandingOn;
    static ClientSession? _session;

    public static void Watch(ClientSession session)
    {
        _session = session;
        session.NotifyReceived += Take;
    }

    /// <summary>Walks the player's creature to under the rod; once there it is drawn standing on it.</summary>
    public static void StandOn(ClientSession session, uint item)
    {
        if (!Items.TryGetValue(item, out var at)) return;
        _session = session;
        StandingOn = item;
        session.Send(new ActionRequestMessage { Action = ActionKind.MoveTo, Position = at with { Z = at.Z - 1 }, Run = false }.Write());
    }

    /// <summary>How far to draw creature <paramref name="id"/> over where the server has it (x, y, z): the rod's top when
    /// the player's creature stands on it, otherwise 0. Walking off (over 2 m away) ends the standing.</summary>
    public static float Lift(uint id, float x, float y, float z)
    {
        if (StandingOn == 0 || _session == null || id != _session.ControlledId) return 0;
        if (!Items.TryGetValue(StandingOn, out var rod)) { StandingOn = 0; return 0; }
        float dx = x - rod.X, dy = y - rod.Y, d = MathF.Sqrt(dx * dx + dy * dy);
        if (d > 2) { StandingOn = 0; return 0; }
        return d <= 0.6f ? Math.Max(0, rod.Z + 0.04f - z) : 0;
    }

    public static void Take(NotifyMessage m)
    {
        if (m.Kind != "rod-fixed") return;
        using var d = JsonDocument.Parse(m.Json);
        var r = d.RootElement;
        if (!r.TryGetProperty("item", out var i) || !i.TryGetUInt32(out var item)) return;
        bool fixedNow = r.TryGetProperty("fixed", out var f) && f.ValueKind == JsonValueKind.True;
        float F(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : 0;
        if (fixedNow) Items[item] = new System.Numerics.Vector3(F("x"), F("y"), F("z"));
        else { Items.Remove(item); if (StandingOn == item) StandingOn = 0; }
    }
}
