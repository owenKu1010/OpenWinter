using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>DeedDone (push the player's character, the deed's label of fork_deed; pops 1 noted, 0 not a player or no such deed): Combat.ForkDeedTable.Mark (request 551).</summary>
    [NwnxFunc("OpenWinter", "DeedDone")]
    static void DeedDone(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && ForkDeedTable.Mark(n.World, c, label) ? 1 : 0);
    }

    /// <summary>DeedHas (push the creature, the label; pops 1 it has done the deed, 0 it hasn't): Combat.ForkDeedTable.Has.</summary>
    [NwnxFunc("OpenWinter", "DeedHas")]
    static void DeedHas(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && ForkDeedTable.Has(n.World, c, label) ? 1 : 0);
    }
}
