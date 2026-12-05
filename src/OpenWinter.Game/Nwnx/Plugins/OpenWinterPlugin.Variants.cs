using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Class variants from scripts (request 366, <see cref="ForkVariants"/>; tabletop rules with the VARIANTS system).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>GetClassVariants (push the creature, then the class row; pops the labels it took for the class, ";" between; empty when the system is off).</summary>
    [NwnxFunc("OpenWinter", "ClassVariants")]
    static void ClassVariants(NwnxCall n)
    {
        int cls = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkVariants.Active(n.World) ? string.Join(";", ForkVariants.Taken(c, cls)) : "");
    }

    /// <summary>
    /// AddClassVariant (push the creature, the class row, then the label; pops 1 taken, 0 not a creature, -1 no such variant, -2 wrong class,
    /// -3 race, -4 it has it already, -5 clashes with one it has, -6 too late, -7 classic rules or the system off, -8 alignment,
    /// -9 too many substitution levels, -10 domain).
    /// </summary>
    [NwnxFunc("OpenWinter", "AddClassVariant")]
    static void AddClassVariant(NwnxCall n)
    {
        string label = n.PopString();
        int cls = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkVariants.Choose(n.World, c, cls, label) : 0);
    }

    /// <summary>GetClassSlotReplaced (push the creature, the class row, then the slot; pops 1 when one of its variants takes the slot's place, else 0).</summary>
    [NwnxFunc("OpenWinter", "ClassSlotReplaced")]
    static void ClassSlotReplaced(NwnxCall n)
    {
        string slot = n.PopString();
        int cls = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkVariants.ReplacedSlots(n.World, c, cls).Contains(slot.Trim()));
    }
}
