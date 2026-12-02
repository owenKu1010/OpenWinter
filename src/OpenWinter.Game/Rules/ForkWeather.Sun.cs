using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The sun, the wind and the glare (Sandstorm, Frostburn).
/// Time of day: OW_HEAT is the heat of the hottest hours, noon to three; in an area outdoors with a day and a night it is a step less
/// the rest of the day, two at dawn and dusk and three at night (20 degrees a step where it is the temperature), unless the area's
/// local int OW_HEAT_STEADY is 1. Wind outdoors where heat is marked makes it a step worse, and so does hot mist (OW_MIST).
/// Steam (OW_STEAM): 1d6 fire damage a round, without a save.
/// Sunburn: outdoors by day where heat or OW_SUN is marked, who isn't sheltered and wears neither a cloak nor anything on the head
/// (nor an item with OW_SUNSHADE or OW_COOL) is mildly burnt after three hours in the sun (1 nonlethal damage) and badly after six
/// (2d6, and -2 on saves against heat until that damage is healed); twice as long for dark skin (the local int OW_DARK_SKIN, or the
/// racialtypes.2da column ForkPnpSunburn). The hours begin again each night.
/// Glare: OW_GLARE 1 (white sand, salt) by day dazzles who has no item with OW_EYES on (-1 on attacks, Spot and Search; -2 for the
/// light-sensitive, see <see cref="LightSensitive"/>), for 1d4 hours after it leaves, 1 in shade or indoors.
/// OW_GLARE 2 (snowfield, ice) in clear weather: who has travelled an hour unprotected makes a Fortitude save each hour (DC 10, 1
/// more for each one before) or is snow-blind: -2 to its armour class, half speed, -4 on Spot, Search and the Dexterity skills, and
/// 20% of its attacks miss; for 1d4 hours, 1 in shade or indoors.
/// </summary>
public sealed partial class ForkWeatherSystem
{
    public const string SteadyLocal = "OW_HEAT_STEADY", MistLocal = "OW_MIST", SteamLocal = "OW_STEAM", SunMarkLocal = "OW_SUN",
        SunshadeLocal = "OW_SUNSHADE", DarkSkinLocal = "OW_DARK_SKIN", GlareLocal = "OW_GLARE", EyesLocal = "OW_EYES",
        LightSensitiveLocal = "OW_LIGHT_SENSITIVE", SunLocal = "OW_SUN_HOURS", SunburnLocal = "OW_SUNBURN", SunburnDamageLocal = "OW_SUNBURN_NL",
        GlareLeftLocal = "OW_GLARE_HOURS", SnowGlareLocal = "OW_SNOW_HOURS", SnowBlindChecksLocal = "OW_SNOW_CHECKS",
        GlareTag = "OW_GLARE", SnowBlindTag = "OW_SNOW_BLIND";
    public const int MildBurn = 1, SevereBurn = 2;
    const int BandDegrees = 20, SunburnPenalty = -2, BurnHours = 3, SnowDc = 10, SnowSkill = 4, SnowAc = 2, SnowMiss = 20, SnowSpeed = 50,
        Hottest = 12, Cooler = 15, Snow = 2;

    sealed class Sky
    {
        public double SinceSteam;
    }

    readonly Dictionary<uint, Sky> _sky = new();

    bool Outdoors(Creature c) => c.Area is { IsInterior: false, IsUnderground: false };

    bool Daylit(Creature c) => Outdoors(c) && (c.Area!.Are.GetInt("DayNightCycle") == 0 || _world.Clock.IsDay);

    /// <summary>The steps the time of day, the wind and mist put on marked heat where the creature is.</summary>
    int HeatShift(Creature c)
    {
        int shift = Mark(c, MistLocal) > 0 ? 1 : 0;
        if (!Outdoors(c)) return shift;
        var area = c.Area!;
        var env = AreaSettings.Of(_world, area);
        if (env.WindScripted ? env.WindMagnitude > 0 : env.WindPower > 0) shift++;       // a hot wind, or a strong one
        if (area.Are.GetInt("DayNightCycle") == 0 || area.Locals.Ints.GetValueOrDefault(SteadyLocal) == 1) return shift;
        var clock = _world.Clock;
        return shift - (clock.IsNight ? 3 : clock.IsDawn || clock.IsDusk ? 2 : clock.Hour is >= Hottest and < Cooler ? 0 : 1);
    }

    void Sun(Creature c, double seconds, int heat)
    {
        if (!_sky.TryGetValue(c.Id, out var sky)) _sky[c.Id] = sky = new Sky();
        if (Mark(c, SteamLocal) > 0)
        {
            if ((sky.SinceSteam += seconds) >= Round)
            {
                sky.SinceSteam = 0;
                Harm(c, false, Dice(6));
                if (c.IsDead) return;
                Tell(c, "The steam scalds you.");
            }
        }
        else sky.SinceSteam = 0;
        Sunburn(c, seconds);
        Glare(c, seconds);
    }

    bool Shaded(Creature c) => Sheltered(c, ShadeLocal) || Sheltered(c, ShelterLocal);

    static bool Covered(Creature c) => c.Equipment.ContainsKey(EquipSlot.Cloak) || c.Equipment.ContainsKey(EquipSlot.Head)
        || c.Equipment.Values.Any(i => i.Locals.Ints.GetValueOrDefault(SunshadeLocal) > 0 || i.Locals.Ints.GetValueOrDefault(CoolLocal) > 0);

    void Sunburn(Creature c, double seconds)
    {
        var floats = c.Locals.Floats;
        if (Hurt(c, SunburnDamageLocal) > Nonlethal.Of(c)) SetHurt(c, SunburnDamageLocal, Nonlethal.Of(c));
        if (_world.Clock.IsNight)
        {
            if (floats.Remove(SunLocal)) c.Locals.Touch(SunLocal);
            if (Hurt(c, SunburnDamageLocal) == 0 && Hurt(c, SunburnLocal) > 0) SetHurt(c, SunburnLocal, 0);
            return;
        }
        if (!Daylit(c) || ForkTerrain.Marked(c.Area!, c.Position, HeatLocal, lowest: true) <= 0 && Mark(c, SunMarkLocal) <= 0
            || Shaded(c) || Covered(c)) return;
        float hours = floats.GetValueOrDefault(SunLocal) + (float)(seconds * 1000 / _world.Clock.HourMs);
        floats[SunLocal] = hours;
        c.Locals.Touch(SunLocal);
        int each = BurnHours * (c.Locals.Ints.GetValueOrDefault(DarkSkinLocal) != 0
            || _world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkPnpSunburn", 0) != 0 ? 2 : 1);
        int stage = Hurt(c, SunburnLocal);
        if (stage < MildBurn && hours >= each) Burn(c, MildBurn, 1, "The sun burns your skin.");
        else if (stage == MildBurn && hours >= 2 * each) Burn(c, SevereBurn, Dice(6) + Dice(6), "You are badly sunburnt.");
    }

    void Burn(Creature c, int stage, int amount, string text)
    {
        SetHurt(c, SunburnLocal, stage);
        Nonlethal.Add(_world, c, amount);
        SetHurt(c, SunburnDamageLocal, Hurt(c, SunburnDamageLocal) + amount);
        Tell(c, text);
    }

    /// <summary>Whether the creature's sunburn is bad enough to cost it on saves against heat.</summary>
    static bool Sunburnt(Creature c) => Hurt(c, SunburnLocal) >= SevereBurn && Hurt(c, SunburnDamageLocal) > 0;

    void Glare(Creature c, double seconds)
    {
        var floats = c.Locals.Floats;
        int glare = Mark(c, GlareLocal);
        bool eyes = c.Equipment.Values.Any(i => i.Locals.Ints.GetValueOrDefault(EyesLocal) > 0);
        bool open = glare > 0 && !eyes && Daylit(c) && !Shaded(c);
        bool snowy = open && glare == Snow;
        if (snowy && WeatherSystem.Current(c.Area!, AreaSettings.Of(_world, c.Area!)) != 0) snowy = open = false;   // no sun in the snow
        if (open && !snowy) Dazzle(c);
        if (snowy && c.Mode != Net.MovementMode.Stand)
        {
            float travelled = floats.GetValueOrDefault(SnowGlareLocal) + (float)(seconds * 1000 / _world.Clock.HourMs);
            if (travelled >= 1)                                   // a save each hour of travel
            {
                travelled -= 1;
                int dc = SnowDc + Hurt(c, SnowBlindChecksLocal);
                SetHurt(c, SnowBlindChecksLocal, Hurt(c, SnowBlindChecksLocal) + 1);
                if (!c.Effects.Any(e => e.Tag == SnowBlindTag) && Fails(c, dc, 0)) Blind(c);
            }
            floats[SnowGlareLocal] = travelled;
            c.Locals.Touch(SnowGlareLocal);
        }
        else if (!snowy && floats.Remove(SnowGlareLocal))
        {
            c.Locals.Touch(SnowGlareLocal);
            SetHurt(c, SnowBlindChecksLocal, 0);
        }
        bool dazzled = c.Effects.Any(e => e.Tag is GlareTag or SnowBlindTag);
        if (!dazzled || open)
        {
            if (floats.Remove(GlareLeftLocal)) c.Locals.Touch(GlareLeftLocal);
            return;
        }
        bool inside = !Outdoors(c) || Shaded(c);
        float left = floats.TryGetValue(GlareLeftLocal, out float was) ? was : Dice(4);
        if (inside) left = Math.Min(left, 1f);
        left -= (float)(seconds * 1000 / _world.Clock.HourMs);
        if (left > 0)
        {
            floats[GlareLeftLocal] = left;
            c.Locals.Touch(GlareLeftLocal);
            return;
        }
        if (floats.Remove(GlareLeftLocal)) c.Locals.Touch(GlareLeftLocal);
        _world.System<EffectSystem>().RemoveWhere(c, e => e.Tag is GlareTag or SnowBlindTag);
        Tell(c, "Your eyes have recovered from the glare.");
    }

    /// <summary>
    /// Light sensitivity: the local int OW_LIGHT_SENSITIVE, the racialtypes.2da column ForkPnpLightSensitive, or the race's feat
    /// Light_Sensitivity or Light_Blindness (drow, duergar, orcs, kobolds and the like).
    /// </summary>
    public bool LightSensitive(Creature c) => c.Locals.Ints.GetValueOrDefault(LightSensitiveLocal) != 0
        || _world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkPnpLightSensitive", 0) != 0
        || Has(c, LightSensitivityFeat, "Light_Sensitivity") || Has(c, LightBlindnessFeat, "Light_Blindness");

    void Dazzle(Creature c)
    {
        if (c.Effects.Any(e => e.Tag is GlareTag or SnowBlindTag)) return;
        int amount = LightSensitive(c) ? 2 : 1;
        var k = EffectConstants.Of(_world);
        Apply(c, k, GlareTag, "EFFECT_TYPE_ATTACK_DECREASE", amount, 0);
        foreach (int skill in new[] { Skills.SkillIds.Spot, Skills.SkillIds.Search }) Apply(c, k, GlareTag, "EFFECT_TYPE_SKILL_DECREASE", skill, amount);
        Tell(c, "The glare dazzles you.");
    }

    void Blind(Creature c)
    {
        var k = EffectConstants.Of(_world);
        _world.System<EffectSystem>().RemoveWhere(c, e => e.Tag == GlareTag);
        Apply(c, k, SnowBlindTag, "EFFECT_TYPE_AC_DECREASE", SnowAc, NwRules.AcDodge, NwRules.AcVsDamageTypeAll);
        Apply(c, k, SnowBlindTag, "EFFECT_TYPE_MOVEMENT_SPEED_DECREASE", SnowSpeed);
        Apply(c, k, SnowBlindTag, "EFFECT_TYPE_MISS_CHANCE", SnowMiss, 0);
        var skills = _world.Resources.TwoDA("skills");
        for (int s = 0; s < skills.RowCount; s++)
            if (s is Skills.SkillIds.Spot or Skills.SkillIds.Search || skills.Get(s, "KeyAbility").Equals("DEX", StringComparison.OrdinalIgnoreCase))
                Apply(c, k, SnowBlindTag, "EFFECT_TYPE_SKILL_DECREASE", s, SnowSkill);
        Tell(c, "The glare off the snow has blinded you.");
    }

    void Apply(Creature c, EffectConstants k, string tag, string type, params int[] ints)
    {
        var e = new Effect { Type = k[type], SubType = k.Extraordinary, Creator = c.Id, Tag = tag, IgnoreImmunity = true };
        for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
        _world.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
    }
}
