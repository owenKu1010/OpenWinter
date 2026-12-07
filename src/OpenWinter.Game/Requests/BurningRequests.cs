using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>Request 714: the radial's "put out the fire" for one's own character or companion (<see cref="ForkBurning.Douse"/>).</summary>
static class BurningRequests
{
    /// <summary>The player's own character or an associate of hers.</summary>
    public static bool Own(Creature player, Creature target) =>
        !target.IsDestroyed && (target == player || target.Master == player.Id && target.AssociateType != 0);

    [ClientRequest("douse")]
    static void Douse(Request r)
    {
        var target = r.Element("target") == null ? r.Player : r.Obj<Creature>("target");
        if (target == null || !Own(r.Player, target) || target.IsDead || Combat.CombatVision.Helpless(target)) return;
        if (r.World.System<ForkBurning>().Douse(target) == ForkBurning.NoMoveAction)
            r.World.Output?.SendMessage(r.Player, "这一轮的动作已经用掉了。");
    }
}
