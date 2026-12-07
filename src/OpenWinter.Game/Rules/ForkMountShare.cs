using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 737 (PHB, the paladin's special mount; tabletop rules): a mount that <see cref="ForkFollowers.CallMount"/> called shares
/// its master's spells ("you" spells reach it while it is within 5 feet or ridden, and end when it isn't; the master may put one on
/// it instead) and saves with the higher of its own and its master's base save bonus.
/// </summary>
public static class ForkMountShare
{
    /// <summary>The master of a special mount, null for any other creature.</summary>
    public static Creature? MasterOf(World w, Creature mount) =>
        mount.Locals.Strings.Count > 0 && mount.Locals.Strings.GetValueOrDefault(ForkFollowers.KindLocal) == "Mount"
        && w.Get(mount.Master) is Creature master && ForkRaceGaps.Tabletop(w) ? master : null;

    public static Creature? MountOf(World w, Creature master) =>
        w.AllObjects.OfType<Creature>().FirstOrDefault(x => x.Master == master.Id && !x.IsDead && !x.IsDestroyed && MasterOf(w, x) == master);

    /// <summary>Ridden, or within 5 feet.</summary>
    public static bool Together(World w, Creature master, Creature mount) =>
        w.System<ForkMountSystem>().MountOf(master) == mount
        || mount.Area != null && mount.Area == master.Area && Vector3.Distance(mount.Position, master.Position) <= ForkCompanion.Touch;

    /// <summary>A spell the master casts on themself takes effect on the mount too. Called once it has gone off on the caster.</summary>
    public static void Share(World w, Creature caster, SpellCastInfo info, int spell, int feat)
    {
        if (info.Target != caster.Id || feat >= 0 || !ForkRaceGaps.Tabletop(w) || SpellTable.UserType(w, spell) != 1) return;
        if (caster.Locals.Ints.GetValueOrDefault(ForkCompanion.ShareOffLocal) != 0) return;
        if (MountOf(w, caster) is not { } mount || !Together(w, caster, mount)) return;
        var again = info.Copy();
        again.Target = mount.Id;
        again.TargetLocation = mount.Location;
        using (ForkStack.AsRaceScope(mount, caster.Race))
            w.System<SpellSystem>().RunImpact(caster, again);
        ForkCompanion.MarkShared(mount, caster, spell);
    }
}
