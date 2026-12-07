using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The greater ice heart's own doings (request 676; Frostburn): an item whose local string <see cref="SpecialLocal"/> is <c>greaterice</c> draws
/// the heat out of whoever carries it (1d4+1 cold each round), and at each dusk of a day on which it has not made its fimbulwinter
/// (<see cref="DayLocal"/>) it makes one: it snows where its bearer is, for good. The book's winter reaches 15 miles; the game gives it the
/// outdoor area. A script that casts the fimbulwinter on command sets <see cref="DayLocal"/> to <see cref="Today"/>. Tabletop rules.
/// </summary>
public sealed class ForkIceHeart : IWorldSystem
{
    public const string SpecialLocal = "OW_SPECIAL", Greater = "greaterice", DayLocal = "OW_FIMBUL_DAY";
    const int Cold = 32, Snow = 2;
    const float Round = 6f;

    readonly World _world;
    float _clock;
    int _hour = -1;

    public ForkIceHeart(World world) { _world = world; }

    public int Order => 62;

    public static int Today(World w) => (int)w.Clock.DayNumber + 1;

    static Item? Held(Creature c) => c.Equipment.Values.Concat(c.Inventory)
        .FirstOrDefault(i => i.Locals.Strings.GetValueOrDefault(SpecialLocal) == Greater);

    public void Step(float dt)
    {
        _clock += dt;
        if (_clock < Round) return;
        _clock = 0f;
        if (_world.ClassicRules) return;
        bool dusk = _hour >= 0 && _hour < _world.Clock.DuskHour && _world.Clock.Hour >= _world.Clock.DuskHour;
        _hour = _world.Clock.Hour;
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(c => c.Area != null && !c.IsDead).ToList())
        {
            if (Held(c) is not { } heart) continue;
            HitPoints.Damage(_world, c, heart.Id, new Dictionary<int, int> { [Cold] = Random.Shared.Next(1, 5) + 1 }, 0);
            if (dusk) Winter(_world, c, heart);
        }
    }

    /// <summary>The fimbulwinter of this day, if the heart has not made it yet and its bearer is out of doors.</summary>
    public static bool Winter(World w, Creature bearer, Item heart)
    {
        if (bearer.Area is not { IsInterior: false } area || heart.Locals.Ints.GetValueOrDefault(DayLocal) == Today(w)) return false;
        heart.Locals.Ints[DayLocal] = Today(w);
        var env = WorldObjects.AreaSettings.Of(w, area);
        env.WeatherOverride = Snow;
        w.Output?.Notify("weather", area, WorldObjects.WeatherSystem.Data(area, env));
        return true;
    }
}
