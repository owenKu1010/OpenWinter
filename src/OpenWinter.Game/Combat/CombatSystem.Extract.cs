using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Extract (request 513; MM p.187 mind flayer, "Improved Grab" and "Extract"). A creature with the local int
/// <see cref="ExtractLocal"/> = n (a mind flayer's 4: the tentacles that must be on the head) that grabs someone in the
/// tabletop grapple has its first tentacle attached to the head. After that, on its first choice of every round (left to
/// Auto, as with Swallow Whole) it makes a grapple check at +2 for each tentacle attached: a win attaches one more; with
/// all n attached the win draws out the brain and the target dies at once. Not killed (the check is won to no effect):
/// constructs, elementals, oozes, plants and undead, creatures with no head, and those with two or more (the local int
/// <see cref="HeadsLocal"/> of the target: 0 none, 2 and more many; unset one). The count is gone when the grapple ends.
/// OW_Extract does one such attempt for a script or a player's menu; OW_ON_GRAPPLE_ACTION ("extract") may stop it, as
/// Mind Blank or a Chaos Shield would. Tabletop only.
/// </summary>
public sealed partial class CombatSystem
{
    public const string ExtractLocal = "OW_EXTRACT", HeadsLocal = "OW_HEADS";
    public const int ExtractNone = 0, ExtractAttachedOne = 1, ExtractFailed = 2, ExtractKilled = 3, ExtractNoEffect = 4, ExtractStopped = 5;

    /// <summary>How many of its tentacles <paramref name="c"/> has on the head of the one it holds (0 when none or not grappling).</summary>
    public int ExtractCount(Creature c) => _grapples.TryGetValue(c.Id, out var g) ? g.Attached : 0;

    /// <summary>True for a target whose brain can't be drawn out.</summary>
    bool ExtractImmune(Creature foe)
    {
        if (foe.Locals.Ints.TryGetValue(HeadsLocal, out int heads) && heads != 1) return true;
        return CreatureRules.CreatureType(_world, foe) is "Construct" or "Elemental" or "Ooze" or "Plant" or "Undead";
    }

    /// <summary>
    /// One attempt of <paramref name="c"/> on <paramref name="foe"/>, the one it holds: 0 not possible (no OW_EXTRACT, not
    /// holding it by the tabletop grapple), 1 one more tentacle attached, 2 the check lost, 3 the brain drawn and
    /// <paramref name="foe"/> dead, 4 won but without effect (immune), 5 stopped by an event subscriber.
    /// </summary>
    public int Extract(Creature c, Creature foe, int penalty = 0)
    {
        int need = c.Locals.Ints.GetValueOrDefault(ExtractLocal);
        if (need <= 0 || !GrappleReplaced || !_grapples.TryGetValue(c.Id, out var g) || !g.Partners.GetValueOrDefault(foe.Id)
            || c.IsDead || foe.IsDead || HitPoints.IsDead(foe) || g.AttachedTo != foe.Id) return ExtractNone;
        var ev = GrappleEvent("OW_ON_GRAPPLE_ACTION", c, foe)?.Add("ACTION", "extract");
        if (ev?.Before() == true) return ExtractStopped;
        int result;
        if (!GrappleCheck(c, foe, penalty, 2 * g.Attached, out int mine, out int theirs))
        {
            TellBoth(c, foe, $"Grapple: the tentacles lose their grip ({mine} vs. {theirs}).");
            result = ExtractFailed;
        }
        else if (g.Attached < need)
        {
            g.Attached++;
            TellBoth(c, foe, $"Grapple: another tentacle attaches ({g.Attached} of {need}).");
            result = ExtractAttachedOne;
        }
        else if (ExtractImmune(foe))
        {
            TellBoth(c, foe, "Grapple: the brain cannot be drawn out.");
            result = ExtractNoEffect;
        }
        else
        {
            TellBoth(c, foe, "Grapple: the brain is drawn out.");
            HitPoints.Kill(_world, foe, c.Id);
            result = ExtractKilled;
        }
        ev?.After();
        return result;
    }

    /// <summary>The first choice of a round (Auto) of a creature that has a tentacle on its prey: one attempt. False when it doesn't try.</summary>
    bool TryExtract(Creature c, Creature foe, int penalty) =>
        _grapples.TryGetValue(c.Id, out var g) && g.AttachedTo == foe.Id && Extract(c, foe, penalty) != ExtractNone;
}
