using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The book's epic spells that wait on a blow (<see cref="ForkEpicBookSpells"/>): Safe Time, Peripety and Kinetic Control.
/// Each is an effect on the creature, so it ends with its duration or a dispelling; what it has left is a local.
/// </summary>
public static class ForkEpicShields
{
    public const string SafeTime = "OW_EPIC_SAFETIME", Safe = "OW_EPIC_SAFE", Peripety = "OW_EPIC_PERIPETY", Kinetic = "OW_EPIC_KINETIC";
    public const int SafeTrigger = 50, Reflections = 5, PerBlow = 20, Most = 150;

    /// <summary>Puts one of them on the creature. Permanent when <paramref name="seconds"/> is 0.</summary>
    public static void Raise(World w, Creature on, string tag, float seconds, uint creator)
    {
        var k = EffectConstants.Of(w);
        Drop(w, on, tag);
        var e = new Effect { Type = k["EFFECT_TYPE_VISUALEFFECT"], SubType = k.Magical, Creator = creator, SpellId = -1, Tag = tag };
        w.System<EffectSystem>().Apply(e, seconds > 0 ? k.Temporary : k.Permanent, on, seconds);
        if (tag == Peripety) on.Locals.Ints[Peripety] = Reflections;
        if (tag == Kinetic) on.Locals.Ints.Remove(Kinetic);
    }

    static bool Has(Creature c, string tag) => c.Effects.Any(e => e.Tag == tag);

    static void Drop(World w, Creature c, string tag)
    {
        foreach (var e in c.Effects.Where(e => e.Tag == tag).ToList()) w.System<EffectSystem>().Remove(c, e);
    }

    static bool Physical(int type) => type is 1 or 2 or 4 or 4096;   // 4096: a weapon's base damage

    /// <summary>What of the damage (after defences) still reaches the target.</summary>
    public static Dictionary<int, int> Filter(World w, Creature target, uint damager, Dictionary<int, int> dealt, bool ranged, bool combat)
    {
        // A held stroke of Kinetic Control goes out with its caster's next blow in melee.
        if (combat && !ranged && damager != target.Id && w.Get(damager) is Creature striker && Has(striker, Kinetic)
            && striker.Locals.Ints.GetValueOrDefault(Kinetic) is > 0 and var held)
        {
            striker.Locals.Ints.Remove(Kinetic);
            dealt = new Dictionary<int, int>(dealt);
            dealt[8] = dealt.GetValueOrDefault(8) + held;
        }
        if (target.Effects.Count == 0) return dealt;
        if (Has(target, Safe)) return [];
        int total = dealt.Values.Where(v => v > 0).Sum();
        if (total >= SafeTrigger && Has(target, SafeTime))
        {
            // Into the still time stream for a round: this blow and all others miss, and so does the round.
            Drop(w, target, SafeTime);
            Raise(w, target, Safe, 6f, damager);
            var k = EffectConstants.Of(w);
            var still = new Effect { Type = k["EFFECT_TYPE_CUTSCENE_PARALYZE"], SubType = k.Magical, Creator = target.Id, SpellId = -1, Tag = Safe };
            still.Ints[0] = 20;
            w.System<EffectSystem>().Apply(still, k.Temporary, target, 6f);
            return [];
        }
        if (ranged && total > 0 && damager != target.Id && w.Get(damager) is Creature archer && Has(target, Peripety)
            && target.Locals.Ints.GetValueOrDefault(Peripety) is > 0 and var left)
        {
            if (left == 1) { target.Locals.Ints.Remove(Peripety); Drop(w, target, Peripety); }
            else target.Locals.Ints[Peripety] = left - 1;
            HitPoints.Damage(w, archer, target.Id, total, 2);
            return [];
        }
        if (combat && Has(target, Kinetic))
        {
            var rest = new Dictionary<int, int>(dealt);
            int taken = 0;
            foreach (var (type, amount) in dealt)
                if (Physical(type) && amount > 0)
                {
                    int soak = Math.Min(PerBlow, amount);
                    rest[type] = amount - soak;
                    taken += soak;
                }
            int stored = target.Locals.Ints.GetValueOrDefault(Kinetic) + taken;
            if (stored >= Most)
            {
                // Not let out in time: all of it goes into the caster.
                target.Locals.Ints.Remove(Kinetic);
                Drop(w, target, Kinetic);
                rest[8] = rest.GetValueOrDefault(8) + Most;
            }
            else if (taken > 0) target.Locals.Ints[Kinetic] = stored;
            return rest;
        }
        return dealt;
    }
}
