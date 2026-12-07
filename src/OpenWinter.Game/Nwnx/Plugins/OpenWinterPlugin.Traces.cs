using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>The record of recent deeds (requests 253, 254, 255), read by scripts; the store is <see cref="ForkTraces"/>.</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>TraceCount (push the object, the kinds (bits; 0 all), the seconds (0 or less: all kept); pops how many).</summary>
    [NwnxFunc("OpenWinter", "TraceCount")]
    static void TraceCount(NwnxCall n)
    {
        float seconds = n.PopFloat();
        int kinds = n.PopInt();
        n.Push(ForkTraces.Of(n.World, n.PopObject(), (ForkTraceKind)kinds, seconds).Count);
    }

    /// <summary>
    /// Trace (push the object, the index from 0 (newest first), the kinds, the seconds; pops the kind (0 none), then the
    /// age in seconds, the actor, its name, race, gender, age in years, the other, its name, the value, where, where to,
    /// the text).
    /// </summary>
    [NwnxFunc("OpenWinter", "Trace")]
    static void Trace(NwnxCall n)
    {
        float seconds = n.PopFloat();
        int kinds = n.PopInt();
        int index = n.PopInt();
        var list = ForkTraces.Of(n.World, n.PopObject(), (ForkTraceKind)kinds, seconds);
        var t = index >= 0 && index < list.Count ? list[index] : null;
        n.Push(t?.Text ?? "");
        n.Push(new NwnxValue(NwnxType.Location, t?.To ?? Location.Invalid));
        n.Push(new NwnxValue(NwnxType.Location, t?.From ?? Location.Invalid));
        n.Push(t?.Value ?? 0);
        n.Push(t?.OtherName ?? "");
        n.PushObject(t?.Other ?? GameObject.InvalidId);
        n.Push(t?.Age ?? -1);
        n.Push(t?.Gender ?? -1);
        n.Push(t?.Race ?? -1);
        n.Push(t?.ActorName ?? "");
        n.PushObject(t?.Actor ?? GameObject.InvalidId);
        n.Push(t != null ? (float)ForkTraces.AgeSeconds(n.World, t) : 0f);
        n.Push(t != null ? (int)t.Kind : 0);
    }

    /// <summary>TraceAlignment (push as Trace; pops good-evil, then law-chaos, 0 to 100 or -1): request 706-12.</summary>
    [NwnxFunc("OpenWinter", "TraceAlignment")]
    static void TraceAlignment(NwnxCall n)
    {
        float seconds = n.PopFloat();
        int kinds = n.PopInt();
        int index = n.PopInt();
        var list = ForkTraces.Of(n.World, n.PopObject(), (ForkTraceKind)kinds, seconds);
        var t = index >= 0 && index < list.Count ? list[index] : null;
        n.Push(t?.LawChaos ?? -1);
        n.Push(t?.GoodEvil ?? -1);
    }

    /// <summary>AddTrace (push the actor, the number, the text, the other or an invalid object; pops 1 kept, 2 not: no actor or recording is off).</summary>
    [NwnxFunc("OpenWinter", "AddTrace")]
    static void AddTrace(NwnxCall n)
    {
        var other = n.PopObject();
        string text = n.PopString();
        int number = n.PopInt();
        n.Push(n.PopObject() is { } actor && ForkTraces.Add(n.World, actor, number, text, other) ? 1 : 2);
    }
}
