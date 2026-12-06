using OpenWinter.Game.Objects;
using OpenWinter.Net;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 503: a flier's take-off, landing, glide and dive are shown with clips of their own (request 502 lets a model
/// borrowed for an appearance bring them: fork_motion_app.2da lists the appearances that have a flight model). Both
/// rule sets; only what clients see, nothing is saved. Watching creatures whose appearance fork_motion_app names for
/// flying (without such rows nothing is watched), it says:
/// <list type="bullet">
/// <item>off the ground (a flight height above a hover, or <see cref="ForkFlight"/>'s state, a fall included):
/// <see cref="Takeoff"/> once;</item>
/// <item>back on it (any way: landing, sinking down, hitting the ground after being brought down): <see cref="Land"/> once;</item>
/// <item>gliding (<see cref="ForkFlight.Gliding"/>): <see cref="Glide"/> in a loop until it stops; diving
/// (<see cref="ForkFlight.IsDiving"/>): <see cref="Dive"/> in a loop (the dive's before the glide's), until it ends. A loop
/// begins after the take-off clip's <see cref="TakeoffSeconds"/>, so a glide from the first moment doesn't cut it off.</item>
/// </list>
/// The clips go by name (the clients' PlayAnimation with a clip name); a model without the clip does nothing, and the
/// client ends a loop on an empty name. A creature already in the air when first watched is not shown taking off.
/// </summary>
public sealed class ForkFlightClips : IWorldSystem
{
    public const string Takeoff = "ow_takeoff", Land = "ow_land", Glide = "ow_glide", Dive = "ow_dive";
    public const float TakeoffSeconds = 1.5f, LoopSeconds = 600, Interval = 0.25f;
    public const string Table = "fork_motion_app";

    public int Order => 200;

    sealed class Air { public bool Aloft, Glide, Dive; public double QuietUntil; }

    readonly World _w;
    readonly Dictionary<uint, Air> _air = new();
    float _wait;
    HashSet<int>? _listed;
    /// <summary>Tests say which appearances have flight clips; null reads fork_motion_app.2da.</summary>
    public HashSet<int>? Appearances;

    public ForkFlightClips(World w) => _w = w;

    /// <summary>The appearances fork_motion_app.2da gives a flying (motion 1) model.</summary>
    HashSet<int> Listed()
    {
        if (Appearances != null) return Appearances;
        if (_listed is { Count: > 0 }) return _listed;
        var set = new HashSet<int>();
        var table = _w.Resources.TwoDA(Table);
        for (int row = 0; row < table.RowCount; row++)
            if (table.GetInt(row, "Motion", 0) == Net.Appearance.MotionFlying && table.GetInt(row, "Appearance", -1) is >= 0 and var a) set.Add(a);
        return _listed = set;
    }

    /// <summary>Off the ground by the height a script or spell gave it, or by the flight rules (a fall counts).</summary>
    public static bool Aloft(Creature c) => CreatureRules.FlyHeight(c) > CreatureRules.HoverHeight || ForkFlight.IsAloft(c);

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        var listed = Listed();
        if (listed.Count == 0) { _air.Clear(); return; }
        var flight = _w.System<ForkFlight>();
        foreach (var c in _w.AllObjects.OfType<Creature>().Where(x => listed.Contains(x.AppearanceType)).ToList()) Watch(c, flight);
        foreach (uint id in _air.Keys.Where(id => _w.Get(id) is not Creature).ToList()) _air.Remove(id);
    }

    void Watch(Creature c, ForkFlight flight)
    {
        bool aloft = Aloft(c);
        bool glide = aloft && c.Locals.Ints.GetValueOrDefault(ForkFlight.StateLocal) == ForkFlight.Gliding;
        bool dive = aloft && flight.IsDiving(c.Id);
        if (!_air.TryGetValue(c.Id, out var a)) { _air[c.Id] = new Air { Aloft = aloft, Glide = glide, Dive = dive }; return; }
        if (aloft != a.Aloft)
        {
            a.Aloft = aloft;
            a.Glide = a.Dive = false;
            if (aloft) a.QuietUntil = _w.Time + TakeoffSeconds;
            Play(c, aloft ? Takeoff : Land, 0);
            return;
        }
        if (!aloft || _w.Time < a.QuietUntil || glide == a.Glide && dive == a.Dive) return;
        a.Glide = glide;
        a.Dive = dive;
        if (dive) Play(c, Dive, LoopSeconds);
        else if (glide) Play(c, Glide, LoopSeconds);
        else Play(c, "", 0);   // an empty name ends a loop
    }

    void Play(Creature c, string clip, float seconds)
    {
        if (c.IsDead && clip.Length > 0) return;
        _w.Output?.PlayAnimationClip(c, clip, 1, seconds);
    }
}
