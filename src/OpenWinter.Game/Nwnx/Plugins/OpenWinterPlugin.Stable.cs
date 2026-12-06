using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>Stabilize (push the creature; pops 1 when a dying creature stopped bleeding, 0 when it is not dying): request 456 item 20.</summary>
    [NwnxFunc("OpenWinter", "Stabilize")]
    static void Stabilize(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && n.World.System<EffectSystem>().Stabilize(c) ? 1 : 0);

    /// <summary>IsStable (push the creature; pops 1 while it is dying and held stable).</summary>
    [NwnxFunc("OpenWinter", "IsStable")]
    static void IsStable(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && EffectSystem.IsStable(c) ? 1 : 0);
}
