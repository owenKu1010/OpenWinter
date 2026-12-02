using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 153: an area of effect that soaks up damage from outside for everyone inside it, out of one shared pool
/// (Draconomicon p.97, the holy guardian's area holy shield: 30 ft radius, placed or carried along by a willing
/// creature or an unattended object, 10 points per class level shared by the whole shield). The pool rides on the
/// effect's fourth string as "OW_ABSORB:points" (next to 接口 140's OW_SHAPE and 142's OW_HIDE). Only damage whose
/// source stands outside the area is taken: those inside can strike out, and harm from within (or with no source)
/// passes. When the pool runs dry the area ends. Both rule sets alike.
/// </summary>
public static class ForkAreaShields
{
    public const string Mark = "OW_ABSORB:";

    /// <summary>Gives the area-of-effect parts of <paramref name="e"/> a shared pool of <paramref name="points"/>; null for none.</summary>
    public static Effect? Shield(Effect e, int points)
    {
        if (points <= 0) return null;
        ForkAreaShapes.SetToken(e, Mark, points.ToString(CultureInfo.InvariantCulture));
        return e;
    }

    /// <summary>Fills a new area-of-effect object's pool when its effect has one.</summary>
    public static void Apply(Effect e, AreaOfEffect aoe)
    {
        if (ForkAreaShapes.Token(e, Mark) is { } v && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > 0)
            aoe.AbsorbLeft = n;
    }

    /// <summary>
    /// Takes what a shield over <paramref name="target"/> soaks up out of <paramref name="dealt"/> (damage that got past
    /// its defences): the first shield it stands in whose pool isn't empty and that the damager stands outside of.
    /// Returns the points soaked up.
    /// </summary>
    public static int Absorb(World w, GameObject target, uint damager, Dictionary<int, int> dealt)
    {
        if (target.Area is not { } area || w.Get(damager) is not { } source || source.Area != area) return 0;
        int total = dealt.Values.Where(v => v > 0).Sum();
        if (total <= 0) return 0;
        foreach (var aoe in area.Objects.OfType<AreaOfEffect>().ToArray())
        {
            if (aoe.AbsorbLeft <= 0 || aoe.IsDestroyed || source == aoe || !aoe.Contains(target.Position) || aoe.Contains(source.Position)) continue;
            int take = Math.Min(total, aoe.AbsorbLeft);
            int left = take;
            foreach (var type in dealt.Keys.ToList())
            {
                if (left <= 0) break;
                int part = Math.Min(left, dealt[type]);
                if (part <= 0) continue;
                dealt[type] -= part;
                left -= part;
            }
            Spend(w, aoe, take);
            return take;
        }
        return 0;
    }

    /// <summary>Takes points out of the pool (keeping the host's effect in step for a save); at 0 the area ends.</summary>
    public static void Spend(World w, AreaOfEffect aoe, int points)
    {
        if (points <= 0 || aoe.AbsorbLeft <= 0) return;
        aoe.AbsorbLeft = Math.Max(0, aoe.AbsorbLeft - points);
        if (w.Get(aoe.AttachedTo) is { } host && host.Effects.FirstOrDefault(x => x.UniqueId == aoe.EffectId || x.AreaObject == aoe.Id) is { } e)
            ForkAreaShapes.SetToken(e, Mark, Math.Max(1, aoe.AbsorbLeft).ToString(CultureInfo.InvariantCulture));
        if (aoe.AbsorbLeft <= 0) w.System<EffectSystem>().DestroyAreaOfEffect(aoe);
    }
}
