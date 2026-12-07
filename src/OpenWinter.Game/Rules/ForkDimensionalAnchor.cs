using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 624 item 3 (PHB 3.5 p.221 Dimensional Anchor): a native effect that bars extradimensional movement. While a creature has one, it is
/// <see cref="ForkPlanes.Anchored"/> (no teleporting through OW_CanTeleport, no plane travel) and cannot be put on the Ethereal or Shadow layer
/// (OW_PlaneLayerSet); one already there stays there. The PRC8 locals PRC_DISABLE_CREATURE_TELEPORT and PRC_DimAnch keep working beside it.
/// Made with OW_EffectDimensionalAnchor and applied like any effect, so its duration, dispelling and removal are an effect's.
/// </summary>
public static class ForkDimensionalAnchor
{
    public const string Mark = "OW_DIMANCHOR|";

    public static Effect Make(World w)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical };
        e.Ints[0] = 0;   // no icon of its own
        e.Strings[3] = Mark;
        return e;
    }

    public static bool Has(Creature c) => c.Effects.Any(e => e.Strings.Length > 3 && e.Strings[3] == Mark);

    /// <summary>EffectDimensionalAnchor (pops OW_YES, then the effect).</summary>
    [NwnxFunc("OpenWinter", "EffectDimensionalAnchor")]
    static void EffectCall(NwnxCall n)
    {
        n.Push(new NwnxValue(NwnxType.Effect, Make(n.World)));
        n.Push(1);
    }

    /// <summary>DimensionallyAnchored (push the creature; pops 1 when something bars its dimensional travel).</summary>
    [NwnxFunc("OpenWinter", "DimensionallyAnchored")]
    static void AnchoredCall(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkPlanes.Anchored(c) ? 1 : 0);
}
