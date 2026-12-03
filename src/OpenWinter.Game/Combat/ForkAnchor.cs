using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Holding its ground (request 295; Expanded Psionics Handbook "Immovability"): a creature with the local int
/// <see cref="Local"/> not 0 is moved by someone else only after an opposed Strength check, with
/// <see cref="BonusLocal"/> on its side; telekinesis and the like never move it. Asked by the bull rush, Awesome Blow,
/// a grapple being moved or walked off with, a Move Earth fling, and by scripts (OW_MayBeMoved) before a push of their
/// own. Both rule sets.
/// </summary>
public sealed partial class CombatSystem
{
    public const string AnchoredLocal = "OW_ANCHORED", AnchorBonusLocal = "OW_ANCHOR_BONUS";

    public static bool Anchored(Creature c) => c.Locals.Ints.GetValueOrDefault(AnchoredLocal) != 0;

    /// <summary>
    /// True when <paramref name="target"/> may be moved by <paramref name="mover"/> (null: no creature does it, only
    /// <paramref name="bonus"/> counts). A creature that isn't anchored, or moves itself, always may. Rolls the check
    /// and tells both sides when it holds.
    /// </summary>
    public bool MayBeMoved(Creature target, Creature? mover, bool telekinetic = false, int bonus = 0)
    {
        if (mover == target || !Anchored(target)) return true;
        string said = "Anchored: it can't be moved.";
        if (!telekinetic)
        {
            int push = bonus + (mover == null ? 0 : StrengthCheck(mover));
            int hold = StrengthCheck(target) + target.Locals.Ints.GetValueOrDefault(AnchorBonusLocal);
            if (WinsOpposed(push, hold, out int mine, out int theirs)) return true;
            said = $"Anchored: it holds its ground ({mine} vs. {theirs}).";
        }
        if (mover != null) TellBoth(mover, target, said);
        else ForkManeuvers.Tell(_world, target, said);
        return false;
    }

    int StrengthCheck(Creature c) =>
        CreatureRules.AbilityModifier(_world, c, NwRules.AbilityStr) + ForkClassRules.AbilityCheck(_world, c, NwRules.AbilityStr, rolled: true);
}
