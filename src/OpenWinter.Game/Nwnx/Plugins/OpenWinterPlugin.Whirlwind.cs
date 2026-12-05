using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>An air elemental's whirlwind (request 424, <see cref="ForkWhirlwind"/>; tabletop rules).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Whirlwind (push the creature, then 1 to turn it into a whirlwind, 0 to end the whirlwind; pops, for 1: 1 done, 2 it already is one, -1 not ready (once in 10 minutes), -2 under water, 0 not a creature that can (OW_WHIRLWIND), -5 classic rules; for 0: 1 ended, 0 it was none).</summary>
    [NwnxFunc("OpenWinter", "Whirlwind")]
    static void Whirlwind(NwnxCall n)
    {
        bool on = n.PopInt() != 0;
        var c = n.PopObject<Creature>();
        if (c == null) { n.Push(ForkWhirlwind.NotApplicable); return; }
        var whirl = n.World.System<ForkWhirlwind>();
        n.Push(on ? whirl.Start(c) : whirl.End(c) ? ForkWhirlwind.Done : ForkWhirlwind.NotApplicable);
    }
}
