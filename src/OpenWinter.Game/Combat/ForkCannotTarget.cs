using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Request 721 (the blood of Vecna's aura of mystery, MM5): one creature can see another but, for a while, can't attack
/// it, cast at it or use anything on it. Areas of effect still catch it. The mark is an effect on the one barred, made by
/// the one it can't target, so it ends with its duration and is saved with it. Tabletop rules or not, as the script says.
/// </summary>
public static class ForkCannotTarget
{
    public const string Tag = "OW_CANNOT_TARGET";
    public const string Refusal = "You can't make it your target.";

    public static bool Barred(GameObject? target, GameObject who) =>
        target != null && target != who && who.Effects.Count > 0 && who.Effects.Any(e => e.Tag == Tag && e.Creator == target.Id);

    /// <summary>Bars <paramref name="who"/> from <paramref name="whom"/> for that long (0 or less: lifts the bar).</summary>
    public static bool Set(World w, Creature who, GameObject whom, float seconds)
    {
        if (who == whom) return false;
        var effects = w.System<EffectSystem>();
        effects.RemoveWhere(who, e => e.Tag == Tag && e.Creator == whom.Id);
        if (seconds <= 0) return true;
        var k = EffectConstants.Of(w);
        effects.Apply(new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Supernatural, Creator = whom.Id, SpellId = -1, Tag = Tag }, k.Temporary, who, seconds);
        if (w.System<CombatSystem>().TargetOf(who) == whom.Id) w.System<CombatSystem>().Stop(who, leaveCombat: false);
        return Barred(whom, who);
    }
}
