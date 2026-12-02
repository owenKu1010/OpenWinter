using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Nonlethal damage (3.5): it adds up beside hit points and never kills. When it equals the creature's current hit points the
/// creature is staggered (here: slowed); when it is more, the creature falls unconscious. It wears off by one point per hit die
/// each game hour, healing removes as much of it as it heals, and rest removes it all.
/// </summary>
public static class Nonlethal
{
    public const string Local = "OW_NONLETHAL";
    /// <summary>The tag of a damage effect that counts as nonlethal.</summary>
    public const string DamageTag = "OW_NONLETHAL";
    const string StaggerTag = "OW_NL_STAGGER", DownTag = "OW_NL_DOWN", Ticking = "OW_NL_TICKING";

    public static int Of(Creature c) => c.Locals.Ints.GetValueOrDefault(Local);

    public static void Add(World w, Creature c, int amount)
    {
        if (amount <= 0 || ForkUndeadTraits.Has(c, ForkUndeadTraits.NonlethalDamage)) return;   // 接口 222
        Set(w, c, Of(c) + amount);
        if (c.Locals.Ints.GetValueOrDefault(Ticking) == 0) Tick(w, c.Id);
    }

    public static void Reduce(World w, Creature c, int amount)
    {
        if (amount > 0 && Of(c) > 0) Set(w, c, Math.Max(0, Of(c) - amount));
    }

    public static void Clear(World w, Creature c)
    {
        if (Of(c) > 0) Set(w, c, 0);
    }

    static void Set(World w, Creature c, int value)
    {
        if (value > 0) c.Locals.Ints[Local] = value;
        else c.Locals.Ints.Remove(Local);
        c.Locals.Touch(Local);
        Refresh(w, c);
    }

    /// <summary>Puts the creature in the state its nonlethal total calls for (again after its hit points change).</summary>
    public static void Refresh(World w, Creature c)
    {
        if (c.IsDead) return;
        int total = Of(c), hp = HitPoints.Current(c);
        bool down = total > 0 && total > hp, staggered = !down && total > 0 && total == hp;
        var fx = w.System<EffectSystem>();
        var k = EffectConstants.Of(w);
        void Keep(string tag, bool wanted, string type)
        {
            bool has = c.Effects.Any(e => e.Tag == tag);
            if (wanted && !has)
                fx.Apply(new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = c.Id, Tag = tag }, k.Permanent, c, 0);
            else if (!wanted && has) fx.RemoveWhere(c, e => e.Tag == tag);
        }
        Keep(DownTag, down, "CUTSCENE_PARALYZE");
        Keep(StaggerTag, staggered, "SLOW");
        if (down && !c.IsPC) { ActionQueues.Clear(w, c); w.System<Combat.CombatSystem>().Stop(c); }
    }

    static void Tick(World w, uint id)
    {
        if (w.Get<Creature>(id) is not { } c || Of(c) <= 0)
        {
            w.Get<Creature>(id)?.Locals.Ints.Remove(Ticking);
            return;
        }
        c.Locals.Ints[Ticking] = 1;
        w.After(w.Clock.HourMs / 1000f, () =>
        {
            if (w.Get<Creature>(id) is { } who)
            {
                if (!ForkPlaneTraits.Timeless(w, who)) Reduce(w, who, Math.Max(1, who.TotalLevel));
                who.Locals.Ints.Remove(Ticking);
                if (Of(who) > 0) Tick(w, id);
            }
        });
    }
}
