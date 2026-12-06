using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The paradise of a Rod of Security while it stands (request 397, <see cref="ForkRods.Secure"/>): a new game day heals those in it twice the natural
/// rate, and when its last day comes (or nobody is left in it) it sends them back where they stood and goes. Everything it needs is on the area
/// itself (the ints OW_ROD_SAFE_ROD, OW_ROD_SAFE_UNTIL, OW_ROD_SAFE_HEALED), so a saved game that was made with a paradise open takes it up where
/// it was: nothing but the area's own variables is kept in a timer.
/// </summary>
public sealed class ForkRodSecurity : IWorldSystem
{
    /// <summary>The area's int: the world day those in it were last healed on.</summary>
    public const string HealedLocal = "OW_ROD_SAFE_HEALED";
    /// <summary>The area a paradise is a copy of (the engine's own meadow, or a module's area of this name), and the tag of the waypoint they arrive at.</summary>
    public const string Blueprint = "ow_paradise", EntryTag = "OW_PARADISE_ENTRY";
    const float Interval = 30f;

    /// <summary>
    /// The engine's own paradise (<c>ow_paradise</c>: a 4 by 4 meadow of the original's rural tileset with a fountain, a bench and some trees, always
    /// day, an entry waypoint <see cref="EntryTag"/>), at the bottom of the resource stack: a module that has an area of this name keeps it. Put in the
    /// first time a paradise is opened in a world, as the engine's home is (<see cref="ForkHomes.EnsureTemplate"/>).
    /// </summary>
    public static void EnsureTemplate(World w)
    {
        const string Name = "engine paradise template";
        if (w.Resources.Sources.Any(s => s.Description == Name)) return;
        var src = new MemorySource(Name);
        var asm = typeof(ForkRodSecurity).Assembly;
        foreach (var (file, type) in new[] { (Blueprint + ".are", ResType.Are), (Blueprint + ".git", ResType.Git), (Blueprint + ".gic", ResType.Gic) })
        {
            using var stream = asm.GetManifestResourceStream("ow_paradise/" + file);
            if (stream == null) return;
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            src.Set(ResKey.Of(Path.GetFileNameWithoutExtension(file), type), copy.ToArray());
        }
        w.Resources.Add(src);
        w.Resources.ClearCaches();
    }

    readonly World _w;
    float _timer;

    public ForkRodSecurity(World w) => _w = w;
    public int Order => 109;

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = Interval;
        Tick();
    }

    /// <summary>Looks at every paradise that stands: heals for the days that have gone by, and ends the ones whose time is up or that are empty.</summary>
    public void Tick()
    {
        int today = (int)_w.Clock.DayNumber;
        foreach (var paradise in _w.Areas.Where(a => !a.IsDestroyed && a.Locals.Ints.GetValueOrDefault(ForkRods.SafeRodLocal) != 0).ToList())
        {
            int healed = paradise.Locals.Ints.GetValueOrDefault(HealedLocal, today);
            if (today > healed)
            {
                foreach (var o in paradise.Objects.OfType<Creature>().Where(o => !o.IsDead).ToList())
                {
                    HitPoints.Heal(_w, o, 2 * Math.Max(1, o.TotalLevel) * (today - healed));
                    ForkAbilityRecovery.Recover(_w, o, 2 * (today - healed));   // natural healing twice as quick: two points of ability damage a day
                }
                Mark(paradise, today);
            }
            if (today >= paradise.Locals.Ints.GetValueOrDefault(ForkRods.SafeUntilLocal) || !paradise.Objects.OfType<Creature>().Any()) ForkRods.Leave(_w, paradise);
        }
    }

    /// <summary>The paradise was healed on this day.</summary>
    public static void Mark(Area paradise, int day)
    {
        paradise.Locals.Ints[HealedLocal] = day;
        paradise.Locals.Touch(HealedLocal);
    }
}
