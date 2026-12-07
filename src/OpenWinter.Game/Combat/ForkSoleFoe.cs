using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 719 item 2, the aleax's singular enemy (BoED; tabletop rules only): a creature with the object local
/// <see cref="Local"/> can be harmed by that one creature alone. Others' blows miss it, nothing else damages it, and their
/// death effects and hostile effects don't take. When it kills its enemy the script named by its string local
/// <see cref="WonLocal"/> runs, when its enemy kills it the one by <see cref="LostLocal"/>; OBJECT_SELF is the creature.
/// </summary>
public static class ForkSoleFoe
{
    public const string Local = "OW_SOLE_FOE";
    public const string WonLocal = "OW_SOLE_FOE_WON", LostLocal = "OW_SOLE_FOE_LOST";

    static uint Maker(World w, uint id) => w.Get(id) is AreaOfEffect cloud ? cloud.Creator : id;

    /// <summary>Whether <paramref name="source"/> is one that can't harm <paramref name="target"/>.</summary>
    public static bool Blocks(World w, GameObject target, uint source) =>
        target is Creature c && c.Locals.Objects.TryGetValue(Local, out var foe) && foe != GameObject.InvalidId
        && ForkClassRules.Pnp(w) && Maker(w, source) != foe;

    internal static void Died(World w, Creature victim, uint killer)
    {
        if (!ForkClassRules.Pnp(w)) return;
        uint by = Maker(w, killer);
        if (victim.Locals.Objects.TryGetValue(Local, out var foe) && foe == by) Run(w, victim, LostLocal);
        if (w.Get(by) is Creature hunter && hunter.Locals.Objects.TryGetValue(Local, out var mark) && mark == victim.Id) Run(w, hunter, WonLocal);
    }

    static void Run(World w, Creature c, string local)
    {
        if (c.Locals.Strings.GetValueOrDefault(local) is { Length: > 0 } script) w.After(0, () => w.Scripts?.Run(script, c.Id));
    }
}
