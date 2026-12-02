using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 257: a psicrystal (XPH p.21-23), a creature a script bonds to its master (the script makes it a henchman or other
/// follower; this only knows the bond). Like a familiar it has its master's base attack bonus, the better of its own
/// and its master's base saves and skill ranks, and half its master's hit points; its natural armour and Intelligence
/// (6) go up by one every two of its master's manifester levels past the first two (XPH Table 2-4).
/// It can keep up its master's concentration (<see cref="Concentrate"/>): from then on hits on the psicrystal, not
/// the master, are what break it, and it ends when the psicrystal is dead or helpless (<see cref="ForkConcentration"/>).
/// Kept as locals on both (<see cref="Local"/> on the crystal, <see cref="MasterLocal"/> on the master).
/// </summary>
public static class ForkPsicrystal
{
    public const string Local = "OW_PSICRYSTAL_OF", MasterLocal = "OW_PSICRYSTAL";

    /// <summary>Bonds <paramref name="crystal"/> to <paramref name="master"/> (null: breaks its bond). A master has one psicrystal: a new one ends the old's bond.</summary>
    public static bool Bond(World w, Creature crystal, Creature? master)
    {
        if (crystal == master) return false;
        if (MasterOf(w, crystal) is { } old) old.Locals.Objects.Remove(MasterLocal);
        crystal.Locals.Objects.Remove(Local);
        if (master != null)
        {
            if (Of(w, master) is { } before) before.Locals.Objects.Remove(Local);
            crystal.Locals.Objects[Local] = master.Id;
            master.Locals.Objects[MasterLocal] = crystal.Id;
        }
        int was = crystal.MaxHitPoints;
        CreatureRules.SyncHitPoints(w, crystal);
        if (master != null && was <= 0) crystal.CurrentHitPoints = crystal.MaxHitPoints;
        w.MarkChanged(crystal);
        return true;
    }

    /// <summary>The master of a psicrystal; null for any other creature (or one whose master is gone).</summary>
    public static Creature? MasterOf(World w, Creature c) =>
        c.Locals.Objects.TryGetValue(Local, out uint id) && w.Get(id) is Creature { IsDestroyed: false } m && m != c ? m : null;

    /// <summary>The master's psicrystal, alive; null when it has none.</summary>
    public static Creature? Of(World w, Creature master) =>
        master.Locals.Objects.TryGetValue(MasterLocal, out uint id) && w.Get(id) is Creature { IsDestroyed: false, IsDead: false } c
        && c.Locals.Objects.GetValueOrDefault(Local) == master.Id ? c : null;

    static int Steps(World w, Creature master) => Math.Max(0, (ForkPsionics.HighestManifesterLevel(w, master) - 1) / 2);

    public static int NaturalArmor(World w, Creature c) => MasterOf(w, c) is { } m ? Steps(w, m) : 0;

    public static int Intelligence(World w, Creature c, int own) => MasterOf(w, c) is { } m ? Math.Max(own, 6 + Steps(w, m)) : own;

    /// <summary>The psicrystal takes over what its master keeps up by concentration. False: no psicrystal, or nothing kept up.</summary>
    public static bool Concentrate(World w, Creature master) =>
        Of(w, master) is { } crystal && ForkConcentration.TakeOver(w, crystal, master);
}
