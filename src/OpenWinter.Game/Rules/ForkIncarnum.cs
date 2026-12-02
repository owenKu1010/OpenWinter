using OpenWinter.Game.Combat;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Incarnum by the book (a fork addition that is to replace PRC8's). So far only its switch: the module variable
/// <see cref="Switch"/>, which the host sets on the character selection screen beside the rules choice. Nothing asks it yet, so PRC8's incarnum
/// runs either way.
/// </summary>
public static class ForkIncarnum
{
    public const string Switch = "OW_INCARNUM";

    /// <summary>The game was started with the engine's incarnum; never under the classic rules.</summary>
    public static bool Enabled(World w) => ForkClassRules.Pnp(w) && w.Module.Locals.Ints.GetValueOrDefault(Switch) == 1;
}
