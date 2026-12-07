using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Request 657: changing shape by a fork_shiftprofile row, from scripts.</summary>
public static partial class OpenWinterPlugin
{
    [NwnxFunc("OpenWinter", "ShiftTo")]
    static void ShiftTo(NwnxCall n)
    {
        bool keep = n.PopInt() != 0;
        float seconds = n.PopFloat();
        string profile = n.PopString(), resref = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkShift.To(n.World, c, resref, profile, seconds, keep) : ForkShift.NoSuchForm);
    }

    [NwnxFunc("OpenWinter", "ShiftBack")]
    static void ShiftBack(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkShift.Back(n.World, c) ? 1 : 0);

    [NwnxFunc("OpenWinter", "ShiftCurrent")]
    static void ShiftCurrent(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c && ForkShift.State(c) is { } s ? s.Profile + "|" + s.Form : "");
}
