using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>EffectiveClassLevel (request 693): push the creature, the class; pops the level its class features go by.</summary>
    [NwnxFunc("OpenWinter", "EffectiveClassLevel")]
    static void EffectiveClassLevel(NwnxCall n)
    {
        int cls = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? CreatureRules.EffectiveClassLevel(c, cls) : 0);
    }
}
