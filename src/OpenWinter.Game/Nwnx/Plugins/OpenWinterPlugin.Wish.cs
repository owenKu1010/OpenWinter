using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>WishEnchant (request 690): push the creature, the caster level (0: the running spell's); pops 1 when the page opened.</summary>
    [NwnxFunc("OpenWinter", "WishEnchant")]
    static void WishEnchant(NwnxCall n)
    {
        int level = n.PopInt();
        if (n.PopObject<Creature>() is not { HasPlayer: true } c) { n.Push(0); return; }
        ForkWishEnchant.Open(n.World, c, level);
        Requests.EnchantRequests.ShowPick(n.World, c);
        n.Push(1);
    }
}
