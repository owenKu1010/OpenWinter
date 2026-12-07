using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What a plane's dominant element and energy do to those on it, round by round (DMG 3.5 p.149, "Elemental and Energy
/// Traits"). Only with the tabletop rule PlaneTraits on, and only where an area's plane (or the area's own OW_PLANE_ELEMENT /
/// OW_PLANE_ENERGY) has the trait. A trigger with the local int OW_PLANE_SHELTER (1) is a pocket of air, a lighter settled
/// region and the like: neither touches who stands in it.
///
/// Fire: 3d10 fire damage a round, twice that to creatures of the water subtype. Cold (a layer such as Baator's Cania):
/// 3d10 cold damage a round. Random (raw Limbo): one of the four elements by the region, see <see cref="ForkPlaneHazards"/>. Water: 1d10 a round to creatures of the
/// fire subtype; who can't breathe water holds its breath and then drowns as in deep water. Air and earth: nothing (earth
/// is solid rock, which an area doesn't have). Minor positive: fast healing 2. Major positive: Fortitude DC 15 on coming
/// in or blinded 10 rounds; fast healing 5; at full hit points 5 temporary hit points a round, which go 1d20 rounds after
/// leaving; temporary hit points over the full hit points call for Fortitude DC 20 each round or the creature bursts and
/// dies. Minor negative: 1d6 a round to the living, who crumble to ash at 0. Major negative: Fortitude DC 25 a round or a
/// negative level; who has as many as its levels dies (the effects do that) and rises as a wraith. Death ward (immunity to
/// death or to negative levels) keeps off the negative energy.
///
/// The harm (not the healing) passes over a creature native to the plane, and one with the local int OW_PLANE_IMMUNE (1):
/// those who live there are made for it, and a module may mark others so (the book says nothing of natives).
///
/// A race with racialtypes.2da ForkPnpElementHours (the jann, MM p.116 Elemental Endurance: 48) takes nothing from the element
/// of the four elemental planes, drowning too, for that many game hours there; after them 1 damage each game hour instead,
/// until it is off those planes, which starts the count anew (request 639). The energy trait still applies.
/// </summary>
public sealed class ForkPlaneEnergy(World world)
{
    public const string ShelterLocal = "OW_PLANE_SHELTER", ImmuneLocal = "OW_PLANE_IMMUNE", BreathLocal = "OW_PLANE_BREATH";
    public const string SinceLocal = "OW_ELEM_SINCE", HurtLocal = "OW_ELEM_HURT", HoursColumn = "ForkPnpElementHours";
    public const string BoostTag = "OW_PLANE_POSITIVE";
    public const int ElementAir = 1, ElementEarth = 2, ElementFire = 3, ElementWater = 4;
    public const int PositiveMinor = 1, PositiveMajor = 2, NegativeMinor = 3, NegativeMajor = 4;
    public const string Wraith = "nw_wraith";
    const double RoundSeconds = 6.0;
    const int RaceElemental = 16;

    sealed class Place
    {
        public uint Area;
        public long Round = -1;
        public bool Major;
    }

    readonly Dictionary<uint, Place> _places = new();

    /// <summary>Rolls a die: returns 1..sides. Tests replace this.</summary>
    public Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    public void Forget(uint id) => _places.Remove(id);

    public void Step()
    {
        bool on = world.Pnp(PnpRule.PlaneEnergy);
        long round = (long)(world.Time / RoundSeconds);
        foreach (uint gone in _places.Keys.Where(id => world.Get<Creature>(id) is not { IsDestroyed: false }).ToList()) _places.Remove(gone);
        foreach (var c in world.AllObjects.OfType<Creature>().Where(x => !x.IsDead && x.Area != null).ToList())
        {
            if (!_places.TryGetValue(c.Id, out var p))
            {
                if (!on || Traits(c) == (0, 0)) continue;   // nothing here and nothing to undo
                _places[c.Id] = p = new Place();
            }
            if (p.Round == round) continue;
            p.Round = round;
            Round(c, on);
        }
    }

    /// <summary>The element and energy where the creature stands (both 0 under shelter or in an unknown spelling).</summary>
    public (int Element, int Energy) Traits(Creature c)
    {
        if (c.Area is not { } area || ForkTerrain.Marked(area, c.Position, ShelterLocal) > 0) return (0, 0);
        int element = ForkPlaneSystem.TraitOf(world, area, ForkPlaneSystem.TraitElement) ?? 0;
        if (element == ForkPlaneHazards.ElementRandom)   // raw Limbo, unless the spot is stable
            element = ForkPlaneHazards.Stable(area, c.Position) ? 0 : ForkPlaneHazards.LimboElement(area, c.Position, (long)(world.Time / RoundSeconds));
        return (element, ForkPlaneSystem.TraitOf(world, area, ForkPlaneSystem.TraitEnergy) ?? 0);
    }

    /// <summary>One round where the creature is; <paramref name="on"/> false only undoes what an earlier round left.</summary>
    public void Round(Creature c, bool on = true)
    {
        var (element, energy) = on ? Traits(c) : (0, 0);
        if (!_places.TryGetValue(c.Id, out var p)) _places[c.Id] = p = new Place();
        bool arrived = p.Area != (c.Area?.Id ?? 0) || p.Major != (energy == PositiveMajor);
        bool wasMajor = p.Major;
        p.Area = c.Area?.Id ?? 0;
        p.Major = energy == PositiveMajor;
        if (wasMajor && !p.Major) Fade(c);
        bool elemental = element is >= ElementAir and <= ElementWater;
        if (!elemental) Forget(c, SinceLocal, HurtLocal);
        int hours = elemental ? Math.Max(0, world.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), HoursColumn, 0)) : 0;
        if (element != ElementWater || hours > 0) Breathe(c);
        if (element == 0 && energy == 0)
        {
            if (!wasMajor) _places.Remove(c.Id);
            return;
        }
        bool harmed = !Spared(c);
        if (harmed && hours > 0) Endure(c, hours);
        else if (harmed) Element(c, element);
        if (!c.IsDead) Energy(c, energy, harmed, arrived);
    }

    /// <summary>Elemental endurance: nothing for the race's hours, then 1 damage for every game hour more.</summary>
    void Endure(Creature c, int hours)
    {
        int now = (int)WaterDependency.Hours(world);
        var ints = c.Locals.Ints;
        if (!ints.TryGetValue(SinceLocal, out int since))
        {
            ints[SinceLocal] = since = now;
            ints[HurtLocal] = now + hours;
            c.Locals.Touch(SinceLocal);
            c.Locals.Touch(HurtLocal);
        }
        int charged = ints.GetValueOrDefault(HurtLocal, since + hours);
        if (now <= charged) return;
        ints[HurtLocal] = now;
        c.Locals.Touch(HurtLocal);
        if (HitPoints.Damage(world, c, GameObject.InvalidId, now - charged, CombatK.DamageMagical) > 0) Tell(c, "You have stayed too long on this elemental plane.");
    }

    static void Forget(Creature c, params string[] names)
    {
        foreach (var name in names)
            if (c.Locals.Ints.Remove(name)) c.Locals.Touch(name);
    }

    bool Spared(Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(ImmuneLocal) != 0) return true;
        string plane = ForkPlanes.Of(world, c);
        return plane != ForkPlanes.Material && ForkPlanes.HomeOf(world, c).Equals(plane, StringComparison.OrdinalIgnoreCase);
    }

    static bool Living(Creature c) => c.Race is not (CombatK.RaceUndead or CombatK.RaceConstruct);

    void Element(Creature c, int element)
    {
        switch (element)
        {
            case ElementFire:
                int burn = Dice(10) + Dice(10) + Dice(10);
                if (ForkRaceGaps.HasSubtype(world, c, "Water")) burn *= 2;
                if (HitPoints.Damage(world, c, GameObject.InvalidId, burn, CombatK.DamageFire) > 0) Tell(c, "The plane's fire burns you.");
                break;
            case ForkPlaneHazards.ElementCold:   // Cania (DMG p.163): 3d10 cold a round outside shelter
                int cold = Dice(10) + Dice(10) + Dice(10);
                if (HitPoints.Damage(world, c, GameObject.InvalidId, cold, CombatK.DamageCold) > 0) Tell(c, "The plane's cold freezes you.");
                break;
            case ElementWater:
                if (ForkRaceGaps.HasSubtype(world, c, "Fire")
                    && HitPoints.Damage(world, c, GameObject.InvalidId, Dice(10), CombatK.DamageMagical) > 0) Tell(c, "The plane's water sears you.");
                if (!c.IsDead) HoldBreath(c);
                break;
        }
    }

    /// <summary>No air: the breath lasts twice the Constitution score in rounds, then the drowning checks of deep water.</summary>
    void HoldBreath(Creature c)
    {
        if (!Breathes(c)) return;
        int breath = c.Locals.Ints[BreathLocal] = c.Locals.Ints.GetValueOrDefault(BreathLocal) + 1;
        c.Locals.Touch(BreathLocal);
        if (breath == 1) Tell(c, "There is no air here: you hold your breath.");
        int over = breath - CreatureRules.BreathRounds(world, c);
        if (over <= 0) return;
        if (Dice(20) + CreatureRules.Modifier(c.Abilities[NwRules.AbilityCon]) + ForkClassRules.AbilityCheckPenalty(c) >= 9 + over) return;
        world.System<SwimmingSystem>().Drown(c);
    }

    /// <summary>Whether the creature needs air: not if it breathes water, is of the water subtype, or doesn't breathe.</summary>
    bool Breathes(Creature c) => Living(c) && c.Race != RaceElemental && !CreatureRules.BreathesWater(world, c)
        && !ForkRaceGaps.HasSubtype(world, c, "Water") && !ForkRaceGaps.HasSubtype(world, c, "Aquatic");

    /// <summary>Back in air: the breath comes back, and the drowning with it stops.</summary>
    void Breathe(Creature c)
    {
        if (c.Locals.Ints.Remove(BreathLocal)) c.Locals.Touch(BreathLocal);
        if (c.Locals.Ints.ContainsKey(CreatureRules.LocalDrowning) && !CreatureRules.IsSwimming(world, c))
            c.Locals.Ints.Remove(CreatureRules.LocalDrowning);
    }

    void Energy(Creature c, int energy, bool harmed, bool arrived)
    {
        var k = EffectConstants.Of(world);
        switch (energy)
        {
            case PositiveMinor:
                HitPoints.Heal(world, c, 2);
                break;
            case PositiveMajor:
                if (arrived && harmed && Save(c, 15, NwRules.SaveTypePositive))
                {
                    var blind = new Effect { Type = k["EFFECT_TYPE_BLINDNESS"], SubType = k.Extraordinary, Creator = c.Id, Tag = BoostTag + "_BLIND" };
                    blind.Ints[0] = 16;
                    world.System<EffectSystem>().Apply(blind, k.Temporary, c, 10 * (float)RoundSeconds);
                    Tell(c, "The brilliance of the plane blinds you.");
                }
                if (HitPoints.Current(c) < HitPoints.Maximum(c)) HitPoints.Heal(world, c, 5);
                else Boost(c, 5);
                if (harmed && Boosted(c) is { } extra && extra.Ints[0] > HitPoints.Maximum(c) && Save(c, 20, NwRules.SaveTypePositive))
                {
                    Tell(c, "Positive energy bursts out of you.");
                    HitPoints.Kill(world, c, GameObject.InvalidId, spectacular: true);
                }
                break;
            case NegativeMinor:
                if (!harmed || !Living(c) || Warded(c)) break;
                HitPoints.Damage(world, c, GameObject.InvalidId, Dice(6), CombatK.DamageNegative);
                if (!c.IsDead && HitPoints.Current(c) <= 0)
                {
                    Tell(c, "You crumble to ash.");
                    HitPoints.Kill(world, c, GameObject.InvalidId, spectacular: true);
                }
                break;
            case NegativeMajor:
                if (!harmed || !Living(c) || Warded(c) || !Save(c, 25, NwRules.SaveTypeNegative)) break;
                var level = new Effect { Type = k["EFFECT_TYPE_NEGATIVELEVEL"], SubType = k.Supernatural, Creator = c.Id };
                level.Ints[0] = 1;
                world.System<EffectSystem>().Apply(level, k.Permanent, c, 0);
                Tell(c, "The void drains your life.");
                if (c.TotalLevel > 0 && c.Effects.Where(e => e.Type == k["EFFECT_TYPE_NEGATIVELEVEL"]).Sum(e => e.Ints[0]) >= c.TotalLevel)
                {
                    var at = c.Position;
                    var area = c.Area;
                    HitPoints.Kill(world, c, GameObject.InvalidId);
                    if (area != null) Scripting.Functions.ObjectFunctions.Spawn(world, 1, Wraith, area, at, c.Facing);
                }
                break;
        }
    }

    /// <summary>True when the creature fails a Fortitude save.</summary>
    bool Save(Creature c, int dc, int type) =>
        CreatureRules.RollSave(world, c, NwRules.SaveFort, dc, type, null, n => Dice(n) - 1) == CreatureRules.SaveFailed;   // it rolls 0..n-1

    bool Warded(Creature c) => CreatureRules.IsImmune(world, c, NwRules.ImmunityDeath) || CreatureRules.IsImmune(world, c, NwRules.ImmunityNegativeLevel);

    Effect? Boosted(Creature c) => c.Effects.FirstOrDefault(e => e.Tag == BoostTag);

    /// <summary>More temporary hit points from the plane: one effect that grows.</summary>
    void Boost(Creature c, int amount)
    {
        var k = EffectConstants.Of(world);
        var effects = world.System<EffectSystem>();
        int had = 0;
        if (Boosted(c) is { } old)
        {
            had = old.Ints[0];
            effects.Remove(c, old);
        }
        var e = new Effect { Type = k.TemporaryHitpoints, SubType = k.Extraordinary, Creator = c.Id, Tag = BoostTag };
        e.Ints[0] = had + amount;
        effects.Apply(e, k.Permanent, c, 0);
    }

    /// <summary>Out of the major positive energy: what it gave goes 1d20 rounds later.</summary>
    void Fade(Creature c)
    {
        if (Boosted(c) is not { } old) return;
        var k = EffectConstants.Of(world);
        var effects = world.System<EffectSystem>();
        int left = old.Ints[0];
        effects.Remove(c, old);
        if (left <= 0) return;
        var e = new Effect { Type = k.TemporaryHitpoints, SubType = k.Extraordinary, Creator = c.Id, Tag = BoostTag };
        e.Ints[0] = left;
        effects.Apply(e, k.Temporary, c, Dice(20) * (float)RoundSeconds);
    }

    void Tell(Creature c, string text)
    {
        if (c.IsPC) world.Output?.SendMessage(c, text);
    }
}
