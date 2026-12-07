namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 518: a follower (a henchman, familiar, animal companion or psicrystal) that stays where it is. The creature int
/// <see cref="Local"/> (OW_STAY) at 1 makes its follow orders (ActionForceFollowObject) wait without moving; it is still its master's own
/// (a psicrystal still bonds, its master's powers can still go through it: <see cref="ForkSpellEmitter.LinkRange"/>). Set it to 0 to
/// have it follow again.
/// </summary>
public static class ForkStay
{
    public const string Local = "OW_STAY";
}
