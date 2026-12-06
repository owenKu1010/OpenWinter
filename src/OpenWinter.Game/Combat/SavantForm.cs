using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// What an Elemental Savant of level 10 has as the Medium elemental it has become (Complete Arcane p.32; Monster Manual,
/// Elemental), under tabletop rules only: the elemental's way of moving (kept as the creature's own OW_FLY_SPEED, OW_SWIM,
/// OW_SPEED or OW_BURROW local, never below what it has already), earth glide, the Air, Earth and Water Mastery, Push,
/// doing without air, food and water, and +2 on Charisma checks with its kind.
/// </summary>
public static class SavantForm
{
    /// <summary>On the creature while it is in that form: its energy (a DAMAGE_TYPE_* bit).</summary>
    public const string Local = "OW_SAVANT_FORM";
    /// <summary>On a burrower: it glides through earth and stone, in any area, and leaves no sign.</summary>
    public const string GlideLocal = "OW_EARTHGLIDE";
    const string WaterBreathLocal = "OW_WATERBREATH", SwimLocal = "OW_SWIM", SpeedLocal = "OW_SPEED", KeptSuffix = "_PRESAVANT";
    const int RaceElemental = 16, RaceOutsider = 20, SavantLevel = 10, MoveEarthDc = 15, MoveEarthFeet = 30;
    const float FeetToMeters = 0.3048f, Interval = 3f;

    sealed class Clock { public double Next; }
    static readonly ConditionalWeakTable<World, Clock> Clocks = new();

    static bool Tabletop(World w) => !ForkMetaMagic.Classic(w);

    /// <summary>The energy of an elemental savant in its final form (0: anyone else, and under classic rules).</summary>
    public static int Element(World w, GameObject? o) =>
        o is Creature c && c.TotalLevel >= SavantLevel && Tabletop(w) && SavantRules.Of(w, c) is { Level: >= SavantLevel } s ? s.Damage : 0;

    /// <summary>Request 424: on any creature (an elemental companion, a monster of the Elemental type), the string Air, Earth or Water gives the matching mastery; OW_BULLRUSH_NO_AOO = 1 gives the push. Tabletop rules only.</summary>
    public const string MasteryLocal = "OW_MASTERY", BullRushNoAooLocal = "OW_BULLRUSH_NO_AOO";

    /// <summary>The energy whose mastery the creature has: a savant's own form, else the creature string <see cref="MasteryLocal"/> (Air = electrical, Earth = acid, Water = cold). 0: none.</summary>
    public static int MasteryOf(World w, GameObject? o)
    {
        if (Element(w, o) is > 0 and var energy) return energy;
        if (o is not Creature c || !Tabletop(w) || !c.Locals.Strings.TryGetValue(MasteryLocal, out var name)) return 0;
        return name.Trim().ToLowerInvariant() switch
        {
            "air" => CombatK.DamageElectrical,
            "earth" => CombatK.DamageAcid,
            "water" => CombatK.DamageCold,
            _ => 0,
        };
    }

    /// <summary>Whether the creature carries the form now (for what has no world at hand).</summary>
    public static bool Shaped(Creature c) => c.Locals.Ints.GetValueOrDefault(Local) != 0;

    public static bool Flies(Creature c) => c.Locals.Ints.GetValueOrDefault(Local) == CombatK.DamageElectrical;

    public static bool Glides(Creature c) => c.Locals.Ints.GetValueOrDefault(GlideLocal) != 0;

    // ------------------------------------------------------------------ the form

    static (string Name, int Value)[] Gains(int energy) => energy switch
    {
        CombatK.DamageElectrical => [(ForkFlight.SpeedLocal, 100), (ForkFlight.ManeuverLocal, ForkFlight.Perfect)],
        CombatK.DamageCold => [(SwimLocal, 90)],
        CombatK.DamageFire => [(SpeedLocal, 50)],
        CombatK.DamageAcid => [(CreatureRules.BurrowSpeedLocal, 20), (GlideLocal, 1)],
        _ => [],
    };

    static readonly string[] All =
    [
        ForkFlight.SpeedLocal, ForkFlight.ManeuverLocal, SwimLocal, SpeedLocal, CreatureRules.BurrowSpeedLocal, GlideLocal, WaterBreathLocal,
    ];

    /// <summary>Every few seconds: gives the form to those who have it, and takes it from those who lost it.</summary>
    public static void Step(World w, double now)
    {
        var clock = Clocks.GetOrCreateValue(w);
        if (now < clock.Next) return;
        clock.Next = now + Interval;
        foreach (var c in w.AllObjects.OfType<Creature>().ToList())
            if (!c.IsDestroyed) Refresh(w, c);
    }

    public static void Refresh(World w, Creature c)
    {
        int had = c.Locals.Ints.GetValueOrDefault(Local), has = Element(w, c);
        if (had == 0 && has == 0) return;
        if (had != has) Drop(w, c, had);
        if (has == 0) return;
        Put(c, Local, has);
        foreach (var (name, value) in Gains(has)) Raise(w, c, name, value);
        Raise(w, c, WaterBreathLocal, 1);
    }

    static void Raise(World w, Creature c, string name, int value)
    {
        int now = name == SpeedLocal ? CreatureRules.RaceSpeedFeet(w, c) : c.Locals.Ints.GetValueOrDefault(name);
        if (now >= value) return;
        Put(c, name + KeptSuffix, c.Locals.Ints.GetValueOrDefault(name) + 1);      // 1 more, to tell "none" from "not raised"
        Put(c, name, value);
    }

    /// <summary>Puts back what the creature had of its own.</summary>
    static void Drop(World w, Creature c, int energy)
    {
        foreach (string name in All)
        {
            if (!c.Locals.Ints.TryGetValue(name + KeptSuffix, out int kept)) continue;
            int given = name == WaterBreathLocal ? 1 : Gains(energy).FirstOrDefault(g => g.Name == name).Value;
            if (c.Locals.Ints.GetValueOrDefault(name) == given) Put(c, name, kept - 1);      // else something else has set it since
            Put(c, name + KeptSuffix, 0);
        }
        Put(c, Local, 0);
        if (c.Locals.Ints.GetValueOrDefault(ForkFlight.SpeedLocal) == 0) Put(c, ForkFlight.WantLocal, 0);
        if (c.Locals.Ints.GetValueOrDefault(CreatureRules.BurrowSpeedLocal) == 0) Put(c, CreatureRules.BurrowWantLocal, 0);
        w.MarkChanged(c);
    }

    static void Put(Creature c, string name, int value)
    {
        if (c.Locals.Ints.GetValueOrDefault(name) == value) return;
        if (value != 0) c.Locals.Ints[name] = value;
        else c.Locals.Ints.Remove(name);
        c.Locals.Touch(name);
    }

    // ------------------------------------------------------------------ the masteries

    public static bool InWater(World w, Creature c) => CreatureRules.IsSwimming(w, c)
        || !CreatureRules.IsFlying(c) && c.Area is { } a && w.Resources.TwoDA("surfacemat").Get(a.Walkmesh.SurfaceAt(c.Position), "IsWater") == "1";

    static bool OnGround(World w, Creature c) => !CreatureRules.IsFlying(c) && !InWater(w, c);

    /// <summary>
    /// Earth Mastery: +1 when both touch the ground, -4 against a foe in the air or the water. Water Mastery: +1 when both
    /// touch water, -4 when either touches the ground.
    /// </summary>
    static int Footing(World w, Creature c, Creature foe) => MasteryOf(w, c) switch
    {
        CombatK.DamageAcid => !OnGround(w, foe) ? -4 : OnGround(w, c) ? 1 : 0,
        CombatK.DamageCold => OnGround(w, c) || OnGround(w, foe) ? -4 : InWater(w, c) && InWater(w, foe) ? 1 : 0,
        _ => 0,
    };

    /// <summary>The masteries on an attack and its damage; Air Mastery is -1 for airborne creatures against the savant.</summary>
    public static int Mastery(AttackContext a)
    {
        if (a.Target is not Creature t || !Tabletop(a.World)) return 0;
        int air = CreatureRules.IsFlying(a.Attacker) && MasteryOf(a.World, t) == CombatK.DamageElectrical ? -1 : 0;
        return air + Footing(a.World, a.Attacker, t);
    }

    /// <summary>Earth and Water Mastery on the opposed checks of a bull rush or overrun, made or resisted.</summary>
    public static int Shove(World w, Creature c, Creature foe) => Footing(w, c, foe);

    /// <summary>Push: an earth savant's bull rush provokes no attack of opportunity.</summary>
    public static bool Pushes(World w, Creature c) => Element(w, c) == CombatK.DamageAcid || Tabletop(w) && c.Locals.Ints.GetValueOrDefault(BullRushNoAooLocal) != 0;

    // ------------------------------------------------------------------ others of its kind

    /// <summary>+2 (circumstance) on Charisma checks with elementals of the savant's subtype and other savants of its element.</summary>
    public static int CharismaBonus(World w, Creature c, GameObject? versus, int skill)
    {
        if (versus is not Creature t || t == c || skill < 0 || Element(w, c) is not (> 0 and var energy)) return 0;
        if (!w.Resources.TwoDA("skills").Get(skill, "KeyAbility").Equals("CHA", StringComparison.OrdinalIgnoreCase)) return 0;
        if (SavantRules.Of(w, t) is { Level: > 0 } other) return other.Damage == energy ? 2 : 0;
        if (t.Race is not (RaceElemental or RaceOutsider)) return 0;
        string word = energy switch { CombatK.DamageElectrical => "air", CombatK.DamageAcid => "earth", CombatK.DamageFire => "fire", _ => "water" };
        return t.Subrace.Contains(word, StringComparison.OrdinalIgnoreCase) || t.ResRef.Contains(word, StringComparison.OrdinalIgnoreCase)
            || t.Tag.Contains(word, StringComparison.OrdinalIgnoreCase) ? 2 : 0;
    }

    // ------------------------------------------------------------------ earth glide

    /// <summary>A Move Earth spell flings a gliding creature back 30 feet; Fortitude (DC 15) or it is stunned for a round.</summary>
    public static void Fling(World w, GameObject caster, Creature c, Vector3 from)
    {
        var way = new Vector2(c.Position.X - from.X, c.Position.Y - from.Y);
        if (way.LengthSquared() < 1e-4f) way = new Vector2(c.Position.X - caster.Position.X, c.Position.Y - caster.Position.Y);
        if (way.LengthSquared() > 1e-4f && w.System<CombatSystem>().MayBeMoved(c, caster as Creature))
        {
            way = Vector2.Normalize(way) * 5 * FeetToMeters;
            for (int feet = 0; feet < MoveEarthFeet && Movement.StepTo(w, c, way); feet += 5) { }
        }
        if (w.System<CombatSystem>().SavingThrow(c, NwRules.SaveFort, MoveEarthDc, NwRules.SaveTypeAll, caster) != 0) return;
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = k["EFFECT_TYPE_STUNNED"], SubType = k.Extraordinary, Creator = caster.Id }, k.Temporary, c, ForkBurrow.Round);
    }
}
