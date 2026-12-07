using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Request 582: binding an elemental into an item (<see cref="ForkElemBound"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>BindElemental (push the item, the property label, the caster level; pops 1 bound, 0 no item, -1 no such property, -2 not that kind of item, -3 level too low, -4 already bound, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "BindElemental")]
    static void BindElemental(NwnxCall n)
    {
        int level = n.PopInt();
        string label = n.PopString();
        n.Push(ForkElemBound.Bind(n.World, n.PopObject<Item>(), label, level));
    }

    /// <summary>ElemFlare (push the creature; pops the uses left after this one, -1 when its armour can't flare).</summary>
    [NwnxFunc("OpenWinter", "ElemFlare")]
    static void ElemFlare(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkElemBound.Flare(n.World, c) : -1);

    /// <summary>ElemWhirl (request 691): push the creature; pops the uses left today, -1 when it can't.</summary>
    [NwnxFunc("OpenWinter", "ElemWhirl")]
    static void ElemWhirl(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkElemBound.Whirl(n.World, c) : -1);
}
