using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// PRC8's crafting token: while a creature that no player runs, or a placeable, holding an item tagged <see cref="Tag"/>
/// stands within <see cref="Reach"/> metres, the maker needs no item creation feat (prc_craft.nss). A module builder's tool
/// for a public workshop; the other requirements (caster level, spells, gold, experience, time) stay.
/// </summary>
public static class ForkCraftToken
{
    public const string Tag = "PRC_CRAFT_TOKEN";
    public const float Reach = 10f;

    public static bool Near(World w, Creature maker)
    {
        if (maker.Area is not { } area) return false;
        foreach (var o in area.Objects)
        {
            if (o.IsDestroyed || o is Creature { HasPlayer: true } || o is not (Creature or Placeable) || Vector3.Distance(o.Position, maker.Position) > Reach) continue;
            if (w.Inventory.FindByTag(o, Tag) != null) return true;
        }
        return false;
    }
}
