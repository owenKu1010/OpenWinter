using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>RuneCircleUse (request 669): push the creature, the ability, the target, the text; pops "" done, else why not.</summary>
    [NwnxFunc("OpenWinter", "RuneCircleUse")]
    static void RuneCircleUse(NwnxCall n)
    {
        string text = n.PopString();
        var target = n.PopObject<Creature>();
        string ability = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? ForkRuneCircleUse.Use(n.World, c, ability, target, text) ?? "" : "?");
    }
}
