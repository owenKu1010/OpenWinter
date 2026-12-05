using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Command Plants' second use for scripts (request 415 item 6; <see cref="ForkPlantsSystem"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// AnimatePlant (push the plant - a plant creature or a plant placeable -, the seconds, the master, the creature blueprint a
    /// placeable becomes, the leash in metres (0 none), the most hit dice (0 no limit); pops the status, then the commanded
    /// creature: 1 done, 2 not a plant, -1 bad target or master, -3 too many hit dice, -4 no blueprint for a placeable,
    /// -6 a creature already in someone's service).
    /// </summary>
    [NwnxFunc("OpenWinter", "AnimatePlant")]
    static void AnimatePlant(NwnxCall n)
    {
        int maxHd = n.PopInt();
        float leash = n.PopFloat();
        string resref = n.PopString();
        var master = n.PopObject<Creature>();
        float seconds = n.PopFloat();
        var target = n.PopObject<GameObject>();
        if (target == null || master == null) { n.PushObject(GameObject.InvalidId); n.Push(ForkPlantsSystem.BadTarget); return; }
        var (status, plant) = n.World.System<ForkPlantsSystem>().Animate(target, seconds, master, resref, leash, maxHd);
        n.PushObject(plant?.Id ?? GameObject.InvalidId);
        n.Push(status);
    }

    /// <summary>PlantRest (push the commanded plant; pops 1 it is a plant again, 2 it was not animated).</summary>
    [NwnxFunc("OpenWinter", "PlantRest")]
    static void PlantRest(NwnxCall n) => n.Push(n.World.System<ForkPlantsSystem>().End(n.PopObject<GameObject>()) ? 1 : 2);

    /// <summary>PlantLeft (push the creature; pops the seconds it stays animated, 0 when it isn't).</summary>
    [NwnxFunc("OpenWinter", "PlantLeft")]
    static void PlantLeft(NwnxCall n) => n.Push(ForkPlantsSystem.Left(n.PopObject<GameObject>()));

    /// <summary>IsPlantObject (push the object; pops 1 a plant creature or a plant-shaped placeable, 2 not).</summary>
    [NwnxFunc("OpenWinter", "IsPlantObject")]
    static void IsPlantObject(NwnxCall n) => n.Push(n.PopObject<GameObject>() is { } o && ForkPlantsSystem.IsPlant(n.World, o) ? 1 : 2);
}
