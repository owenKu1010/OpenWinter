using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Conditions that cost a creature its Dexterity bonus to AC against everyone (request 169: Frostburn's snow blindness,
/// the PHB's blinded): an effect tagged <see cref="Tag"/> on it, or any registered <see cref="Hooks"/> saying so.
/// Uncanny Dodge doesn't help (it covers being caught flat-footed or by an unseen attacker, not these).
/// </summary>
public static class ForkDeniedDex
{
    /// <summary>Effect tag: while the effect lasts, the creature loses its Dexterity bonus to AC.</summary>
    public const string Tag = "OW_NO_DEX_AC";

    /// <summary>
    /// Engine code that knows its own conditions (a line's tag such as snow blindness) adds a test here once, at start-up;
    /// the list is shared by every world in the process.
    /// </summary>
    public static readonly List<Func<World, Creature, bool>> Hooks = new();

    public static bool Denied(World w, Creature c)
    {
        if (ForkAttach.Attached(c)) return true;   // latched on a victim (request 342)
        foreach (var e in c.Effects) if (e.Tag == Tag) return true;
        foreach (var hook in Hooks) if (hook(w, c)) return true;
        return false;
    }
}
