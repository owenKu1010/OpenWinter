using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Cloud walking (request 446; MM silver dragon, Su "tread on clouds or fog as though on solid ground"; tabletop rules only). A creature whose local int
/// <see cref="Local"/> is 1 (it may be switched off and on at will, set by fork_form Specials or a blueprint) is not in a cloud or fog area of effect: its
/// enter, exit and heartbeat scripts never see it, so it takes none of what they do (the damage of a stinking or death cloud, the slow of a solid fog, the
/// concealment, the sleep of a fog). It stands on the cloud as ground: while it is inside one, <see cref="CreatureRules.FlyHeight"/> is a foot above the
/// ground, so it crosses the pit, the water or the lava under it (and stands up on it again when the cloud goes).
/// Which area of effects are clouds: the optional column Cloud of vfx_persistent.2da (1 yes, 0 no), else a row whose Label has FOG, CLOUD, MIST or SMOKE in it
/// (VFX_PER_FOGSTINK, AOE_PER_SOLID_FOG, VFX_PER_OBSCURING_MIST, INVOKE_AOE_CHILLFOG ...). Nothing else is touched: walls, grease, web and the like still hold it.
/// </summary>
public static class ForkCloudWalk
{
    public const string Local = "OW_CLOUD_WALK", Column = "Cloud";
    static readonly string[] Words = ["FOG", "CLOUD", "MIST", "SMOKE"];

    public static bool Walks(World w, Creature c) => c.Locals.Ints.GetValueOrDefault(Local) != 0 && ForkRaceGaps.Tabletop(w);

    /// <summary>Whether the area of effect is a cloud or fog.</summary>
    public static bool IsCloud(World w, AreaOfEffect aoe)
    {
        var table = w.Resources.TwoDA("vfx_persistent");
        if (aoe.AoeId < 0 || aoe.AoeId >= table.RowCount) return false;
        string own = table.Get(aoe.AoeId, Column);
        if (own.Length > 0 && int.TryParse(own, out int v)) return v != 0;
        string label = table.Get(aoe.AoeId, "LABEL");
        foreach (var word in Words) if (label.Contains(word, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>
    /// The concealment a cloud walker still has from the fog it stands in (MM silver dragon: it treads on the cloud, but it is in it to the eye, so it is hidden as anyone there is):
    /// 20 percent in a fog or mist, 50 in a solid or acid fog; the stinking, death and other poisonous clouds hide nothing the creature has. Zero for one that is not walking on a cloud.
    /// </summary>
    public static int Cover(World w, Creature c)
    {
        if (c.CloudsUnder <= 0 || !Walks(w, c) || c.Area == null) return 0;
        int best = 0;
        var table = w.Resources.TwoDA("vfx_persistent");
        foreach (var aoe in c.Area.Objects.OfType<AreaOfEffect>())
        {
            if (!aoe.CloudWalkers.Contains(c.Id) || aoe.AoeId < 0 || aoe.AoeId >= table.RowCount) continue;
            string label = table.Get(aoe.AoeId, "LABEL").ToUpperInvariant();
            if (label.Contains("STINK") || label.Contains("DEATH") || label.Contains("CAUSTIC") || label.Contains("POISON")) continue;
            if (label.Contains("SOLID") || label.Contains("ACID")) best = Math.Max(best, 50);
            else if (label.Contains("FOG") || label.Contains("MIST")) best = Math.Max(best, 20);
        }
        return best;
    }

    /// <summary>The creature stands on a cloud right now (it walks on clouds, and one is under it).</summary>
    public static bool Standing(Creature c) => c.CloudsUnder > 0 && c.Locals.Ints.GetValueOrDefault(Local) != 0 && !c.IsDead;

    /// <summary>
    /// The area of effect's membership pass asks it for each creature: true when the creature walks on this cloud, so that it is left out of it. <paramref name="on"/>
    /// is whether it is inside the shape.
    /// </summary>
    public static bool Treads(World w, AreaOfEffect aoe, Creature c, bool on)
    {
        if (!Walks(w, c) || !IsCloud(w, aoe)) return false;
        if (on ? aoe.CloudWalkers.Add(c.Id) : aoe.CloudWalkers.Remove(c.Id)) c.CloudsUnder += on ? 1 : -1;
        return true;
    }

    /// <summary>Those that are not there any more (left the area, died out of it) or no longer walk on clouds are taken off.</summary>
    public static void Settle(World w, AreaOfEffect aoe, HashSet<uint> present)
    {
        if (aoe.CloudWalkers.Count == 0) return;
        foreach (var id in aoe.CloudWalkers.ToList())
            if (!present.Contains(id) || w.Get(id) is not Creature c || !Walks(w, c)) Release(w, aoe, id);
    }

    /// <summary>All of them step off (the cloud is gone).</summary>
    public static void ReleaseAll(World w, AreaOfEffect aoe) { foreach (var id in aoe.CloudWalkers.ToList()) Release(w, aoe, id); }

    static void Release(World w, AreaOfEffect aoe, uint id)
    {
        aoe.CloudWalkers.Remove(id);
        if (w.Get(id) is Creature c && c.CloudsUnder > 0) c.CloudsUnder--;
    }
}
