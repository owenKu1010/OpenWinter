using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Net;

namespace OpenWinter.Client.Views;

/// <summary>
/// 物件变半透明（J 12-06，惊异权杖「物件变半透明」，J6）：通知 obj-alpha {id, alpha, seconds}。把该物件（生物、可放置物、
/// 地上的物品）的模型透明度设成 alpha（0–1），seconds 秒后恢复；seconds ≤ 0 就一直保持到下一个通知，alpha ≥ 1 立刻恢复。
/// 走 ObjectView 的效果外观（和其他半透明效果取最小值），同一物件的新通知取代旧的。
/// </summary>
public static class ObjAlpha
{
    public const string Kind = "obj-alpha";
    const long Look = long.MinValue + 104;

    /// <summary>Each object's current notice, so an older timer does not undo a newer one.</summary>
    static readonly Dictionary<uint, int> Serial = new();
    static int _next;

    public static void Watch(ClientSession session, Node host) => session.NotifyReceived += m => Take(session, host, m);

    public static void Take(ClientSession session, Node host, NotifyMessage m)
    {
        if (m.Kind != Kind) return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        if (!d.TryGetProperty("id", out var idv) || !idv.TryGetUInt32(out var id)) return;
        float alpha = d.TryGetProperty("alpha", out var a) && a.ValueKind == JsonValueKind.Number ? (float)a.GetDouble() : 1f;
        double seconds = d.TryGetProperty("seconds", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetDouble() : 0;
        Apply(session, host, id, alpha, seconds);
    }

    public static void Apply(ClientSession session, Node host, uint id, float alpha, double seconds)
    {
        int serial = ++_next;
        Serial[id] = serial;
        alpha = Math.Clamp(alpha, 0f, 1f);
        if (session.Objects.TryGetValue(id, out var view))
            view.SetEffectLook(Look, alpha >= 1f ? null : new ObjectView.EffectLook { Alpha = alpha });
        if (alpha >= 1f) { Serial.Remove(id); return; }
        if (seconds <= 0 || !host.IsInsideTree()) return;
        host.GetTree().CreateTimer(seconds).Timeout += () =>
        {
            if (!Serial.TryGetValue(id, out var now) || now != serial) return;
            Serial.Remove(id);
            if (session.Objects.TryGetValue(id, out var v) && GodotObject.IsInstanceValid(v)) v.SetEffectLook(Look, null);
        };
    }
}
