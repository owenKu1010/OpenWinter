using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Bleeding wounds (request 557). A wound is a permanent effect on the target (tag <see cref="Tag"/>, a REGENERATE-type effect whose integer 0
/// is the hit points it costs) that takes those points from it every round (6 seconds) until it is stopped. Wounds stack: each one has its
/// own number. Stopped by a Heal check of 10 (the Heal skill on the target) or by any healing effect (a cure spell, a potion): all the wounds
/// end. A creature immune to critical hits does not bleed, nor does a dead one. The loss ignores damage reduction and resistance.
/// </summary>
public static class ForkWound
{
    public const string Tag = "OW_WOUND";
    public const int HealDc = 10;

    /// <summary>Opens a wound of <paramref name="amount"/> points a round; false when the target can't bleed.</summary>
    public static bool Start(World w, Creature target, uint source, int amount)
    {
        if (amount <= 0 || target.IsDead || target.IsDestroyed || CreatureRules.IsImmune(w, target, NwRules.ImmunityCriticalHit, w.Get(source))) return false;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Regenerate, SubType = k.Extraordinary, Creator = source, Tag = Tag, SpellId = -1 };
        e.Ints[0] = amount;
        e.Floats[0] = World.HeartbeatInterval;
        w.System<EffectSystem>().Apply(e, k.Permanent, target, 0);
        return target.Effects.Contains(e) || Total(target) > 0;
    }

    /// <summary>The points a round the target is losing.</summary>
    public static int Total(GameObject target) => target.Effects.Where(e => e.Tag == Tag).Sum(e => e.Ints[0]);

    /// <summary>Stops every wound; how many ended.</summary>
    public static int Stop(World w, GameObject target) => Total(target) == 0 ? 0 : w.System<EffectSystem>().RemoveWhere(target, e => e.Tag == Tag);

    /// <summary>A wound's round: its points off the target.</summary>
    public static void Bleed(World w, GameObject target, Effect wound) =>
        HitPoints.Damage(w, target, wound.Creator, new Dictionary<int, int> { [Combat.CombatK.DamageMagical] = wound.Ints[0] }, ignoreReductions: true);
}
