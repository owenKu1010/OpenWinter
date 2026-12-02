using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What cold does besides (Frostburn). Hypothermia: nonlethal damage from cold is the mild kind (the fatigue). Each save against cold
/// failed with it makes it worse: moderate exhausts, severe paralyzes. A Heal check (DC 15, 3 more in the cold, 2 more in wet clothes,
/// 5 less beside a fire, which is a trigger or area with the local int OW_FIRE, 1 less with an ally's body heat beside) makes it one
/// step better, and the mild kind goes; the mild kind goes by itself with the damage, worse only by treatment.
/// Frostbite: that damage also takes 2 off Dexterity, until it is gone or a Heal check (DC 15, 3 more in the cold, 5 less in warm
/// water, OW_WARM_WATER, 2 less beside a fire, which burns the patient for 1d4) treats it, and the fatigue with it.
/// Wet: a creature in water, or whose local int OW_WET a script sets, is wet until an hour out of it (ten minutes by a fire): +10 on
/// the DCs of its saves against cold. In water where cold is marked it is immersed: a save against cold at once, and 1d6 nonlethal
/// damage of cold a minute.
/// Where cold is marked it is one step worse at night (two in dry land, OW_DRY), one in strong wind, and one or two with
/// OW_ALTITUDE. Night and wind count outdoors only.
/// </summary>
public sealed partial class ForkWeatherSystem
{
    public const string HypothermiaLocal = "OW_HYPOTHERMIA", FireLocal = "OW_FIRE", NumbTag = "OW_HYPOTHERMIA", FrostbiteTag = "OW_FROSTBITE",
        WetLocal = "OW_WET", WarmWaterLocal = "OW_WARM_WATER";
    public const int Moderate = 2, Numb = 3;
    const int TreatDc = 15, TreatInCold = 3, TreatByFire = -5, TreatWet = 2, BodyHeat = -1, ThawByFire = -2, ThawInWater = -5, StrongWind = 2,
        WetDc = 10, FrostbiteDex = 2;
    const float Beside = 2f;

    sealed class Soak
    {
        public double SinceChill;
    }

    readonly Dictionary<uint, Soak> _wet = new();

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
        if (Hypothermia(c) == 0 || c.Area == null || !_world.Pnp(PnpRule.Environment)) return 0;
        return TreatDc + (Cold(c) > 0 ? TreatInCold : 0) + (Mark(c, FireLocal) > 0 ? TreatByFire : 0) + (Wet(c) ? TreatWet : 0)
            + (Band(c).Any(o => o != c && o.Area == c.Area && System.Numerics.Vector3.Distance(o.Position, c.Position) <= Beside) ? BodyHeat : 0);
    }

    /// <summary>Whether the creature is frostbitten.</summary>
    public static bool Frostbitten(Creature c) => c.Effects.Any(e => e.Tag == FrostbiteTag);

    /// <summary>The DC to treat the creature's frostbite; 0 when it has none.</summary>
    public int FrostbiteDc(Creature c)
    {
        if (!Frostbitten(c) || c.Area == null || !_world.Pnp(PnpRule.Environment)) return 0;
        return TreatDc + (Cold(c) > 0 ? TreatInCold : 0) + (Mark(c, WarmWaterLocal) > 0 ? ThawInWater : Mark(c, FireLocal) > 0 ? ThawByFire : 0);
    }

    void Frostbite(Creature c, bool on)
    {
        if (on == Frostbitten(c)) return;
        var fx = _world.System<EffectSystem>();
        if (!on)
        {
            fx.RemoveWhere(c, e => e.Tag == FrostbiteTag);
            return;
        }
        var k = EffectConstants.Of(_world);
        var e = new Effect { Type = k["EFFECT_TYPE_ABILITY_DECREASE"], SubType = k.Extraordinary, Creator = c.Id, Tag = FrostbiteTag, IgnoreImmunity = true };
        e.Ints[0] = NwRules.AbilityDex;
        e.Ints[1] = FrostbiteDex;
        fx.Apply(e, k.Permanent, c, 0);
        Tell(c, "Your fingers and toes are frostbitten.");
    }

    /// <summary>The DC to treat what the surroundings did to the creature (hypothermia, frostbite, dehydration); 0 for nothing.</summary>
    public int TreatmentDc(Creature c)
    {
        int[] dcs = [HypothermiaDc(c), FrostbiteDc(c), DehydrationDc(c)];
        return dcs.Where(d => d > 0).DefaultIfEmpty(0).Min();
    }

    /// <summary>A Heal check on the creature: frostbite is treated, hypothermia gets one step better, and the care of dehydration begins.</summary>
    public void Treat(Creature c, int total)
    {
        Tend(c, total);
        if (FrostbiteDc(c) is > 0 and var thaw && total >= thaw)
        {
            if (Mark(c, WarmWaterLocal) <= 0 && Mark(c, FireLocal) > 0) Harm(c, false, Dice(4));
            Frostbite(c, false);
            Tell(c, "Feeling returns to your fingers and toes.");
            if (Hypothermia(c) == 1) Warm(c);
        }
        if (c.IsDead || HypothermiaDc(c) is not (> 0 and var dc) || total < dc) return;
        Chill(c, Hypothermia(c) - 1);
        Tell(c, "Warmth returns to your limbs.");
        if (Hypothermia(c) == 0) Warm(c);
    }

    /// <summary>Hypothermia is gone: what is left of the damage heals like any other, and the fatigue goes.</summary>
    void Warm(Creature c)
    {
        Chill(c, 0);
        SetHurt(c, DamageLocal, 0);
        ForkFatigue.SetCause(_world, c, ForkFatigue.Weather, false);
    }

    /// <summary>Whether the creature is wet.</summary>
    public static bool Wet(Creature c) => c.Locals.Floats.GetValueOrDefault(WetLocal) > 0;

    /// <summary>Getting wet and drying, and the cold water itself.</summary>
    void Water(Creature c, double seconds, int cold)
    {
        var floats = c.Locals.Floats;
        bool swimming = CreatureRules.IsSwimming(_world, c);
        if (c.Locals.Ints.Remove(WetLocal) | swimming)
        {
            floats[WetLocal] = 1f;                                     // an hour's drying
            c.Locals.Touch(WetLocal);
        }
        else if (Wet(c))
        {
            float dries = Mark(c, FireLocal) > 0 ? 6f : 1f;           // an hour, or ten minutes by a fire
            float left = floats[WetLocal] - (float)(seconds * 1000 / _world.Clock.HourMs) * dries;
            if (left > 0) floats[WetLocal] = left;
            else floats.Remove(WetLocal);
            c.Locals.Touch(WetLocal);
        }
        if (!swimming || cold == 0)
        {
            _wet.Remove(c.Id);
            return;
        }
        if (!_wet.TryGetValue(c.Id, out var soak))
        {
            _wet[c.Id] = soak = new Soak();
            Plunge(c);
            return;
        }
        if ((soak.SinceChill += seconds) < Seconds(1)) return;
        soak.SinceChill = 0;
        Wear(c, true, Dice(6));
    }

    /// <summary>The save against cold made at once on falling into cold water.</summary>
    void Plunge(Creature c)
    {
        if (Through(c, true, 6) == 0 || Senseless(c)) return;
        int dc = BaseDc + WetDc;
        if (CreatureRules.RollSave(_world, c, NwRules.SaveFort, dc, NwRules.SaveTypeCold, null, Dice, SaveBonus(c, true)) != CreatureRules.SaveFailed) return;
        bool chilled = Hypothermia(c) > 0;
        Wear(c, true, Dice(6));
        if (chilled && !c.IsDead) Chill(c, Hypothermia(c) + 1);
    }
}
