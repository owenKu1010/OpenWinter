using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Legendary locations (request 439, <see cref="ForkLegendLoc"/>): a module script says a creature has done what a "script" location asks.</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>LegendLoc (push the creature, the location's Id; pops 1 the reward is given or the player is to choose, 0 not a location of that kind or no creature, -1 the creature does not meet the conditions, -5 classic rules).</summary>
    [NwnxFunc("OpenWinter", "LegendLoc")]
    static void LegendLoc(NwnxCall n)
    {
        string id = n.PopString();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? ForkLegendLoc.NotApplicable : n.World.System<ForkLegendLoc>().Complete(c, id));
    }

    /// <summary>LegendLocHas (push the creature, the location's Id; pops 1 the creature holds the location's reward now, else 0): for what scripts apply themselves (attitudes, leadership...).</summary>
    [NwnxFunc("OpenWinter", "LegendLocHas")]
    static void LegendLocHas(NwnxCall n)
    {
        string id = n.PopString();
        var c = n.PopObject<Creature>();
        n.Push(c != null && ForkLegendLoc.Has(n.World, c, id) ? 1 : 0);
    }
}
