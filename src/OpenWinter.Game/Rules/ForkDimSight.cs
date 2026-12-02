using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// How far a creature sees in poor light (a fork addition, tabletop rules; PHB glossary "low-light vision", Stormwrack
/// p.39; the user, 2026-12-02: the perception distance follows the low-light multiple). Outdoors at night (by the clock,
/// or in an area set to always night) a creature sees only a quarter of its usual sight range (module local
/// OW_DIM_SIGHT_PCT, percent, 25 when unset), times its low-light multiple (<see cref="CreatureRules.LowLightScale"/>:
/// 2, or 4 for the better kind), never past its usual range. A light it carries reaches 40 feet (a torch's 20 bright and
/// 20 shadowy), times its race's torch-light multiple and its low-light multiple; darkvision sees as far as it reaches.
/// A target carrying a light is seen at the usual range. Interiors keep their own lighting; classic rules don't shorten
/// sight.
/// </summary>
public static class ForkDimSight
{
    public const string PercentLocal = "OW_DIM_SIGHT_PCT";
    public const int DefaultPercent = 25, LightFeet = 40;

    /// <summary>Whether the area is in poor light now: outdoors and night.</summary>
    public static bool Dim(World w, Area? a) =>
        a != null && !a.IsInterior && (a.Are.GetInt("DayNightCycle") == 0 ? a.Are.GetInt("IsNight") != 0 : w.Clock.IsNight);

    /// <summary>The observer's sight range now, in metres, for a target that carries no light.</summary>
    public static float ObserverRange(World w, Creature c, float sight)
    {
        if (!w.Pnp(PnpRule.Vision) || !Dim(w, c.Area)) return sight;
        int pct = w.Module.Locals.Ints.GetValueOrDefault(PercentLocal);
        if (pct <= 0) pct = DefaultPercent;
        int scale = CreatureRules.LowLightScale(w, c);
        float m = sight * Math.Min(100, pct) / 100f * scale;
        if (CarriesLight(w, c)) m = Math.Max(m, LightFeet * CreatureRules.TorchLightScale(w, c) * scale * CreatureRules.FeetToMeters);
        if (ForkLight.Feet(c) is > 0 and var own) m = Math.Max(m, own * scale * CreatureRules.FeetToMeters);   // its own glow
        if (CreatureRules.NightSightOf(w, c) == NightSight.Dark)
            m = Math.Max(m, (float)Math.Min(CreatureRules.DarkvisionFeetOf(w, c), 100_000) * CreatureRules.FeetToMeters);
        return Math.Min(sight, m);
    }

    /// <summary>The range at which the observer sees this target: the usual range for one carrying a light.</summary>
    public static float Range(World w, Creature observer, Creature target, float observerRange, float sight) =>
        observerRange >= sight || CarriesLight(w, target) || ForkLight.Feet(target) > 0 ? sight : observerRange;

    /// <summary>Carries a light: a VFX_DUR_LIGHT_* visual effect on it.</summary>
    public static bool CarriesLight(World w, Creature c)
    {
        int type = Scripting.EffectConstants.Of(w).VisualEffect;
        foreach (var e in Society.PerceptionSystem.Effects(c))
            if (e.Type == type && e.Ints.Length > 0 && e.Ints[0] >= Skills.SkillSystem.FirstLightVfx && e.Ints[0] <= Skills.SkillSystem.LastLightVfx) return true;
        return false;
    }
}
