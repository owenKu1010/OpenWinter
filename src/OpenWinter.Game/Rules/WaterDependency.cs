using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Water dependency (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it off). A player whose race has
/// racialtypes.2da ForkWaterDays (the sea-kin: 7) must be in water, deep water the player can swim in, within that many
/// game days. Past them, once a game day, a Constitution check against DC 10 + the days over: a failed one costs 1 point of
/// Constitution. The book has no floor (0 is death); the fork softens the end: the last point stays, a failed check at 1 point
/// makes the creature collapse (down to 1 hit point), and a failed one after that kills it. From two days before the limit it is
/// told once a day to find water, and at 3 points or fewer every check warns it. Every game hour spent in the water gives 1d4 points back. The lost points are the
/// creature local OW_CON_DMG, which the race_skin script puts on the creature as an ability decrease.
/// ForkSeaDays (the aquatic half-elf: 7): more game days than that out of the water and it longs for the sea, -1 to every
/// skill of Wisdom until it is in the water again.
/// Immersion is deep water the creature swims in, or shallow water it stands in (request 640); walking on top of water is not.
/// </summary>
public sealed class WaterDependency : IWorldSystem
{
    public const string LocalWetAt = "OW_WET_AT", LocalChecked = "OW_DRY_CHECK", LocalDamage = "OW_CON_DMG", LocalSoaked = "OW_SOAK_AT",
        LocalSeaAt = "OW_SEA_AT", LocalCollapsed = "OW_DRY_DOWN", LongingSource = "race/sea";
    /// <summary>Game days before the limit from which the creature is reminded, and the Constitution left at which every check warns.</summary>
    public const int RemindDays = 2, WarnAt = 3;
    const float Interval = 1f;
    readonly World _world;
    float _wait;

    public WaterDependency(World world) { _world = world; }

    /// <summary>Game days a creature may stay out of the water (0: the race doesn't depend on it).</summary>
    public static int DaysOf(World world, Creature c) => Math.Max(0, world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkWaterDays", 0));

    /// <summary>In the water: swimming, or standing in shallow water.</summary>
    public static bool Immersed(World w, Creature c) => CreatureRules.IsSwimming(w, c) || !ForkWaterWalk.OnWater(w, c) && Combat.SavantForm.InWater(w, c);

    /// <summary>Game hours since the calendar's first moment.</summary>
    public static long Hours(World world) => world.Clock.DayNumber * 24 + world.Clock.Hour;

    /// <summary>The check at the end of a dry day: roll is a d20, failure costs a point unless the creature has only one left.</summary>
    public static bool LosesAPoint(int roll, int conModifier, int daysOver) => roll + conModifier < 10 + daysOver;

    /// <summary>What a failed daily check does.</summary>
    public enum Failure { LosePoint, Collapse, Die }

    /// <summary>A failed check with <paramref name="left"/> points of Constitution: a point while more than one is left, then a collapse, then death.</summary>
    public static Failure OnFailure(int left, bool collapsed) => left > 1 ? Failure.LosePoint : collapsed ? Failure.Die : Failure.Collapse;

    public void Step(float dt)
    {
        if ((_wait += dt) < Interval) return;
        _wait = 0;
        if (!_world.Pnp(PnpRule.WaterDependency)) return;
        long now = Hours(_world);
        foreach (var c in _world.AllObjects.OfType<Creature>().Where(x => x.IsPC).ToList())
        {
            if (c.IsDestroyed || c.Area == null) continue;
            bool wet = Immersed(_world, c);
            Longing(_world, c, now, wet);
            int days = DaysOf(_world, c);
            if (days <= 0) continue;
            var ints = c.Locals.Ints;
            if (!ints.ContainsKey(LocalWetAt)) { Set(c, LocalWetAt, (int)now); continue; }
            int damage = ints.GetValueOrDefault(LocalDamage);
            if (wet)
            {
                Set(c, LocalWetAt, (int)now);
                if (ints.GetValueOrDefault(LocalCollapsed) != 0) Set(c, LocalCollapsed, 0);
                if (damage > 0 && ints.GetValueOrDefault(LocalSoaked, -1) != (int)now)
                {
                    int back = Random.Shared.Next(1, 5);
                    Set(c, LocalSoaked, (int)now);
                    Change(c, Math.Max(0, damage - back), back > 0 ? "The water eases your thirst." : null);
                }
                continue;
            }
            long dryDays = (now - ints[LocalWetAt]) / 24;
            if (dryDays < days - RemindDays || c.IsDead) continue;
            int today = (int)(now / 24);
            if (ints.GetValueOrDefault(LocalChecked, -1) == today) continue;
            Set(c, LocalChecked, today);
            if (dryDays < days) { _world.Output?.SendMessage(c, "Your skin is drying: you need to soak in water soon."); continue; }
            int over = (int)(dryDays - days), left = c.Abilities[NwRules.AbilityCon] - damage;
            if (LosesAPoint(Random.Shared.Next(1, 21), CreatureRules.Modifier(c.Abilities[NwRules.AbilityCon]), over))
                switch (OnFailure(left, ints.GetValueOrDefault(LocalCollapsed) != 0))
                {
                    case Failure.LosePoint:
                        Change(c, damage + 1, "You have gone too long without water: Constitution -1.");
                        left--;
                        break;
                    case Failure.Collapse:
                        Set(c, LocalCollapsed, 1);
                        if (c.CurrentHitPoints > 1) { c.CurrentHitPoints = 1; _world.MarkChanged(c); }
                        _world.Output?.SendMessage(c, "You collapse from thirst. Without water, the next day will kill you.");
                        continue;
                    case Failure.Die:
                        _world.Output?.SendMessage(c, "You die of thirst.");
                        HitPoints.Kill(_world, c, c.Id);
                        continue;
                }
            if (left <= WarnAt) _world.Output?.SendMessage(c, "Your body is failing for want of water: soak in it before you collapse.");
        }
    }

    /// <summary>Puts the longing for the sea on the creature or takes it off.</summary>
    public static void Longing(World w, Creature c, long now, bool swimming)
    {
        int days = w.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkSeaDays", 0);
        if (days <= 0) return;
        if (swimming || !c.Locals.Ints.ContainsKey(LocalSeaAt))
        {
            if (c.Locals.Ints.GetValueOrDefault(LocalSeaAt, -1) != (int)now) Set(c, LocalSeaAt, (int)now);
            if (ForkBonuses.Revoke(w, c, LongingSource)) w.Output?.SendMessage(c, "The water stills your longing for the sea.");
            return;
        }
        if (now - c.Locals.Ints[LocalSeaAt] <= days * 24L) return;
        bool fresh = false;
        var skills = w.Resources.TwoDA("skills");
        for (int s = 0; s < skills.RowCount; s++)
        {
            if (!skills.Get(s, "KeyAbility").Equals("WIS", StringComparison.OrdinalIgnoreCase)) continue;
            var before = c.SessionBonuses;
            ForkBonuses.Grant(w, c, LongingSource, "Skill:" + s, "untyped", -1, "Session");
            fresh |= !ReferenceEquals(before, c.SessionBonuses);
        }
        if (fresh) w.Output?.SendMessage(c, "You long for the sea: -1 to Wisdom skills.");
    }

    static void Set(Creature c, string name, int value)
    {
        c.Locals.Ints[name] = value;
        c.Locals.Touch(name);
    }

    void Change(Creature c, int damage, string? message)
    {
        Set(c, LocalDamage, damage);
        if (message != null) _world.Output?.SendMessage(c, message);
        _world.Scripts?.Run("race_skin", c.Id);   // puts the ability decrease on (or takes it off)
    }
}
