using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 287: one observer that can't perceive one creature (XPH cloud mind: every awareness of the manifester is
/// erased from the subject's mind). While an effect marked with that creature (<see cref="Effect.UnawareOf"/>) is on
/// the observer, none of its senses reaches it (sight, hearing, blindsense, blindsight, scent, tremorsense, shared
/// eyes, being in one party): it leaves the observer's perception at once with the usual "inaudible" and "vanished",
/// the observer can't attack it or cast at it, a player observer isn't shown it or what it says. Everyone else
/// perceives it as before, and areas of effect still catch it. It ends with the effect (duration, dispel,
/// RemoveEffect), and is saved with it. Both rule sets.
/// </summary>
public static class ForkUnaware
{
    /// <summary>Whether the observer holds an effect that hides this creature from it.</summary>
    public static bool Of(Creature observer, GameObject thing) => Of(observer, thing.Id);

    public static bool Of(Creature observer, uint thing)
    {
        if (observer.Effects.Count == 0 || thing == GameObject.InvalidId || thing == observer.Id) return false;
        foreach (var e in Society.PerceptionSystem.Effects(observer))
            if (e.UnawareOf == thing) return true;
        return false;
    }

    /// <summary>An effect landed: the creature it hides is dropped from the holder's perception now.</summary>
    public static void Applied(World w, Effect e, GameObject target)
    {
        if (e.UnawareOf == GameObject.InvalidId || e.UnawareOf == target.Id || target is not Creature c || c.IsDestroyed) return;
        w.System<Society.PerceptionSystem>().Forget(c, e.UnawareOf);
        w.MarkChanged(c);
        if (w.Get(e.UnawareOf) is { } hidden) w.MarkChanged(hidden);
    }

    /// <summary>A copy of <paramref name="e"/> whose holder can't perceive <paramref name="unseen"/> (InvalidId: unmarked again).</summary>
    public static Effect Mark(Effect e, uint unseen)
    {
        var copy = e.Copy();
        copy.UnawareOf = unseen;
        foreach (var leaf in copy.Linked) leaf.UnawareOf = unseen;
        return copy;
    }

    /// <summary>MarkUnaware (push the effect, the creature to hide; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "MarkUnaware")]
    static void MarkCall(Nwnx.NwnxCall n)
    {
        uint unseen = n.PopObjectId();
        var e = n.PopEffect() ?? new Effect();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Mark(e, unseen)));
        n.Push(1);
    }
}
