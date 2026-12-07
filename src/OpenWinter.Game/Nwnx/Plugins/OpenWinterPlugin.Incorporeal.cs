using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Incorporeal for a while (request 626, <see cref="ForkIncorporealTimer"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>IncorporealFor (push the creature, the seconds; pops 1 done, 0 no creature). 0 seconds or less ends it.</summary>
    [NwnxFunc("OpenWinter", "IncorporealFor")]
    static void IncorporealFor(NwnxCall n)
    {
        float seconds = n.PopFloat();
        n.Push(ForkIncorporealTimer.Begin(n.World, n.PopObject<Creature>(), seconds) ? 1 : 0);
    }

    /// <summary>IncorporealLeft (push the creature; pops the seconds still left on its timer, 0 when none).</summary>
    [NwnxFunc("OpenWinter", "IncorporealLeft")]
    static void IncorporealLeft(NwnxCall n) =>
        n.Push(n.PopObject() is { } o && o.Locals.Ints.TryGetValue(ForkIncorporealTimer.UntilLocal, out int until) ? (float)Math.Max(0, until - n.World.Time) : 0f);
}
