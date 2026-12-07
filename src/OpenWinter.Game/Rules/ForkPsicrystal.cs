using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 257: a psicrystal (XPH p.21-23), a creature a script bonds to its master (the script makes it a henchman or other
/// follower; this only knows the bond). Like a familiar it has its master's base attack bonus, the better of its own
/// and its master's base saves and skill ranks, and half its master's hit points; its natural armour and Intelligence
/// (6) go up by one every two of its master's manifester levels past the first two (XPH Table 2-4).
/// It can keep up its master's concentration (<see cref="Concentrate"/>): from then on hits on the psicrystal, not
/// the master, are what break it, and it ends when the psicrystal is dead or helpless (<see cref="ForkConcentration"/>).
/// Kept as locals on both (<see cref="Local"/> on the crystal, <see cref="MasterLocal"/> on the master).
/// <para>
/// 接口 268: Share Powers (<see cref="Sharing"/>), Deliver Touch Powers (<see cref="BeforeCast"/>), the channel emitter
/// (<see cref="ChannelTag"/>), the master's languages for its telepathic speech, the places it sees
/// (<see cref="ForkPlaces.Entered"/>) and the second psionic focus it holds (<see cref="FocusFor"/>, XPH p.63).
/// What a psicrystal may do at which level is the module's script's to gate, except delivering touch powers.
/// </para>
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

    /// <summary>
    /// Request 548: the master's psicrystal while the two are still linked: alive, in the master's area, and within the link range (a mile,
    /// or its own OW_LINK_RANGE: <see cref="ForkSpellEmitter.LinkRange"/>), wherever it stays (OW_STAY). Null when there is none or it is out of reach.
    /// </summary>
    public static Creature? Linked(World w, Creature master)
    {
        if (Of(w, master) is not { } crystal || crystal.Area == null || crystal.Area != master.Area) return null;
        int range = ForkSpellEmitter.LinkRange(w, crystal, master) ?? ForkSpellEmitter.Mile;
        return System.Numerics.Vector2.Distance(new(crystal.Position.X, crystal.Position.Y), new(master.Position.X, master.Position.Y)) <= range ? crystal : null;
    }

    /// <summary>Request 548 (XPH p.22): the master goes to where its linked psicrystal is. 1 done, 0 no psicrystal linked.</summary>
    public static int JumpToLinked(World w, Creature master)
    {
        if (Linked(w, master) is not { } crystal) return 0;
        ActionQueues.Clear(w, master);
        Scripting.Functions.CommandFunctions.JumpToPoint(w, master, crystal.Location);
        return 1;
    }

    /// <summary>Improved Psicrystal and its further takings: each counts as a manifester level more for the psicrystal.</summary>
    public const int FeatImproved1 = 28055, FeatImproved3 = 28057;
    /// <summary>Master's local ints: 1 = personal powers are not shared; 1 = the psicrystal delivers touch powers.</summary>
    public const string NoShareLocal = "OW_PSICRYSTAL_NOSHARE", DeliverLocal = "OW_PSICRYSTAL_DELIVER";
    /// <summary>The psicrystal's local int: 1 = it is carried on its master, and so always adjacent.</summary>
    public const string CarriedLocal = "OW_PSICRYSTAL_CARRIED";
    /// <summary>An emitter of a master's own psicrystal with this tag needs no line from the master to it (Channel Power).</summary>
    public const string ChannelTag = "OW_PSICRYSTAL_CHANNEL";
    const int DeliverLevel = 3;

    /// <summary>The level the psicrystal's powers go by: its master's highest manifester level, one more per Improved Psicrystal.</summary>
    public static int Level(World w, Creature master)
    {
        int level = ForkPsionics.HighestManifesterLevel(w, master);
        for (int feat = FeatImproved1; feat <= FeatImproved3; feat++)
            if (CreatureRules.HasFeat(w, master, feat, ignoreUses: true)) level++;
        // taken again and again as one GAINMULTIPLE feat (request 774): each further time is one more
        return level + Math.Max(0, CreatureRules.FeatCount(w, master, FeatImproved1) - 1);
    }

    static int Steps(World w, Creature master) => Math.Max(0, (Level(w, master) - 1) / 2);

    /// <summary>Carried, or in the same area within 5 feet.</summary>
    public static bool Adjacent(Creature crystal, Creature master) =>
        crystal.Locals.Ints.GetValueOrDefault(CarriedLocal) != 0
        || crystal.Area != null && crystal.Area == master.Area && Vector3.Distance(crystal.Position, master.Position) <= ForkCompanion.Touch;

    /// <summary>The master's psicrystal when its psionic focus is within the master's reach (Psicrystal Containment); else null.</summary>
    public static Creature? FocusFor(World w, Creature master) =>
        Of(w, master) is { } crystal && ForkClassRules.PsionicallyFocused(crystal) && Adjacent(crystal, master) ? crystal : null;

    /// <summary>
    /// Share Powers (XPH p.22): called as a power is about to take effect; what to run once it has, or null when nothing
    /// is shared. The lasting effects a power the master manifests on themself puts on them also go on the adjacent
    /// psicrystal, whatever the crystal is immune to, and end when the two are no longer adjacent
    /// (<see cref="ForkCompanion.CheckShared"/>). An instantaneous power is not repeated.
    /// </summary>
    public static Action? Sharing(World w, Creature master, SpellCastInfo info)
    {
        if (info.Target != master.Id || master.Locals.Ints.GetValueOrDefault(NoShareLocal) != 0) return null;
        if (Of(w, master) is not { } crystal || !Adjacent(crystal, master)) return null;
        var had = master.Effects.Select(e => e.UniqueId).ToHashSet();
        int spell = info.SpellId;
        return () =>
        {
            if (ForkCompanion.CopyNew(w, master, crystal, master.Id, spell, had).Count > 0)
                ForkCompanion.MarkShared(crystal, master, spell);
        };
    }

    /// <summary>
    /// Deliver Touch Powers (XPH p.22): a power is starting (before <see cref="ForkSpellEmitter.Begin"/>). A master whose
    /// psicrystal is of 3rd level or more, who has asked for it and is adjacent to it as a touch power is manifested at
    /// another, makes the psicrystal the toucher, as a companion familiar is for spells (<see cref="ForkStack"/>).
    /// Manifesting any other power loses a charge the psicrystal still holds.
    /// </summary>
    public static void BeforeCast(World w, GameObject owner, int spell, GameObject? target)
    {
        if (owner is not Creature master || Of(w, master) is not { } crystal) return;
        if (ForkSpellEmitter.Get(w, master) is { Tag: ForkStack.DeliverTag } stale && stale.Emitter == crystal.Id)
            ForkSpellEmitter.Clear(w, master, ForkStack.DeliverTag);
        if (ForkSpellEmitter.Held(w, crystal) is { Tag: ForkStack.DeliverTag } c && c.Caster == master.Id) ForkSpellEmitter.Drop(w, crystal);
        if (master.Locals.Ints.GetValueOrDefault(DeliverLocal) == 0 || Level(w, master) < DeliverLevel) return;
        if (target == null || target == master || target == crystal || ForkSpellEmitter.Get(w, master) != null) return;
        if (!SpellTable.Table(w).Get(spell, "Range").Trim().Equals("T", StringComparison.OrdinalIgnoreCase)) return;
        if (!Adjacent(crystal, master) || crystal.Area == null || crystal.Area != master.Area) return;
        ForkSpellEmitter.Set(w, master, crystal, 1, 0, emitterSenses: true, ForkStack.DeliverTag);
    }

    public static int NaturalArmor(World w, Creature c) => MasterOf(w, c) is { } m ? Steps(w, m) : 0;

    public static int Intelligence(World w, Creature c, int own) => MasterOf(w, c) is { } m ? Math.Max(own, 6 + Steps(w, m)) : own;

    /// <summary>The psicrystal takes over what its master keeps up by concentration. False: no psicrystal, or nothing kept up.</summary>
    public static bool Concentrate(World w, Creature master) =>
        Of(w, master) is { } crystal && ForkConcentration.TakeOver(w, crystal, master);
}
