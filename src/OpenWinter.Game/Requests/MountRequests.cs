using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 459, batch 3 (the riding window): "mount" { target, mount } puts one of the player's own creatures (the player's
/// character or an associate of it) on a creature next to it, "dismount" { target } takes it off, "mount-info" { target } asks
/// what it rides and what it could ride. Answers the "mount" notify (subject: the target; data { target, mount, result, rider }),
/// result being the <see cref="ForkMountSystem"/> code (1 mounted, 0 the classic rules: the original's horse menu does it,
/// -1 can't, -2 not a size larger, -3 not next to it, -4 the area forbids it, -5 refused) or 10 when the target isn't the player's
/// own, 11 when there is no such mount. Tabletop rules (the riding of request 56); mounts that keep a creature's own turn.
/// </summary>
static class MountRequests
{
    public const string NotifyKind = "mount";
    public const int NotYours = 10, NoMount = 11, Dismounted = 2;

    static bool Own(Request r, Creature target) =>
        target == r.Player || target.Master == r.Player.Id && target.AssociateType != 0 && !target.IsDestroyed;

    static void Answer(Request r, Creature target, Creature? mount, int result) =>
        r.World.Output?.Notify(NotifyKind, target, new
        {
            target = target.Id,
            mount = (mount ?? r.World.System<ForkMountSystem>().MountOf(target))?.Id ?? GameObject.InvalidId,
            result,
            rider = mount != null ? r.World.System<ForkMountSystem>().RiderOf(mount)?.Id ?? GameObject.InvalidId : GameObject.InvalidId,
        }, r.Player);

    [ClientRequest("mount")]
    static void Mount(Request r)
    {
        if (r.Obj<Creature>("target") is not { } target) return;
        if (!Own(r, target)) { Answer(r, target, null, NotYours); return; }
        if (r.Obj<Creature>("mount") is not { } mount) { Answer(r, target, null, NoMount); return; }
        Answer(r, target, mount, r.World.System<ForkMountSystem>().Mount(target, mount));
    }

    [ClientRequest("dismount")]
    static void Dismount(Request r)
    {
        if (r.Obj<Creature>("target") is not { } target) return;
        if (!Own(r, target)) { Answer(r, target, null, NotYours); return; }
        var was = r.World.System<ForkMountSystem>().MountOf(target);
        bool off = r.World.System<ForkMountSystem>().Dismount(target);
        Answer(r, target, was, off ? Dismounted : 0);
    }

    [ClientRequest("mount-info")]
    static void Info(Request r)
    {
        if (r.Obj<Creature>("target") is not { } target) return;
        Answer(r, target, null, Own(r, target) ? 0 : NotYours);
    }
}
