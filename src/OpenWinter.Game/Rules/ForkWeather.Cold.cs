using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What cold does besides (Frostburn). Hypothermia: nonlethal damage from cold is the mild kind (the fatigue). Each save against cold
/// failed with it makes it worse: moderate exhausts, severe paralyzes. A Heal check (DC 15, 3 more in the cold, 5 less beside a fire,
/// which is a trigger or area with the local int OW_FIRE) makes it one step better, and the mild kind goes; it goes by itself with
/// the damage. Where cold is marked it is one step worse at night (two in dry land, OW_DRY), one in strong wind, and one or two with
/// OW_ALTITUDE. Night and wind count outdoors only.
/// </summary>
public sealed partial class ForkWeatherSystem
{
    public const string HypothermiaLocal = "OW_HYPOTHERMIA", FireLocal = "OW_FIRE", NumbTag = "OW_HYPOTHERMIA";
    public const int Moderate = 2, Numb = 3;
    const int TreatDc = 15, TreatInCold = 3, TreatByFire = -5, StrongWind = 2;

    /// <summary>How bad the creature's hypothermia is: 0 none, 1 mild, <see cref="Moderate"/>, <see cref="Numb"/> (severe).</summary>
    public static int Hypothermia(Creature c) => Hurt(c, HypothermiaLocal);

    /// <summary>The kind of cold where the creature is.</summary>
    public int Cold(Creature c)
    {
        int cold = Mark(c, ColdLocal);
        if (cold == 0) return 0;
        cold += Math.Min(Mark(c, AltitudeLocal), HighPeak);
        if (c.Area is { IsInterior: false, IsUnderground: false } area)
        {
            if (_world.Clock.IsNight && area.Are.GetInt("DayNightCycle") != 0) cold += Mark(c, DryAreaLocal) > 0 ? 2 : 1;
            var env = AreaSettings.Of(_world, area);
            if (env.WindScripted ? env.WindMagnitude >= StrongWind : env.WindPower == StrongWind) cold++;
        }
        return Math.Min(cold, Unearthly);
    }

    void Chill(Creature c, int stage)
    {
        stage = Math.Clamp(stage, 0, Numb);
        int before = Hypothermia(c);
        if (stage == before) return;
        SetHurt(c, HypothermiaLocal, stage);
        ForkFatigue.SetCause(_world, c, ForkFatigue.Hypothermia, stage >= Moderate);
        var fx = _world.System<EffectSystem>();
        if (before == Numb) fx.RemoveWhere(c, e => e.Tag == NumbTag);
        if (stage != Numb) return;
        var k = EffectConstants.Of(_world);
        fx.Apply(new Effect { Type = k["EFFECT_TYPE_PARALYZE"], SubType = k.Supernatural, Creator = c.Id, Tag = NumbTag, IgnoreImmunity = true }, k.Permanent, c, 0);
        Tell(c, "You are numb with cold and cannot move.");
    }

    /// <summary>The DC to treat the creature's hypothermia; 0 when it has none.</summary>
    public int HypothermiaDc(Creature c)
    {
        if (Hypothermia(c) == 0 || c.Area == null || !ForkRaceGaps.Tabletop(_world)) return 0;
        return TreatDc + (Cold(c) > 0 ? TreatInCold : 0) + (Mark(c, FireLocal) > 0 ? TreatByFire : 0);
    }

    /// <summary>The DC to treat what the surroundings did to the creature (hypothermia, dehydration); 0 for nothing.</summary>
    public int TreatmentDc(Creature c) => Math.Max(HypothermiaDc(c), DehydrationDc(c));

    /// <summary>A Heal check on the creature: hypothermia gets one step better, and the care of dehydration begins.</summary>
    public void Treat(Creature c, int total)
    {
        Tend(c, total);
        if (HypothermiaDc(c) is not (> 0 and var dc) || total < dc) return;
        Chill(c, Hypothermia(c) - 1);
        Tell(c, "Warmth returns to your limbs.");
        if (Hypothermia(c) > 0) return;
        SetHurt(c, DamageLocal, 0);             // what is left heals like any other
        ForkFatigue.SetCause(_world, c, ForkFatigue.Weather, false);
    }
}
