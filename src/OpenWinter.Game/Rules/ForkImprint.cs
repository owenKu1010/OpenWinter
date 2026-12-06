using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The prismatic golem's moral imprint (MM3, request 440): "though without intelligence, the golem was imprinted with its maker's morality when it was made. Given
/// an order that conflicts with its imprint, it stops serving its controller, whether or not the maker's morality has changed since". A blueprint with the creature
/// integer OW_MORAL_IMPRINT (the prismatic golem's, or a construct made as <c>prismatic</c>) takes the imprint when it is made: OW_IMPRINT_GE the maker's way (1 good,
/// -1 evil, 0 neither; a creature's good-evil score of 70 and over is good, 30 and under evil). An order to attack a creature of the imprint's own kind that is no enemy of it
/// (the maker's morality would not have it struck) breaks the service: the golem is let go as the faction it started as, the controller is told, and the attack is not made.
/// </summary>
public static class ForkImprint
{
    public const string ImprintLocal = "OW_MORAL_IMPRINT", WayLocal = "OW_IMPRINT_GE";

    /// <summary>A construct is made: when it carries an imprint, it takes its maker's morality now.</summary>
    public static void Take(World w, Creature golem, Creature maker, bool prismatic = false)
    {
        if (!prismatic && golem.Locals.Ints.GetValueOrDefault(ImprintLocal) == 0) return;
        int way = maker.GoodEvil >= 70 ? 1 : maker.GoodEvil <= 30 ? -1 : 0;
        golem.Locals.Ints[ImprintLocal] = 1; golem.Locals.Touch(ImprintLocal);
        golem.Locals.Ints[WayLocal] = way; golem.Locals.Touch(WayLocal);
    }

    /// <summary>Whether striking the target goes against the golem's imprint.</summary>
    public static bool Conflicts(World w, Creature golem, GameObject target)
    {
        if (golem.Locals.Ints.GetValueOrDefault(ImprintLocal) == 0 || target is not Creature c || c.IsDead || c == golem) return false;
        int way = golem.Locals.Ints.GetValueOrDefault(WayLocal);
        if (way == 0 || w.Factions.IsEnemyOf(golem, c)) return false;
        return way > 0 ? c.GoodEvil >= 70 : c.GoodEvil <= 30;
    }

    /// <summary>An attack order for the golem: true (and the service ended) when it conflicts with the imprint, and the attack is not to be made.</summary>
    public static bool Refuse(World w, GameObject self, GameObject target)
    {
        if (self is not Creature golem || !Conflicts(w, golem, target)) return false;
        if (w.Get<Creature>(golem.Master) is { } master)
        {
            AssociateService.Remove(w, master, golem);
            w.Output?.SendMessage(master, $"{golem.Name.Resolve(w.Resources.Talk)} will not strike a creature its maker's morals would spare, and serves you no more.");
        }
        return true;
    }
}
