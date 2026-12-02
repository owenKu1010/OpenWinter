using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Combat states for scripts: buried under snow or rubble (request 125).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Bury (push the creature, the kind, the pounds over it; pops 1 buried, 0 it can't be).</summary>
    [NwnxFunc("OpenWinter", "Bury")]
    static void Bury(NwnxCall n)
    {
        int pounds = n.PopInt(), kind = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && Combat.ForkBury.Bury(n.World, c, kind, pounds) ? 1 : 0);
    }

    /// <summary>DigOut (push the digger, the buried creature, 1 with tools; pops the pounds still over it, 0 free, -1 can't dig).</summary>
    [NwnxFunc("OpenWinter", "DigOut")]
    static void DigOut(NwnxCall n)
    {
        bool tools = n.PopInt() != 0;
        var buried = n.PopObject<Creature>();
        var digger = n.PopObject<Creature>();
        n.Push(digger != null && buried != null ? Combat.ForkBury.Dig(n.World, digger, buried, tools) : -1);
    }
}
