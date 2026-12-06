using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The Monster Manual's special moves of big and watery creatures (A5's requests 373-375; tabletop rules only, nothing under
/// OW_RULES_CLASSIC). All are set by creature locals, which a blueprint or a script gives.
/// <para><b>Trample (373)</b>: the creature string <see cref="TrampleLocal"/> is the damage dice (2d6+15). While the creature moves
/// (a charge or a walk), each enemy at least one size smaller (the book's glossary) that it passes within <see cref="TrampleReach"/> metres of
/// takes the dice as bludgeoning damage, once a round (6 seconds), unless it chooses: a Reflex save, DC 10 + half its Hit Dice + its Strength
/// modifier, halves the damage; or an attack of opportunity at -4 instead of the save, the damage then whole. The creature int
/// <see cref="TrampleAooLocal"/> on the victim is the choice (1 the attack, 0 the save); unset, a creature that is not a player's chooses
/// the better one itself (the attack only when it threatens the trampler and would pass the save 30% of the time or less), and a player's saves.</para>
/// <para><b>Ink cloud (374)</b>: the creature int <see cref="InkLocal"/> is the radius in feet. A swimmer lets out a cloud of ink
/// where it is, once a day (a game day since <see cref="InkAtLocal"/>), for a minute (60 seconds), as a free action: by <see cref="Ink"/>
/// (a script) or on its own when something hurts it in the water. A creature inside the cloud has 50% concealment
/// (<see cref="Conceals"/>, asked by the combat rules). The creature int <see cref="InkVfxLocal"/> (a visualeffects.2da row) shows the cloud for its minute.</para>
/// <para><b>Jet (375)</b>: the creature int <see cref="JetLocal"/> is the feet; <see cref="Jet"/> sends a swimmer that far in a
/// straight line (away from a given creature, else backwards) once a minute, stopping where the water ends. A creature that is not
/// a player's (request 385) jets on its own when it swims, an enemy is within <see cref="JetFoeReach"/> metres and it is besieged (two
/// enemies within that reach) or below half its hit points; it shoots away from the nearest enemy. The Dungeon Master action "jet"
/// does it by hand. The creature int <see cref="JetNoAiLocal"/> (1) keeps it for scripts only.</para>
/// <para><b>Stampede (384)</b>: a creature with the int <see cref="StampedeLocal"/> = 1 is one of a herd. When one of them is hurt, or
/// <see cref="Stampede"/> is called for it (a script: scared), every herd member within <see cref="StampedeRange"/> metres of it
/// that is no enemy of it, not a follower and not already running, runs the same straight way off, away from what hurt or
/// scared it (the nearest enemy within 20 metres, else backwards), <see cref="StampedeFeetLocal"/> feet (default 60) over
/// about eight seconds. Meanwhile it tramples what is in its way and at least a size smaller (not a herd member): the
/// creature string <see cref="TrampleLocal"/> as the dice, else 2d6, bludgeoning; a Reflex save of DC
/// <see cref="StampedeDcLocal"/> (default 24) halves it. Each victim is tried once a round.</para>
/// </summary>
public sealed class ForkAquatic : IWorldSystem
{
    public const string TrampleLocal = "OW_TRAMPLE", InkLocal = "OW_INK_CLOUD", InkAtLocal = "OW_INK_AT", InkVfxLocal = "OW_INK_VFX", TrampleAooLocal = "OW_TRAMPLE_AOO", JetLocal = "OW_JET_FT", JetAtLocal = "OW_JET_AT", JetNoAiLocal = "OW_JET_NO_AI";
    public const string StampedeLocal = "OW_STAMPEDE", StampedeDcLocal = "OW_STAMPEDE_DC", StampedeFeetLocal = "OW_STAMPEDE_FT";
    public const float StampedeRange = 9.144f, StampedeSeconds = 8f;
    public const float JetFoeReach = 3f, TrampleReach = 1.5f, FeetToMetres = 0.3048f, TrampleRound = 6f;
    public const int Done = 1, NotApplicable = 0, NotInWater = -1, NotYet = -2, Classic = -5;
    const float Interval = 0.2f;

    readonly World _w;
    float _timer;
    readonly Dictionary<uint, Vector3> _last = new();
    readonly Dictionary<(uint, uint), double> _tried = new();
    readonly Dictionary<uint, int> _hp = new();
    readonly Dictionary<uint, int> _herdHp = new();
    readonly Dictionary<uint, double> _running = new();
    readonly List<Cloud> _clouds = new();

    sealed record Cloud(Area Area, Vector3 Centre, float Radius, double Until);

    public ForkAquatic(World w) => _w = w;
    public int Order => 102;

    static bool On(World w) => Combat.ForkClassRules.Pnp(w);

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = Interval;
        if (!On(_w)) { if (_clouds.Count > 0) _clouds.Clear(); return; }
        _clouds.RemoveAll(c => _w.Time >= c.Until);
        foreach (var area in _w.Areas.ToArray())
            foreach (var o in area.Objects.ToArray())
            {
                if (o is not Creature c || c.IsDead) continue;
                if (c.Locals.Ints.GetValueOrDefault(StampedeLocal) == 1)
                {
                    WatchHerd(c);
                    if (_running.TryGetValue(c.Id, out double until) && _w.Time < until) { StampedeTrample(c, area); continue; }
                }
                if (c.Locals.Strings.TryGetValue(TrampleLocal, out var dice) && dice.Length > 0) Trample(c, dice, area);
                if (c.Locals.Ints.GetValueOrDefault(InkLocal) > 0) WatchInk(c);
                if (c.Locals.Ints.GetValueOrDefault(JetLocal) > 0 && !c.IsPC) WatchJet(c, area);
            }
    }

    // ---------------------------------------------------------------------------------------------- trample (373)

    void Trample(Creature c, string dice, Area area)
    {
        var now = c.Position;
        if (!_last.TryGetValue(c.Id, out var before)) { _last[c.Id] = now; return; }
        _last[c.Id] = now;
        var move = new Vector2(now.X - before.X, now.Y - before.Y);
        if (move.LengthSquared() < 0.0004f || move.LengthSquared() > 400f) return;       // standing, or a jump somewhere else
        foreach (var o in area.Objects.ToArray())
        {
            if (o is not Creature v || v == c || v.IsDead || c.IsDead || c.Size - v.Size < 1 || !_w.Factions.IsEnemyOf(c, v)) continue;
            if (SegmentDistance(new Vector2(before.X, before.Y), new Vector2(now.X, now.Y), new Vector2(v.Position.X, v.Position.Y)) > TrampleReach) continue;
            if (_tried.TryGetValue((c.Id, v.Id), out double at) && _w.Time - at < TrampleRound) continue;
            _tried[(c.Id, v.Id)] = _w.Time;
            // The book lets the victim choose: an attack of opportunity at -4 (and the damage whole), or a Reflex save (a pass halves it).
            // OW_TRAMPLE_AOO on the victim says which (1 attack, 0 save); unset, a creature that is not a player's chooses the better one itself.
            int dc = 10 + Math.Max(ForkMonsterClass.HitDice(_w, c), 0) / 2 + CreatureRules.AbilityModifier(_w, c, NwRules.AbilityStr);
            bool wantsAoo = v.Locals.Ints.TryGetValue(TrampleAooLocal, out int pick) ? pick == 1
                : !v.IsPC && dc - CreatureRules.SavingThrow(_w, v, 2, NwRules.SaveTypeAll, c) >= 15;      // a save it would pass 30% of the time or less: strike instead
            bool aoo = wantsAoo && _w.System<CombatSystem>().OpportunityWithPenalty(v, c, 4);
            if (aoo) { int whole = ForkGraft.Roll(dice); if (whole > 0 && !v.IsDead) HitPoints.Damage(_w, v, c.Id, whole, CombatK.DamageBludgeoning); continue; }
            bool saved = CreatureRules.RollSave(_w, v, 2, dc, NwRules.SaveTypeAll, c, ForkGraft.Die is { } die ? n => die(n) - 1 : null) != CreatureRules.SaveFailed;
            int amount = ForkGraft.Roll(dice);
            if (saved) amount /= 2;
            if (amount > 0) HitPoints.Damage(_w, v, c.Id, amount, CombatK.DamageBludgeoning);
        }
        if (_tried.Count > 512) { double cut = _w.Time - TrampleRound; foreach (var k in _tried.Where(p => p.Value < cut).Select(p => p.Key).ToList()) _tried.Remove(k); }
    }

    static float SegmentDistance(Vector2 a, Vector2 b, Vector2 p)
    {
        var ab = b - a;
        float t = ab.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
        return Vector2.Distance(p, a + ab * t);
    }

    // ---------------------------------------------------------------------------------------------- stampede (384)

    /// <summary>A herd member that is hurt sets the herd off.</summary>
    void WatchHerd(Creature c)
    {
        int hp = c.CurrentHitPoints;
        bool hurt = _herdHp.TryGetValue(c.Id, out int was) && hp < was;
        _herdHp[c.Id] = hp;
        // A herd member that is frightened (a fear spell, an effect of fear) is scared as much as one that is hurt (MM: "stampede when frightened"), and runs from whoever did it.
        if (!hurt && c.Effects.FirstOrDefault(e => e.Type == CombatK.EffectFrightened) is { } scare && !(_running.TryGetValue(c.Id, out double scared) && _w.Time < scared))
        {
            Stampede(_w, c, _w.Get(scare.Creator));
            return;
        }
        if (hurt && !(_running.TryGetValue(c.Id, out double until) && _w.Time < until)) Stampede(_w, c, null);
    }

    /// <summary>
    /// Sets the herd of <paramref name="source"/> running: how many ran (0 not a herd member or nobody could; -5 classic rules).
    /// <paramref name="from"/> is what scared it; null: the nearest enemy, else backwards.
    /// </summary>
    public static int Stampede(World w, Creature source, GameObject? from)
    {
        if (!On(w)) return Classic;
        if (source.Locals.Ints.GetValueOrDefault(StampedeLocal) != 1 || source.Area is not { } area) return NotApplicable;
        var self = w.System<ForkAquatic>();
        var origin = new Vector2(source.Position.X, source.Position.Y);
        if (from == null || from.Area != area)
        {
            from = null;
            float best = 20f;
            foreach (var o in area.Objects)
                if (o is Creature e && !e.IsDead && w.Factions.IsEnemyOf(source, e) && Vector2.Distance(origin, new Vector2(e.Position.X, e.Position.Y)) is var d && d < best) { best = d; from = e; }
        }
        var dir = from != null ? origin - new Vector2(from.Position.X, from.Position.Y) : Vector2.Zero;
        dir = dir.LengthSquared() > 1e-6f ? Vector2.Normalize(dir) : new Vector2(-MathF.Cos(source.Facing), -MathF.Sin(source.Facing));
        int ran = 0;
        foreach (var o in area.Objects.ToArray())
        {
            if (o is not Creature m || m.IsDead || m.Locals.Ints.GetValueOrDefault(StampedeLocal) != 1 || m.Master != GameObject.InvalidId) continue;
            if (Vector2.Distance(origin, new Vector2(m.Position.X, m.Position.Y)) > StampedeRange) continue;
            if (m != source && (w.Factions.IsEnemyOf(source, m) || w.Factions.IsEnemyOf(m, source))) continue;
            if (self._running.TryGetValue(m.Id, out double until) && w.Time < until) continue;
            int feet = m.Locals.Ints.GetValueOrDefault(StampedeFeetLocal) is > 0 and var f ? f : 60;
            var to = Destination(area, m.Position, dir, feet * FeetToMetres);
            self._running[m.Id] = w.Time + StampedeSeconds;
            ActionQueues.Clear(w, m);
            m.Actions.Add(new MoveAction { Target = to, Run = true });
            ran++;
        }
        return ran;
    }

    /// <summary>
    /// Where a running herd member heads: the point <paramref name="metres"/> away along <paramref name="dir"/>, set onto the ground the walkmesh has; when there is none there (a wall, a cliff, a lake)
    /// the direction is turned a little each way (30, 60, 90 degrees) until there is, so the herd bends round what is in its way instead of running into it. The straight point when nowhere is walkable.
    /// </summary>
    static Vector3 Destination(Area area, Vector3 from, Vector2 dir, float metres)
    {
        foreach (float turn in new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f })
        {
            float a = turn * MathF.PI / 180f, cos = MathF.Cos(a), sin = MathF.Sin(a);
            var d = new Vector2(dir.X * cos - dir.Y * sin, dir.X * sin + dir.Y * cos);
            var p = new Vector3(from.X + d.X * metres, from.Y + d.Y * metres, from.Z);
            if (area.Walkmesh.NearestWalkable(p, 2f) is { } ground && Vector2.Distance(new Vector2(ground.X, ground.Y), new Vector2(p.X, p.Y)) <= 2f) return ground;
        }
        return new Vector3(from.X + dir.X * metres, from.Y + dir.Y * metres, from.Z);
    }

    void StampedeTrample(Creature c, Area area)
    {
        var now = c.Position;
        if (!_last.TryGetValue(c.Id, out var before)) { _last[c.Id] = now; return; }
        _last[c.Id] = now;
        var move = new Vector2(now.X - before.X, now.Y - before.Y);
        if (move.LengthSquared() < 0.0004f || move.LengthSquared() > 400f) return;
        string dice = c.Locals.Strings.GetValueOrDefault(TrampleLocal) is { Length: > 0 } own ? own : "2d6";
        int dc = c.Locals.Ints.TryGetValue(StampedeDcLocal, out int set) && set > 0 ? set : 24;
        foreach (var o in area.Objects.ToArray())
        {
            if (o is not Creature v || v == c || v.IsDead || c.IsDead || c.Size - v.Size < 1 || v.Locals.Ints.GetValueOrDefault(StampedeLocal) == 1) continue;
            if (SegmentDistance(new Vector2(before.X, before.Y), new Vector2(now.X, now.Y), new Vector2(v.Position.X, v.Position.Y)) > TrampleReach) continue;
            if (_tried.TryGetValue((c.Id, v.Id), out double at) && _w.Time - at < TrampleRound) continue;
            _tried[(c.Id, v.Id)] = _w.Time;
            int amount = ForkGraft.Roll(dice);
            if (CreatureRules.RollSave(_w, v, 2, dc, NwRules.SaveTypeAll, c, ForkGraft.Die is { } die ? n => die(n) - 1 : null) != CreatureRules.SaveFailed) amount /= 2;
            if (amount > 0) HitPoints.Damage(_w, v, c.Id, amount, CombatK.DamageBludgeoning);
        }
    }

    // ---------------------------------------------------------------------------------------------- ink cloud (374)

    /// <summary>A swimmer with an ink cloud that is hurt lets it out (the hit points fell since the last look).</summary>
    void WatchInk(Creature c)
    {
        int hp = c.CurrentHitPoints;
        bool hurt = _hp.TryGetValue(c.Id, out int was) && hp < was;
        _hp[c.Id] = hp;
        if (hurt && CreatureRules.IsSwimming(_w, c)) Ink(_w, c);
    }

    /// <summary>Lets the cloud out: <see cref="Done"/>, or why not (<see cref="NotApplicable"/> none, <see cref="NotInWater"/>, <see cref="NotYet"/> used within a day).</summary>
    public static int Ink(World w, Creature c)
    {
        if (!On(w)) return Classic;
        int feet = c.Locals.Ints.GetValueOrDefault(InkLocal);
        if (feet <= 0 || c.Area == null) return NotApplicable;
        if (!CreatureRules.IsSwimming(w, c)) return NotInWater;
        var self = w.System<ForkAquatic>();
        long day = 24L * w.Clock.HourMs, at = long.TryParse(c.Locals.Strings.GetValueOrDefault(InkAtLocal), out long l) ? l : long.MinValue / 2;
        if (w.Clock.TotalMs - at < day) return NotYet;
        c.Locals.Strings[InkAtLocal] = w.Clock.TotalMs.ToString();
        self._clouds.Add(new Cloud(c.Area, c.Position, feet * FeetToMetres, w.Time + 60));
        if (c.Locals.Ints.GetValueOrDefault(InkVfxLocal) is > 0 and var vfx)                                   // the cloud's look: a visualeffects.2da row on the spot
        {
            float[] zero = { 0, 0, 0 };
            w.Output?.Notify("vfx", c.Area, new { vfx, miss = false, scale = 1f, pos = new[] { c.Position.X, c.Position.Y, c.Position.Z }, facing = 0f, translate = zero, rotate = zero, duration = 60f, id = 0L });
        }
        return Done;
    }

    /// <summary>Whether the creature stands inside an ink cloud (the combat rules give it 50% concealment).</summary>
    public static bool Conceals(World w, GameObject target)
    {
        if (target.Area == null || w.System<ForkAquatic>() is not { _clouds.Count: > 0 } self) return false;
        foreach (var cl in self._clouds)
            if (cl.Area == target.Area && Vector2.Distance(new Vector2(cl.Centre.X, cl.Centre.Y), new Vector2(target.Position.X, target.Position.Y)) <= cl.Radius && Math.Abs(cl.Centre.Z - target.Position.Z) <= cl.Radius)
                return true;
        return false;
    }

    // ---------------------------------------------------------------------------------------------- jet (375)

    /// <summary>A swimmer with a jet that is besieged, or hurt to below half its hit points, with an enemy close, shoots away (request 385).</summary>
    void WatchJet(Creature c, Area area)
    {
        if (c.Locals.Ints.GetValueOrDefault(JetNoAiLocal) != 0 || !CreatureRules.IsSwimming(_w, c)) return;
        Creature? nearest = null;
        float best = float.MaxValue;
        int near = 0;
        foreach (var o in area.Objects)
            if (o is Creature v && v != c && !v.IsDead && _w.Factions.IsEnemyOf(c, v))
            {
                float d = Vector3.Distance(c.Position, v.Position);
                if (d > JetFoeReach) continue;
                near++;
                if (d < best) { best = d; nearest = v; }
            }
        if (nearest == null) return;
        int max = Math.Max(1, c.MaxHitPoints);
        if (near >= 2 || c.CurrentHitPoints * 2 < max) Jet(_w, c, nearest);
    }

    /// <summary>
    /// The jet: <see cref="Done"/>, or why not (<see cref="NotApplicable"/> none, <see cref="NotInWater"/>, <see cref="NotYet"/> within a minute of the last).
    /// <paramref name="from"/> is what it shoots away from; null: backwards.
    /// </summary>
    public static int Jet(World w, Creature c, GameObject? from)
    {
        if (!On(w)) return Classic;
        int feet = c.Locals.Ints.GetValueOrDefault(JetLocal);
        if (feet <= 0 || c.Area is not { } area) return NotApplicable;
        if (!CreatureRules.IsSwimming(w, c)) return NotInWater;
        double at = double.TryParse(c.Locals.Strings.GetValueOrDefault(JetAtLocal), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double l) ? l : double.MinValue / 2;
        if (w.Time - at < 60) return NotYet;
        var dir = from != null && from.Area == area ? new Vector2(c.Position.X - from.Position.X, c.Position.Y - from.Position.Y) : Vector2.Zero;
        dir = dir.LengthSquared() > 1e-6f ? Vector2.Normalize(dir) : new Vector2(-MathF.Cos(c.Facing), -MathF.Sin(c.Facing));
        var swim = area.Walkmesh.Swimming;
        var spot = c.Position;
        float total = feet * FeetToMetres;
        for (float d = 0.5f; d <= total + 0.01f; d += 0.5f)
        {
            float x = c.Position.X + dir.X * d, y = c.Position.Y + dir.Y * d;
            if (swim.GroundHeight(x, y, spot.Z) is not { } z || area.Walkmesh.GroundHeight(x, y, z) != null) break;     // the water ends
            spot = new Vector3(x, y, z);
        }
        c.Locals.Strings[JetAtLocal] = w.Time.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (spot != c.Position) w.AddToArea(c, area, spot, c.Facing, exact: true, enterEvent: false);
        return Done;
    }
}
