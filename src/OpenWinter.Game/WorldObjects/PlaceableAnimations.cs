using OpenWinter.Game.Objects;

namespace OpenWinter.Game.WorldObjects;

/// <summary>
/// The state an ANIMATION_PLACEABLE_* clip leaves a placeable in. The original engine tracks it: BioWare's stock
/// trap-door script (nw_o2_trapdoor) opens the hatch with PlayAnimation(ANIMATION_PLACEABLE_OPEN) and, on the next
/// use, asks GetIsOpen(OBJECT_SELF) whether it is open; x2_use_secrtdoor does the same. With ActionPlayAnimation the
/// animation is queued instead (Swordflight Ch 1's sob_jump_008 does this on the Shifting Sands Inn's sewer grate),
/// and the state has to be the same, or the second use can never take the transition.
/// </summary>
public static class PlaceableAnimations
{
    /// <summary>ANIMATION_PLACEABLE_OPEN.</summary>
    public const int Open = 202;
    /// <summary>ANIMATION_PLACEABLE_CLOSE.</summary>
    public const int Close = 203;

    /// <summary>
    /// Applies the state the clip represents to a placeable (open/closed); other objects and other clips are left
    /// alone. OnOpen/OnClosed are not raised: the engine only changes the animation state here, like the original
    /// (the stock scripts drive those transitions themselves).
    /// </summary>
    public static bool Apply(World world, GameObject owner, int animation)
    {
        if (owner is not Placeable p || p.IsDestroyed) return false;
        bool open;
        if (animation == Open) open = true;
        else if (animation == Close) open = false;
        else return false;
        if (open == p.IsOpen) return false;
        p.IsOpen = open;
        world.MarkChanged(p);
        return true;
    }
}
