using System.Numerics;
using System.Runtime.CompilerServices;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Flying under a creature's own power (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC, or the Flight sub-rule left out, turns it off and
/// brings a flier down). <see cref="CreatureRules.FlyLocal"/> is only a height above the ground; this decides when a creature
/// may take off, how high and fast it goes, and when it comes down. A script says what the creature can do and what it wants:
/// <list type="bullet">
/// <item>OW_FLY_SPEED fly speed in feet; OW_FLY_MAN maneuverability, 1 clumsy to 5 perfect (3, average, without one);</item>
/// <item>OW_FLY_LOAD the heaviest load it still flies under, 0 light (without one), 1 medium, 2 heavy; OW_FLY_SPEED_MEDIUM its fly
/// speed under a medium or heavier load (without one, OW_FLY_SPEED) (接口 209);</item>
/// <item>OW_FLY_HD hit dice needed to fly; OW_FLY_FREE_HD hit dice from which flying doesn't tire (without it, never tires);</item>
/// <item>OW_GLIDE glide speed in feet (wings that hold when their owner can't beat them);</item>
/// <item>OW_FLY_HEIGHT cruising height in decimetres (45 without one);</item>
/// <item>OW_FLY_WANT set to fly, removed to land; OW_FLY_EXERT set to fly on past the safe rounds; OW_DIVE the creature to dive at.</item>
/// </list>
/// Request 583: an item worn gives its wearer a fly speed too: the item integer OW_FLY_SPEED (feet), OW_FLY_MAN (maneuverability), and, in an
/// area whose string OW_MANIFEST_ZONE is the item's string OW_FLY_ZONE (a Sharn manifest zone), OW_FLY_ZONE_PCT percent of the speed (150 without one).
/// The wearer flies with the best of its own speed and its worn items'; a script puts the numbers on the item.
/// OW_FLY_HOVER 1 hovers whatever the maneuverability (the Hover feat). A monster's numbers (MM "fly 150 ft. (poor)") are
/// written into these locals by fork_monster.2da when it enters the world (J's line, request 200) or by its script. When it
/// takes off is the script's or the AI's (OW_FLY_WANT), or its player's: a creature with a fly speed gets the action mode
/// <see cref="Mode"/> ("Fly", request 204) to take off and land when it likes (d20 SRD: a flier takes off and lands freely),
/// unless a script of its own manages it (OW_FLY_OWNED). Aloft, the player's ordinary moves fly, and an attack on a
/// creature far enough below is a dive.
/// The rules are the d20 SRD's (Movement, Special Abilities: Fly; Environment: Falling), and for tiring wings and gliding the
/// raptoran's and dragonborn's. A creature that doesn't have perfect maneuverability can't turn as it pleases but along the SRD's turning
/// rates and climb and dive angles (ForkFlight.Air.cs); the roof of an interior or underground area (the ceiling table, request 58) keeps it low; wind blows it off
/// course (ForkWind); a friend aloft may catch it as it falls.
/// </summary>
public sealed partial class ForkFlight : IWorldSystem
{
    public const string SpeedLocal = "OW_FLY_SPEED", ManeuverLocal = "OW_FLY_MAN", HitDiceLocal = "OW_FLY_HD", TirelessLocal = "OW_FLY_FREE_HD",
        GlideLocal = "OW_GLIDE", HeightLocal = "OW_FLY_HEIGHT", WantLocal = "OW_FLY_WANT", ExertLocal = "OW_FLY_EXERT",
        DiveLocal = "OW_DIVE", DiveAnyWeaponLocal = "OW_DIVE_ANY", HoverLocal = "OW_FLY_HOVER", LoadLocal = "OW_FLY_LOAD", LoadedSpeedLocal = "OW_FLY_SPEED_MEDIUM", OwnedLocal = "OW_FLY_OWNED";
    /// <summary>ACTION_MODE_FLY, a fork number past the original's modes (100 is running): take off while on, land when off.</summary>
    public const int Mode = 101;
    /// <summary>Kept by this system: 1 flying, 2 gliding, 3 coming down; and what the creature has flown today.</summary>
    public const string StateLocal = "OW_FLY_STATE", DayLocal = "OW_FLY_DAY", SecondsLocal = "OW_FLY_SECS";
    const string DiveTag = "OW_DIVE_AC";
    public const int Clumsy = 1, Poor = 2, Average = 3, Good = 4, Perfect = 5;
    public const int Flying = 1, Gliding = 2, Sinking = 3;

    public const double RoundSeconds = 6, SafeSecondsADay = 600;
    public const float MetresPerFoot = 0.3048f;
    const float Interval = 0.25f, FallRate = 12f, HeadRoom = 1f, LowestHeight = 0.5f, TopHeight = 9f, FightHeight = 0.8f, FightRange = 10f, Jumped = 12f;
    const int DefaultHeight = 45;

    /// <summary>What a flight needs to remember between ticks; a reloaded creature starts a new round.</summary>
    sealed class Flight
    {
        public Vector3 At;
        public float Moved, Altitude, Glide, FellFrom, Second;
        public double RoundStart;
        public int Rounds;
        public bool Falling;
        /// <summary>The way it was going on the ground (unit vector) and for how long it has stood still, in ticks; how far it has been held to its turn.</summary>
        public Vector2 Heading;
        public bool HasHeading, Reversing;
        public int Still;
        /// <summary>Level flight (m) it still owes after a descent before it may climb.</summary>
        public float Turned, Need;
        /// <summary>Metres the wind still blows it, and the way.</summary>
        public float Push;
        public Vector2 PushDir;
    }

    sealed class Dive { public uint Target; public double Until; }

    readonly World _world;
    readonly Dictionary<uint, Flight> _flights = new();
    readonly Dictionary<uint, Dive> _dives = new();
    static readonly ConditionalWeakTable<AttackContext, object> DiveSwings = new();
    float _wait;
    bool _shown;
    /// <summary>Rolls falling damage (tests replace it).</summary>
    public IDice Dice = new RandomDice();

    public ForkFlight(World world) { _world = world; }

    // Request 541: the catch is one of the handlers ForkFall asks before it deals damage (every source: climb, flight, push, release).
    static ForkFlight() => ForkFall.Absorb += (w, c, metres, _) => w.Systems.OfType<ForkFlight>().FirstOrDefault()?.Catch(c, metres) ?? false;

    static int Int(Creature c, string name, int fallback = 0) => c.Locals.Ints.GetValueOrDefault(name, fallback);

    // ------------------------------------------------------------------ what the creature is capable of
    /// <summary>
    /// One of the creature's flight numbers, from its locals (a monster gets them from fork_monster.2da when it enters the
    /// world, or from its script). The world is kept for callers that may later want rules of their own.
    /// </summary>
    public static int Stat(World? w, Creature c, string local, string column, int fallback = 0)
    {
        int own = Int(c, local, fallback);
        if (local == SpeedLocal && own > 0) own = ForkTemplates.FlySpeedMul(c, own);   // request 590: FlySpeedMul
        if (c.Equipment.Count == 0 || local is not (SpeedLocal or ManeuverLocal)) return own;
        var (speed, man) = WornFlight(c);
        if (local == SpeedLocal) return Math.Max(own, speed);
        return speed > Int(c, SpeedLocal) && man > 0 ? man : own;
    }

    public const string ItemSpeedLocal = "OW_FLY_SPEED", ItemManeuverLocal = "OW_FLY_MAN", ItemZoneLocal = "OW_FLY_ZONE", ItemZonePctLocal = "OW_FLY_ZONE_PCT", ZoneLocal = "OW_MANIFEST_ZONE";

    /// <summary>The best fly speed (feet, at its zone's percent where the area is the item's zone) and its maneuverability among the items the creature wears (request 583).</summary>
    public static (int Speed, int Maneuver) WornFlight(Creature c)
    {
        int speed = 0, man = 0;
        string zone = c.Area?.Locals.Strings.GetValueOrDefault(ZoneLocal, "") ?? "";
        foreach (var item in c.Equipment.Values)
        {
            if (item.IsDestroyed) continue;
            int feet = item.Locals.Ints.GetValueOrDefault(ItemSpeedLocal);
            if (feet <= 0) continue;
            if (zone.Length > 0 && item.Locals.Strings.GetValueOrDefault(ItemZoneLocal, "").Equals(zone, StringComparison.OrdinalIgnoreCase))
                feet = feet * Math.Max(0, item.Locals.Ints.GetValueOrDefault(ItemZonePctLocal, 150)) / 100;
            if (feet > speed) { speed = feet; man = item.Locals.Ints.GetValueOrDefault(ItemManeuverLocal); }
        }
        return (speed, man);
    }

    public static bool HasWings(World w, Creature c) => Stat(w, c, SpeedLocal, "Speed") > 0;
    /// <summary>接口 503: the creature is diving at something now.</summary>
    public bool IsDiving(uint id) => _dives.ContainsKey(id);
    /// <summary>In the air by these rules (not by a spell or a class ability that only sets OW_FLY).</summary>
    public static bool IsAloft(Creature c) => Int(c, StateLocal) != 0;
    static bool TooYoung(Creature c) => c.TotalLevel < Int(c, HitDiceLocal) && !SavantForm.Flies(c);
    public static int Maneuver(World? w, Creature c) => Math.Clamp(Stat(w, c, ManeuverLocal, "Maneuver", Average) + Int(c, ForkTemplates.FlyStepLocal), Clumsy, Perfect);
    /// <summary>Good maneuverability or better, or the Hover feat (OW_FLY_HOVER, the table's Hover).</summary>
    public static bool CanHover(World? w, Creature c) => Maneuver(w, c) >= Good || Stat(w, c, HoverLocal, "Hover") > 0;
    public static bool Tires(Creature c) => Int(c, TirelessLocal) is > 0 and var free && c.TotalLevel < free && !ForkFatigue.Immune(c) && !SavantForm.Flies(c);
    /// <summary>Rounds in a row the creature flies without tiring itself.</summary>
    public static int SafeRounds(Creature c) => Math.Max(1, CreatureRules.Modifier(c.Abilities[NwRules.AbilityCon]));
    /// <summary>Fatigued or exhausted, from flying or anything else.</summary>
    public static bool IsFatigued(World w, Creature c) => ForkFatigue.Felt(w, c) > 0;

    /// <summary>A speed in medium or heavy armour: two thirds, to the next 5 feet (30 becomes 20, 20 becomes 15, 70 becomes 50).</summary>
    public static int ArmouredSpeed(int feet) => (feet * 2 + 14) / 15 * 5;

    /// <summary>Medium armour starts at a base AC of 4.</summary>
    public static bool SlowedByArmour(World w, Creature c) => c.PolymorphForm is not { GearLocked: true } && CreatureRules.ArmourBaseAC(w, c) >= 4;

    public static int SpeedFeet(World w, Creature c)
    {
        int feet = Int(c, StateLocal) == Gliding && Stat(w, c, GlideLocal, "Glide") is > 0 and var glide ? glide
            : WingSpeed(w, c) is > 0 and var fly ? fly + ForkFeatGifts.Fly(w, c) + ForkTemplates.SpeedAdd(c, flying: true) : WingSpeed(w, c);
        return SlowedByArmour(w, c) ? ArmouredSpeed(feet) : feet;
    }

    /// <summary>Whether its load is light enough to fly (OW_FLY_LOAD: medium or heavy too; 3.5 loads are the load stages here).</summary>
    public static bool CanCarry(Creature c) => c.LoadStage <= Math.Clamp(Int(c, LoadLocal), 0, 2);

    /// <summary>Its fly speed in feet with its load: OW_FLY_SPEED_MEDIUM under a medium or heavier load, when it has one.</summary>
    public static int WingSpeed(World? w, Creature c) => c.LoadStage > 0 && Int(c, LoadedSpeedLocal) is > 0 and var loaded ? loaded : Stat(w, c, SpeedLocal, "Speed");

    /// <summary>Grappled or entangled: wings can't beat.</summary>
    public static bool IsBound(Creature c) => Int(c, GrappleSystem.PrcLocal) != 0
        || c.Effects.Any(e => e.Type is NwRules.EffectEntangle or NwRules.EffectCutsceneImmobilize);

    static bool IsOut(Creature c) => c.IsDead || c.IsDying || CombatVision.Helpless(c);

    /// <summary>An effect with this tag keeps the creature on the ground for as long as it lasts, and drops one in the air (request 677 A).</summary>
    public const string NoFlyTag = "OW_NOFLY";
    public static bool Grounded(Creature c) => c.Effects.Any(e => e.Tag == NoFlyTag);

    /// <summary>Why the creature can't fly now (a message for its player), or null. Being in the air already is not asked.</summary>
    public static string? Hindrance(World w, Creature c)
    {
        if (!w.Pnp(PnpRule.Flight) || !HasWings(w, c) || c.Area == null || IsOut(c)) return "You can't fly.";
        if (TooYoung(c)) return "You aren't strong enough to fly yet.";
        if (!CanCarry(c)) return "You carry too much to fly.";
        if (IsFatigued(w, c)) return "You are too tired to fly.";
        if (IsBound(c) || CreatureRules.IsBurrowing(c)) return "You can't spread your wings.";
        if (Grounded(c)) return "Something keeps you from flying.";
        return null;
    }

    // ------------------------------------------------------------------ the player's own take-off and landing
    /// <summary>
    /// Whether the creature has the Fly mode: tabletop rules, a fly speed, and no script managing its take-off and landing
    /// (OW_FLY_OWNED 1: a feat that toggles a form, say). Classic rules have no flight by these rules, so no mode.
    /// </summary>
    public static bool HasMode(World w, Creature c) => ForkRaceGaps.Tabletop(w) && HasWings(w, c) && Int(c, OwnedLocal) == 0;

    /// <summary>The Fly mode reads on while the creature wants to fly or is in the air by these rules (not coming down).</summary>
    public static bool ModeOn(Creature c) => Int(c, WantLocal) != 0 || IsAloft(c) && Int(c, StateLocal) != Sinking;

    /// <summary>Turns the Fly mode on (take off) or off (land); false when the creature has no such mode or can't fly now.</summary>
    public static bool SetMode(World w, Creature c, bool on)
    {
        if (!HasMode(w, c)) return false;
        if (on == ModeOn(c)) return true;
        if (on)
        {
            if (Hindrance(w, c) is { } why) { w.Output?.SendMessage(c, why); return false; }
            c.Locals.Ints[WantLocal] = 1;
        }
        else c.Locals.Ints.Remove(WantLocal);
        Requests.AbilityRequests.NotifyMode(w, c, Mode, on);
        return true;
    }

    /// <summary>
    /// A player's attack order on a creature while flying with the Fly mode: a dive if one can be made (high enough above,
    /// far enough, a piercing weapon, a clear way), as the dive of G3's fly script. True when it dived.
    /// </summary>
    public static bool DiveOnAttack(World w, Creature c, Creature target)
    {
        if (!HasMode(w, c) || Int(c, StateLocal) != Flying) return false;
        var flight = w.System<ForkFlight>();
        return flight.DiveHindrance(c, target) == null && flight.BeginDive(c, target.Id);
    }

    void ModeOff(Creature c)
    {
        if (c.IsPC && HasMode(_world, c)) Requests.AbilityRequests.NotifyMode(_world, c, Mode, false);
    }

    /// <summary>
    /// Cruising height (m): the creature's own, and under a roof (an interior or underground area) a metre below the ceiling: the area's
    /// OW_CEILING_M, else the fork_ceiling table's for its tileset, else 3 m (<see cref="CreatureRules.CeilingMetres"/>).
    /// </summary>
    public static float CruiseHeight(World w, Creature c)
    {
        float own = Math.Clamp(Int(c, HeightLocal, DefaultHeight) / 10f, LowestHeight, TopHeight);
        return c.Area is { } a && (a.IsInterior || a.IsUnderground) ? Math.Min(own, Math.Max(LowestHeight, CreatureRules.CeilingMetres(w, a) - HeadRoom)) : own;
    }

    // ------------------------------------------------------------------ hooks for movement
    /// <summary>The factor flying puts on movement in place of the race's and swimming's; null for a creature not aloft by these rules.</summary>
    public static float? SpeedFactor(World w, Creature c)
    {
        if (!IsAloft(c)) return null;
        return SpeedFeet(w, c) / CreatureRules.HumanSpeedFeet * (w.System<ForkFlight>()._dives.ContainsKey(c.Id) ? 2 : 1);
    }

    /// <summary>
    /// How fast it climbs or sinks (m/s): down at double speed, up at half (all of it with perfect maneuverability), and a
    /// creature that falls at once; null when not aloft by these rules.
    /// </summary>
    public static float? VerticalRate(Creature c, bool up, World? w = null)
    {
        if (!IsAloft(c)) return null;
        if (!up && (c.IsDead || Int(c, CreatureRules.FlyLocal) < 0)) return FeatherFalls(c) ? FeatherRate : FallRate;
        float level = WingSpeed(w, c) * MetresPerFoot / (float)RoundSeconds;
        return Math.Max(0.25f, level * (up ? Maneuver(w, c) == Perfect ? 1f : 0.5f : 2f));
    }

    // ------------------------------------------------------------------ the status strip (request 38)
    /// <summary>The status row's id; only the player's own flight by these rules is shown, not a height a spell set.</summary>
    public const string StatusId = "fly";
    static readonly string[] ManeuverWords = ["clumsy", "poor", "average", "good", "perfect"];

    /// <summary>What the player is told of their own flight: state and height, speed, maneuverability, and how long tiring wings still hold.</summary>
    public IEnumerable<StatusRow> Status(World w, Creature c)
    {
        if (!IsAloft(c) || c.IsDead) yield break;
        _flights.TryGetValue(c.Id, out var f);
        bool falling = f?.Falling == true;
        int state = Int(c, StateLocal);
        bool diving = _dives.ContainsKey(c.Id);
        var detail = new List<string>
        {
            $"Fly speed: {SpeedFeet(w, c) * (diving ? 2 : 1)} ft.",
            $"Maneuverability: {ManeuverWords[Maneuver(w, c) - 1]}.",
            CanHover(w, c) ? "You can hover." : "You can't hover: keep moving at half speed or more.",
        };
        if (diving) detail.Add("Diving: double speed.");
        var severity = StatusSeverity.Normal;
        if (c.Area is { } air && ForkWind.Speed(w, air, c.Position) is var mph && ForkWind.Force(mph) is var force and >= ForkWind.Strong)
        {
            detail.Add(force switch
            {
                ForkWind.Strong => $"Wind: strong, {mph} mph.",
                ForkWind.Severe => $"Wind: severe, {mph} mph.",
                ForkWind.Windstorm => $"Wind: windstorm, {mph} mph.",
                ForkWind.Hurricane => $"Wind: hurricane, {mph} mph.",
                _ => $"Wind: tornado, {mph} mph.",
            });
            if (ForkWind.Effect(force, c.Size, flying: true) != ForkWind.None) severity = StatusSeverity.Warning;
        }
        int max = 0, rounds = 0;
        if (Tires(c) && !falling && state == Flying)
        {
            rounds = f?.Rounds ?? 0;
            max = SafeRounds(c) * (Int(c, ExertLocal) != 0 ? 2 : 1);
            int secs = Int(c, SecondsLocal);
            detail.Add($"Rounds flown in a row: {rounds} of {max}.");
            detail.Add($"Flown today: {secs} of {(int)SafeSecondsADay} seconds.");
            if (rounds >= max - 1 || secs > SafeSecondsADay) severity = StatusSeverity.Warning;
        }
        // Halfway through a round without having made half its speed: it comes down at the round's end.
        if (f != null && !falling && state != Sinking && (state == Gliding || !CanHover(w, c))
            && w.Time - f.RoundStart >= RoundSeconds / 2 && f.Moved < SpeedFeet(w, c) * MetresPerFoot / 2)
        {
            severity = StatusSeverity.Warning;
            detail.Add("Too slow: move on or you will come down.");
        }
        if (falling)
        {
            severity = StatusSeverity.Danger;
            detail.Add(FeatherFalls(c) ? "You drift down slowly." : "You will be hurt when you hit the ground.");
        }
        yield return new StatusRow
        {
            Id = StatusId,
            Kind = max > 0 ? StatusKind.Bar : StatusKind.Text,
            Icon = falling ? "fall" : state == Gliding ? "glide" : "fly",
            Severity = severity,
            Title = falling ? "Falling" : state switch { Gliding => "Gliding", Sinking => "Descending", _ => "Flying" },
            Value = $"{MathF.Round(c.FlightAltitude)} m",
            Detail = detail,
            Current = rounds,
            Max = max,
        };
    }

    // ------------------------------------------------------------------ the system
    public void Step(float dt)
    {
        // The status channel is another system; it exists once the world has made them all.
        if (!_shown) { _shown = true; _world.System<ForkStatus>().Add(Status); }
        if ((_wait += dt) < Interval) return;
        float passed = _wait;
        _wait = 0;
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => IsAloft(x) || HasWings(_world, x)).ToList()) Step(c, passed);
        foreach (uint id in _flights.Keys.Where(id => _world.Get(id) is not Creature).ToList()) { _flights.Remove(id); _dives.Remove(id); }
    }

    /// <summary>One creature's flight for <paramref name="dt"/> seconds.</summary>
    public void Step(Creature c, float dt)
    {
        var ints = c.Locals.Ints;
        if (c.Area == null) return;
        uint diveAt = c.Locals.Objects.GetValueOrDefault(DiveLocal, GameObject.InvalidId);
        c.Locals.Objects.Remove(DiveLocal);
        if (!IsAloft(c))
        {
            if (ints.GetValueOrDefault(WantLocal) != 0) TakeOff(c);
            return;
        }

        if (!_flights.TryGetValue(c.Id, out var f)) _flights[c.Id] = f = NewFlight(c);
        if (f.Falling) { if (Down(c)) HitGround(c, f); return; }
        // A switch to classic rules or the Flight sub-rule off, or another ability that took its height away: it just isn't flying any more.
        if (!c.IsDead && (!_world.Pnp(PnpRule.Flight) || !HasWings(_world, c) || !ints.ContainsKey(CreatureRules.FlyLocal) && Int(c, StateLocal) != Sinking))
        {
            Settle(c);
            return;
        }
        // Helpless in the air, or wings held fast: a creature that can't hover drops.
        if (IsOut(c) || Grounded(c) || IsBound(c) && !CanHover(_world, c)) { Fall(c, f); return; }
        if (Int(c, StateLocal) == Sinking) { if (Down(c)) Settle(c); return; }
        if (IsBound(c) || TooYoung(c) || CreatureRules.IsBurrowing(c)) { ComeDown(c); return; }
        if (!CanCarry(c)) { Say(c, "You carry too much to fly."); ComeDown(c); return; }
        if (IsFatigued(_world, c) && Int(c, StateLocal) == Flying && !RestWings(c, f)) return;

        // What it has moved this round, along the ground and up or down.
        float flat = Vector2.Distance(new(c.Position.X, c.Position.Y), new(f.At.X, f.At.Y));
        if (flat > Jumped) flat = 0;       // a jump, not flight
        f.Moved += MathF.Sqrt(flat * flat + MathF.Pow(c.FlightAltitude - f.Altitude, 2));
        LimitTurn(c, f, flat);
        LimitClimb(c, f, flat);
        f.At = c.Position;
        f.Altitude = c.FlightAltitude;
        if (f.Push > 0) Blow(c, f, dt);

        if (ints.GetValueOrDefault(WantLocal) == 0)
        {
            if (Footing(c)) { ComeDown(c); return; }
            ints[WantLocal] = 1;
            Say(c, "There is nowhere to land here.");
        }

        if (diveAt != GameObject.InvalidId) BeginDive(c, diveAt);
        if (_dives.TryGetValue(c.Id, out var dive) && (_world.Time > dive.Until || _world.Get(dive.Target) is not Creature { IsDead: false } prey || prey.Area != c.Area))
            _dives.Remove(c.Id);

        if (Int(c, StateLocal) == Gliding)
        {
            // Twenty feet forward for every five down.
            f.Glide = Math.Max(0, f.Glide - flat / 4);
            SetHeight(c, Math.Min(f.Glide, CruiseHeight(_world, c)));
            if (f.Glide <= 0.1f) { ComeDown(c); return; }
        }
        else
        {
            CountDay(c, f, dt);
            float height = CruiseHeight(_world, c);
            // To fight hand to hand it goes down to its foe, where the foe reaches it too.
            if (Prey(c) is { } foe) height = Math.Min(height, foe.FlightAltitude + FightHeight);
            SetHeight(c, height);
        }
        if (_world.Time - f.RoundStart >= RoundSeconds) EndRound(c, f);
    }

    void TakeOff(Creature c)
    {
        // Already up by other means (a class's wings): those have the say.
        bool other = c.Locals.Ints.GetValueOrDefault(CreatureRules.FlyLocal) > 0;
        if (other || Hindrance(_world, c) is not null)
        {
            c.Locals.Ints.Remove(WantLocal);
            Say(c, other ? "You are flying already." : Hindrance(_world, c)!);
            ModeOff(c);
            return;
        }
        c.Locals.Ints[StateLocal] = Flying;
        SetHeight(c, CruiseHeight(_world, c));
        _flights[c.Id] = NewFlight(c);
    }

    void EndRound(Creature c, Flight f)
    {
        bool gliding = Int(c, StateLocal) == Gliding;
        // Nobody hovers while gliding, and only good fliers do at all; the rest keep half their speed up or come down.
        bool slow = (gliding || !CanHover(_world, c)) && f.Moved < SpeedFeet(_world, c) * MetresPerFoot / 2;
        f.RoundStart = _world.Time;
        f.Moved = 0;
        Buffet(c, f);
        if (slow) { Say(c, "You are too slow to stay in the air."); ComeDown(c); return; }
        if (gliding)
        {
            if (IsFatigued(_world, c)) return;      // glides on down
            f.Rounds = 0;
            c.Locals.Ints[StateLocal] = Flying;
            return;
        }
        if (!Tires(c)) return;
        f.Rounds++;
        int safe = SafeRounds(c);
        if (Int(c, SecondsLocal) > SafeSecondsADay) ForkFatigue.Tire(_world, c);
        else if (f.Rounds < safe) return;
        else if (Int(c, ExertLocal) != 0)
        {
            if (f.Rounds < safe * 2) return;
            ForkFatigue.Tire(_world, c);
        }
        RestWings(c, f);
    }

    /// <summary>Stops beating its wings: glides if it can (true), else comes down.</summary>
    bool RestWings(Creature c, Flight f)
    {
        if (Stat(_world, c, GlideLocal, "Glide") <= 0) { ComeDown(c); return false; }
        _dives.Remove(c.Id);
        c.Locals.Ints[StateLocal] = Gliding;
        f.Glide = c.FlightAltitude;
        SetHeight(c, f.Glide);
        return true;
    }

    /// <summary>Seconds flown today.</summary>
    void CountDay(Creature c, Flight f, float dt)
    {
        if (!Tires(c)) return;
        var ints = c.Locals.Ints;
        int day = (int)_world.Clock.DayNumber;
        if (ints.GetValueOrDefault(DayLocal, -1) != day) { ints[DayLocal] = day; ints[SecondsLocal] = 0; }
        f.Second += dt;
        int whole = (int)f.Second;
        if (whole == 0) return;
        f.Second -= whole;
        ints[SecondsLocal] = ints.GetValueOrDefault(SecondsLocal) + whole;
    }

    // ------------------------------------------------------------------ coming down
    Flight NewFlight(Creature c) => new() { At = c.Position, RoundStart = _world.Time, Altitude = c.FlightAltitude, Glide = c.FlightAltitude };

    static void SetHeight(Creature c, float metres) => c.Locals.Ints[CreatureRules.FlyLocal] = Math.Max(1, (int)MathF.Round(metres * 10));

    /// <summary>Ground (or water it swims) to come down on.</summary>
    bool Footing(Creature c) => c.Area is { } a && (a.Walkmesh.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) != null
        || ForkWaterWalk.Crosses(_world, c) && a.Walkmesh.Swimming.GroundHeight(c.Position.X, c.Position.Y, c.Position.Z) != null);

    /// <summary>Sinks to the ground unhurt; with no footing below, to the nearest there is.</summary>
    void ComeDown(Creature c)
    {
        _dives.Remove(c.Id);
        c.Locals.Ints.Remove(WantLocal);
        ReachFooting(c);
        c.Locals.Ints.Remove(CreatureRules.FlyLocal);
        c.Locals.Ints[StateLocal] = Sinking;
        ModeOff(c);
        if (Down(c)) Settle(c);
    }

    void ReachFooting(Creature c)
    {
        if (Footing(c) || c.Area is not { } area || area.Walkmesh.NearestWalkable(c.Position, 40f) is not { } open) return;
        c.Position = open;
        area.CreatureGrid.Update(c);
        c.Actions.Clear();
        _world.MarkChanged(c);
    }

    void Fall(Creature c, Flight f)
    {
        _dives.Remove(c.Id);
        f.Falling = true;
        f.FellFrom = c.FlightAltitude;
        c.Locals.Ints.Remove(WantLocal);
        ReachFooting(c);
        c.Locals.Ints[StateLocal] = Sinking;
        c.Locals.Ints[CreatureRules.FlyLocal] = -1;         // no height, and no time taken over it
        if (Combat.ForkPsiClassRules.Sinks(_world, c)) f.FellFrom = 0;      // Scorn Earth lets its owner down gently
        ModeOff(c);
        if (Down(c)) HitGround(c, f);
    }

    /// <summary>On the ground, or the foot above it that Scorn Earth keeps.</summary>
    static bool Down(Creature c) => c.FlightAltitude <= CreatureRules.StandingHeight(c);

    /// <summary>Falling damage dice (d6, or gravity's die: <see cref="ForkGravity.FallDie"/>) for a height: one for each 10 feet, at most 20; wings that glide by themselves leave one.</summary>
    public static int FallDice(float metres, bool wingsHold)
    {
        int dice = Math.Min(20, (int)(metres / MetresPerFoot / 10));
        return wingsHold ? Math.Min(1, dice) : dice;
    }

    /// <summary>An effect with this tag (feather fall, request 145): the creature comes down at 60 feet a round and takes no damage from the fall.</summary>
    public const string FeatherTag = "OW_FEATHER_FALL";
    const float FeatherRate = 60 / 10f / (float)RoundSeconds;   // heights are kept at a tenth of the feet (CruiseHeight)

    public static bool FeatherFalls(Creature c) => LegacyAbilities.FeatherFalls(c) || c.Effects.Any(e => e.Tag == FeatherTag);

    void HitGround(Creature c, Flight f)
    {
        if (FeatherFalls(c))
        {
            Settle(c);
            if (!c.IsDead && f.FellFrom > 0) Say(c, "You float gently to the ground.");
            return;
        }
        int dice = FallDice(f.FellFrom - Combat.ForkRogueClassRules.SlowFallFeet(_world, c) * MetresPerFoot, Stat(_world, c, GlideLocal, "Glide") > 0 && !IsBound(c) && CanCarry(c));
        Settle(c);
        if (dice <= 0 || c.IsDead) return;
        ForkFall.Fall(_world, c, f.FellFrom, FallSource.Flight, wingsHold: Stat(_world, c, GlideLocal, "Glide") > 0 && !IsBound(c) && CanCarry(c), roll: Dice.Roll);   // request 541
    }

    /// <summary>Not flying any more, whatever its height still is.</summary>
    void Settle(Creature c)
    {
        if (ModeOn(c)) ModeOff(c);
        foreach (var name in new[] { StateLocal, WantLocal, CreatureRules.FlyLocal }) c.Locals.Ints.Remove(name);
        _flights.Remove(c.Id);
        _dives.Remove(c.Id);
        ReachFooting(c);
        _world.MarkChanged(c);
    }

    // ------------------------------------------------------------------ fighting
    CreatureCombatRules? Weaponry => _world.System<CombatSystem>().Rules as CreatureCombatRules;

    /// <summary>The creature it is attacking hand to hand, near enough to go down to.</summary>
    Creature? Prey(Creature c)
    {
        if (_dives.TryGetValue(c.Id, out var dive) && _world.Get(dive.Target) is Creature dived) return dived;
        if (_world.Get(_world.System<CombatSystem>().TargetOf(c)) is not Creature t || t.IsDead || t.Area != c.Area) return null;
        if (Weaponry is not { } r || (r.Weapons(c).Main is { } w && r.Stats(w).Ranged)) return null;
        return Vector2.Distance(new(c.Position.X, c.Position.Y), new(t.Position.X, t.Position.Y)) <= FightRange ? t : null;
    }

    /// <summary>Why the creature can't dive at the target, or null.</summary>
    public string? DiveHindrance(Creature c, Creature t)
    {
        if (t == c || t.IsDead || t.Area != c.Area || Int(c, StateLocal) != Flying || Hindrance(_world, c) != null
            || c.Effects.Any(e => e.Type == CombatK.EffectSlow)) return "You can't dive now.";
        float down = c.FlightAltitude + c.Position.Z - t.FlightAltitude - t.Position.Z;
        if (down < 10 * MetresPerFoot) return "You must be higher above your target to dive.";
        float flat = Vector2.Distance(new(c.Position.X, c.Position.Y), new(t.Position.X, t.Position.Y)), way = MathF.Sqrt(flat * flat + down * down);
        if (way < 30 * MetresPerFoot) return "You are too close to dive.";
        if (way > 2 * SpeedFeet(_world, c) * MetresPerFoot) return "Your target is too far away to dive at.";
        if (Int(c, DiveAnyWeaponLocal) == 0 && !(Weaponry is { } r && Combat.NaturalWeapons.Melee(_world, r, c) is { } w && !r.Stats(w).Ranged
            && (CreatureCombatRules.WeaponDamageBits(r.Stats(w)) & CombatK.DamagePiercing) != 0)) return "You need a piercing weapon in hand to dive.";
        // A charge: straight, nothing in the way.
        var ground = CreatureRules.GroundFor(_world, c);
        if (ground.ClosedDoorBetween(c.Position, t.Position, CreatureRules.FlyStep) != 0 || ground.Trace(c.Position, t.Position, CreatureRules.FlyStep) < 0.999f)
            return "There is no clear way to dive.";
        return null;
    }

    public bool BeginDive(Creature c, uint target)
    {
        if (_world.Get(target) is not Creature t) return false;
        if (DiveHindrance(c, t) is { } why) { Say(c, why); return false; }
        if (_world.RefusesPvp(c, t)) return false;
        ActionQueues.Clear(_world, c);
        c.Actions.Add(new AttackAction { Target = t.Id });
        _dives[c.Id] = new Dive { Target = t.Id, Until = _world.Time + RoundSeconds };
        // A charge costs 2 AC for a round.
        var k = EffectConstants.Of(_world);
        var ac = new Effect { Type = NwRules.EffectAcDecrease, SubType = k.Extraordinary, Tag = DiveTag, Creator = c.Id };
        ac.Ints[0] = 2;
        ac.Ints[1] = NwRules.AcDodge;
        _world.System<EffectSystem>().Apply(ac, k.Temporary, c, (float)RoundSeconds);
        Say(c, "You dive!");
        return true;
    }

    /// <summary>The hook where a swing begins: a diver's first at its target gets the charge's +2 and, if it hits, double damage.</summary>
    public static void DiveSwing(World w, Creature c, GameObject target, AttackContext a)
    {
        if (!IsAloft(c) || a.Ranged || a.OffHand || a.Kind != AttackKind.Normal) return;
        var dives = w.System<ForkFlight>()._dives;
        if (!dives.TryGetValue(c.Id, out var d) || d.Target != target.Id) return;
        dives.Remove(c.Id);
        if (w.Time > d.Until) return;
        a.Modifier += 2;
        DiveSwings.AddOrUpdate(a, a);
    }

    /// <summary>What a dive adds to the damage multiplier: 1 for a hit from a dive (doubled; a critical's multiplier goes up by one).</summary>
    public static int DiveExtra(AttackContext a) => DiveSwings.TryGetValue(a, out _) ? 1 : 0;

    void Say(Creature c, string text) => _world.Output?.SendMessage(c, text);
}
