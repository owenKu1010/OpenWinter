using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The maneuvers made by moving into an opponent (tabletop rules; SRD "Charge", "Bull Rush", "Overrun"): the charge, the
/// bull rush alone or as the end of a charge, and the overrun. Real time has no squares: a "5 feet" is one step of
/// <see cref="Square"/>; the target of an overrun blocks unless a player's creature has asked to step aside
/// (<see cref="AvoidLocal"/>); the attacks of opportunity others would have against the two are left out.
/// </summary>
public sealed partial class CombatSystem
{
    const float Foot = 0.3048f, Square = 1.524f;
    /// <summary>A creature local a player sets to 1 to step aside from an overrun instead of blocking it.</summary>
    public const string AvoidLocal = "OW_OVERRUN_AVOID";
    public const string ChargeTag = "OW_CHARGE_AC";
    const int FeatRampagingBullRush = 5378, FeatCentaurTrample = 5418;

    readonly Dictionary<uint, double> _overruns = new(), _charges = new();

    bool OverranRecently(Creature c) => _overruns.TryGetValue(c.Id, out var t) && _world.Time - t < RoundSeconds;

    /// <summary>Has charged within this round: no 5-foot step.</summary>
    public bool Charged(Creature c) => _charges.TryGetValue(c.Id, out var t) && _world.Time - t < RoundSeconds;

    /// <summary>The distance to cover to get to where the creature fights the target from, in metres.</summary>
    float RunUp(Creature c, Creature t) => Vector2.Distance(new(c.Position.X, c.Position.Y), new(t.Position.X, t.Position.Y)) - MeleeDistance(c, t);

    /// <summary>Why the creature can't charge the target now, or null: at least 10 feet and at most twice its speed, in sight, and a clear straight way.</summary>
    public string? ChargeHindrance(Creature c, Creature t)
    {
        if (ForkFatigue.BlocksCharge(_world, c)) return "You are too tired to charge.";
        if (NetWeapon.Hampers(_world, c)) return "You can't charge while caught in a net.";
        if (CreatureRules.IsHelpless(c) || Movement.MaxSpeed(_world, c, out _, rooted: false) <= 0) return "You can't move.";
        float run = RunUp(c, t);
        if (run < 10 * Foot) return "You are too close to charge.";
        // Its speed on the ground; on the wing, its flying speed.
        int speed = CreatureRules.IsFlying(c) && ForkFlight.SpeedFeet(_world, c) is > 0 and var wing ? wing : CreatureRules.LandSpeedFeet(_world, c);
        if (run > 2 * speed * Foot && !(Sprinting(c) is > 0 and var times && run <= times * speed * Foot)) return "Your target is too far away to charge.";
        if (!LineOfSight.Between(_world, c, t)) return "You can't see your target.";
        if (!ClearWay(c, t)) return "There is no clear way to charge.";
        return null;
    }

    /// <summary>
    /// Creature local int: its Sprint (接口 343; MM cheetah): a charge may cover this many times its speed (10), once an hour.
    /// <see cref="SprintAtLocal"/> is the game time (seconds) of the last such charge. Tabletop rules only.
    /// </summary>
    public const string SprintLocal = "OW_SPRINT", SprintAtLocal = "OW_SPRINT_AT";
    public const int SprintHour = 3600;

    /// <summary>The multiple of its speed the creature's next charge may cover (0: no Sprint, not tabletop rules, or used within the hour).</summary>
    public int Sprinting(Creature c)
    {
        int times = c.Locals.Ints.GetValueOrDefault(SprintLocal);
        if (times <= 0 || !ForkClassRules.Pnp(_world)) return 0;
        return c.Locals.Ints.TryGetValue(SprintAtLocal, out int at) && _world.GameTime < at + SprintHour ? 0 : times;
    }

    /// <summary>Straight to the target over open ground with nothing slowing it and nobody standing in the way (the helpless don't stop a charge).</summary>
    bool ClearWay(Creature c, Creature t)
    {
        var ground = CreatureRules.GroundFor(_world, c);
        float step = CreatureRules.LedgeStep(_world, c, Movement.MaxStep);
        if (ground.ClosedDoorBetween(c.Position, t.Position, step) != 0 || ground.Trace(c.Position, t.Position, step) < 0.999f) return false;
        int through = ForkProne.ChargeThrough(_world, c);
        if ((through & 1) == 0 && ForkTerrain.Crosses(_world, c, t.Position)) return false;
        var near = new List<Creature>();
        float length = Vector3.Distance(c.Position, t.Position);
        for (float at = 0; at <= length; at += 0.5f)
        {
            near.Clear();
            c.Area!.CreatureGrid.Near(Vector3.Lerp(c.Position, t.Position, length <= 0 ? 0 : at / length), 0.6f, near);
            foreach (var other in near)
                if (other != c && other != t && !other.IsDead && !CreatureRules.IsHelpless(other)
                    && !((through & 2) != 0 && !_world.Factions.IsEnemyOf(c, other))) return false;
        }
        return true;
    }

    /// <summary>What the creature's charge at this target has of its own (fork_charge.2da), with the weapons it holds now.</summary>
    public ForkBodyMods.Charge ChargeOf(Creature c, Creature target)
    {
        if (Creature is not { } r) return new ForkBodyMods.Charge();
        var (main, off, _) = r.Weapons(c);
        var a = Rules.Context(c, target, main, false, Dice);
        bool offWeapon = off != null && !ForkSunder.IsShield(_world, off);
        return ForkBodyMods.ChargeOf(_world, c, target, a.TargetDeniedDex || a.FlatFooted, main == null,
            ForkWeapons.GripOf(_world, c, main) == ForkSunder.Grip.Light && (!offWeapon || ForkWeapons.GripOf(_world, c, off) == ForkSunder.Grip.Light), offWeapon);
    }

    /// <summary>
    /// A creature nobody plays that has a charge to open with (fork_charge.2da, Npc: the pouncing cats, the minotaur) does
    /// so against a target it could charge now.
    /// </summary>
    public bool NpcCharges(Creature c, Creature target) =>
        !c.IsPC && c.Player == null && ForkManeuvers.On(_world, ForkManeuvers.Kind.Charge) && !Charged(c) && !InGrapple(c)
        && ManeuverRefusal(c, ForkManeuvers.Kind.Charge, target) == null && ChargeOf(c, target).Npc;

    /// <summary>A charge begins: -2 AC until the next round (more for a reckless one), and no 5-foot step.</summary>
    public void BeginCharge(Creature c, Creature? target = null)
    {
        _charges[c.Id] = _world.Time;
        // 接口 343: a charge longer than the ordinary two-speed run-up spends the Sprint (the hour starts now).
        if (target != null && Sprinting(c) > 0 && RunUp(c, target) > 2 * CreatureRules.LandSpeedFeet(_world, c) * Foot)
        {
            c.Locals.Ints[SprintAtLocal] = (int)_world.GameTime;
            c.Locals.Touch(SprintAtLocal);
            // The run-up itself goes at the multiple of its speed (request 343, 'sprint speed during the charge'): a speed effect for the round.
            var fast = new Effect { Type = NwRules.EffectMovementSpeedIncrease, SubType = EffectConstants.Of(_world).Extraordinary, Creator = c.Id, Tag = CreatureRules.SprintRunTag };
            fast.Ints[0] = c.Locals.Ints.GetValueOrDefault(SprintLocal) * 100;
            _world.System<EffectSystem>().Apply(fast, EffectConstants.Of(_world).Temporary, c, RoundSeconds);
        }
        var effects = _world.System<EffectSystem>();
        effects.RemoveWhere(c, e => e.Tag == ChargeTag);
        var k = EffectConstants.Of(_world);
        var e = new Effect { Type = NwRules.EffectAcDecrease, SubType = k.Extraordinary, Creator = c.Id, Tag = ChargeTag };
        e.Ints[0] = 2 + (target == null ? 0 : ChargeOf(c, target).Armor);
        e.Ints[1] = NwRules.AcDeflection;   // a plain penalty, not a dodge one: it stays when the charger is caught flat-footed or touched
        effects.Apply(e, k.Temporary, c, RoundSeconds);
    }

    /// <summary>Creature local int: its next charge ends in a full attack (Pounce for one round), spent by the charge.</summary>
    public const string PounceRoundLocal = "OW_POUNCE_ROUND";
    /// <summary>Creature local int: every charge it makes ends in a full attack (a monster's Pounce).</summary>
    public const string PounceLocal = "OW_POUNCE";
    /// <summary>Creature local int: circumstance bonus to the damage of each attack of its next charge, spent by it.</summary>
    public const string PounceDamageLocal = "OW_POUNCE_DMG";

    /// <summary>
    /// The attack that ends a charge: +2, and the round is spent. What the creature's feats, race and form add
    /// (<see cref="ChargeOf"/>): more to hit, dice of damage on the first attack that hits or misses, and a pounce: the
    /// whole round's attacks instead of one, or one with each weapon without the +2 (Two-Weapon Pounce). Scripts give a
    /// pounce too (request 223; MM p.313 "Pounce"; XPH "Lion's Charge"): local int <see cref="PounceRoundLocal"/> for
    /// this charge, or a lasting <see cref="PounceLocal"/>; <see cref="PounceDamageLocal"/> is added to the damage of
    /// each attack of the charge. The charge spends the one-round locals, whatever happens. How many attacks it made.
    /// </summary>
    public int ChargeAttack(Creature c, Creature target)
    {
        if (Creature is not { } r || r.Weapons(c).Main is { } w && r.Stats(w).Ranged) return 0;
        var charge = ChargeOf(c, target);
        int pounce = charge.Pounce;
        if (pounce == 0 && (c.Locals.Ints.GetValueOrDefault(PounceRoundLocal) != 0 || c.Locals.Ints.GetValueOrDefault(PounceLocal) != 0)) pounce = 1;
        int extra = Math.Max(0, c.Locals.Ints.GetValueOrDefault(PounceDamageLocal));
        c.Locals.Ints.Remove(PounceRoundLocal);
        c.Locals.Ints.Remove(PounceDamageLocal);
        var plan = pounce == 0 ? null : Rules.PlanRound(c)
            .Where(p => p.OpportunityTarget == GameObject.InvalidId && !(p.Weapon != null && r.Stats(p.Weapon).Ranged)).ToList();
        if (pounce == 2 && plan != null)
            plan = plan.Where(p => !p.Extra && p.Penalty == 0).GroupBy(p => p.OffHand).Select(g => g.First()).OrderBy(p => p.OffHand).ToList();
        // The pounce's full attack includes the two rake attacks (request 340; MM "Rake").
        if (plan != null && plan.Count > 0 && !plan.Any(p => p.Rake)) plan.AddRange(NaturalWeapons.Rake(_world, c, onlyHolding: false));
        SpendRound(c);
        BeginHostility(c, target);
        if (!MeetCharge(c, target)) return 0;
        int bonus = pounce == 2 && plan is { Count: > 1 } ? 0 : 2 + charge.Attack;
        bool hit = false;
        int number = 0;
        AttackContext? last = null;
        if (plan == null || plan.Count == 0)
        {
            var a = last = Rules.Context(c, target, NaturalWeapons.Melee(_world, r, c), false, Dice);
            a.Modifier += bonus - ForkPsiClassRules.SidestepBonus(_world, a);
            (a.ExtraDice, a.ExtraFlat) = (charge.Dice, charge.Flat);
            a.ExtraDamage += extra;
            a.MountedCharge = MountedChargeExtra(c, a.Weapon);
            if (Resolve(a, 1f).Hit) hit = true;
            number = 1;
            plan = new();   // the one attack is the whole charge; the opening below still applies
        }
        if (plan.Count > 1) TellBoth(c, target, "Pounce: a full attack at the end of the charge.");
        for (int i = 0; i < plan.Count && !HitPoints.IsDead(target) && !HitPoints.IsDead(c) && CanAttack(c); i++)
        {
            var a = last = Rules.Context(c, target, plan[i].Weapon, plan[i].OffHand, Dice);
            a.Penalty = plan[i].Penalty;
            a.Secondary = plan[i].Secondary;
            a.Modifier += bonus - ForkPsiClassRules.SidestepBonus(_world, a);
            if (i == 0) (a.ExtraDice, a.ExtraFlat, a.MountedCharge) = (charge.Dice, charge.Flat, MountedChargeExtra(c, a.Weapon));
            a.ExtraDamage += extra;
            a.AttackNumber = i + 1;
            a.FullAttack = true;   // a pounce is a full attack
            if (Resolve(a, 1f).Hit) hit = true;
            number++;
        }
        if (!hit && last != null) SidestepOpening(c, target, last);
        // Ride-By Attack (PHB p.99): the mount carries the rider on past the one it struck.
        if (Steed(c) != null && HasFeat(c, FeatRideByAttack) && !HitPoints.IsDead(c) && Heading(c, target) is var on && on != Vector2.Zero)
            Movement.StepTo(_world, c, on * (Apart(c, target) + Square));
        return number;
    }

    /// <summary>
    /// A creature driven one step past an edge (tabletop rules): the ground beyond lies lower than it could step down and
    /// nothing walls it off, so it goes over and falls the difference (G3's <see cref="ForkFall.Fall"/>, a push). Flyers
    /// and climbers aren't driven off. False leaves it where it was.
    /// </summary>
    bool OverTheEdge(Creature c, Vector2 step)
    {
        const float Deep = 60f;
        if (c.Area == null || !ForkClassRules.Pnp(_world) || CreatureRules.IsFlying(c) || CreatureRules.LedgeStep(_world, c, Movement.MaxStep) > Movement.MaxStep) return false;
        var ground = CreatureRules.GroundFor(_world, c);
        var end = c.Position + new Vector3(step, 0);
        if (ground.ClosedDoorBetween(c.Position, end, Deep) != 0 || ground.Trace(c.Position, end, Deep) < 0.999f) return false;
        if (ground.GroundHeight(end.X, end.Y, c.Position.Z, Deep) is not { } z || c.Position.Z - z <= Movement.MaxStep) return false;
        float drop = c.Position.Z - z;
        c.Position = new Vector3(end.X, end.Y, z);
        c.Area.CreatureGrid.Update(c);
        _world.MarkChanged(c);
        ForkFall.Fall(_world, c, drop, FallSource.Push);
        return true;
    }

    /// <summary>The creature the rider sits on, or null.</summary>
    Creature? Steed(Creature c) => _world.Systems.OfType<ForkMountSystem>().FirstOrDefault()?.MountOf(c) is { } mount && mount != c ? mount : null;

    /// <summary>The lance (baseitems.2da row 92).</summary>
    public const int BaseLance = 92;

    /// <summary>Feats of the mounted (classgen restore_exotic_weapon_master.toml; Mounted Combat is the game's own).</summary>
    public const int FeatMountedCombat = 1087, FeatRideByAttack = 27569, FeatSpiritedCharge = 27570, FeatTrample = 27571;

    readonly Dictionary<uint, double> _mountGuards = new();

    /// <summary>
    /// Mounted Combat (PHB p.98): once a round, when the mount is hit, its rider's Ride check against the attack roll
    /// turns the hit into a miss (tabletop rules; the rider must be able to act).
    /// </summary>
    bool GuardsMount(Creature mount, int attackRoll)
    {
        if (!ForkClassRules.Pnp(_world) || _world.Systems.OfType<ForkMountSystem>().FirstOrDefault()?.RiderOf(mount) is not { } rider || rider == mount
            || !HasFeat(rider, FeatMountedCombat) || !CanAttack(rider, defending: true)) return false;
        if (_mountGuards.TryGetValue(rider.Id, out double at) && _world.Time - at < RoundSeconds) return false;
        _mountGuards[rider.Id] = _world.Time;
        return Dice.Roll(20) + CreatureRules.SkillRank(_world, rider, ForkMountSystem.SkillRide) > attackRoll;
    }

    /// <summary>A charge's blow from a creature riding: a lance doubles the damage (PHB p.157); Spirited Charge doubles a melee weapon's and triples a lance's (PHB p.100).</summary>
    int MountedChargeExtra(Creature c, Item? weapon)
    {
        if (Steed(c) == null || weapon != null && Creature is { } r && r.Stats(weapon).Ranged) return 0;
        bool lance = weapon?.BaseItem == BaseLance;
        return HasFeat(c, FeatSpiritedCharge) ? (lance ? 2 : 1) : lance ? 1 : 0;
    }

    /// <summary>Strength (or the better of Strength and Dexterity) and size alone, as an overrun's counter is made.</summary>
    int SizeCheck(Creature c, bool best)
    {
        int ability = CreatureRules.AbilityModifier(_world, c, NwRules.AbilityStr);
        if (best) ability = Math.Max(ability, CreatureRules.AbilityModifier(_world, c, NwRules.AbilityDex));
        return ability + 4 * (c.Size - MediumSize);
    }

    /// <summary>Straight from the creature to the target (zero when they stand on each other).</summary>
    static Vector2 Heading(Creature c, Creature t)
    {
        var d = new Vector2(t.Position.X - c.Position.X, t.Position.Y - c.Position.Y);
        return d.LengthSquared() < 1e-6f ? Vector2.Zero : Vector2.Normalize(d);
    }

    static float Apart(Creature c, Creature t) => Vector2.Distance(new(c.Position.X, c.Position.Y), new(t.Position.X, t.Position.Y));

    // ------------------------------------------------------------------ bull rush

    /// <summary>
    /// Bull rush: moving into the defender's space draws an attack of opportunity from every enemy threatening the pusher,
    /// the defender too (not with Improved Bull Rush), then Strength checks, the charging one +2, Improved Bull Rush +4.
    /// Won, the defender is pushed back 5 feet and 5 more for each 5 by which the check was won, the pusher moving along
    /// as far as its speed allows; the one pushed, and the pusher if it follows, draw attacks of opportunity from the
    /// others threatening them (not from each other). While they share the space, a swing by anyone else at one of them
    /// has a 25% chance to strike the other (SRD "Bull Rush"). Lost, the pusher is set back 5 feet, or falls if it can't
    /// be. Returns whether the defender was pushed.
    /// </summary>
    public bool BullRush(Creature c, Creature target, bool charging)
    {
        var how = TakeScripted();
        bool improved = ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ImprovedBullRush);
        bool provokes = how?.NoAoo != true && !SavantForm.Pushes(_world, c);
        BeginHostility(c, target);
        if (charging && !MeetCharge(c, target)) return false;
        if (provokes) RushOpportunities(c, target, fromOther: !improved);
        if (HitPoints.IsDead(c) || !CanAttack(c)) return false;

        // Rampaging Bull Rush: in a rage, -4 on the check and whoever is pushed back falls.
        bool rampaging = HasFeat(c, FeatRampagingBullRush) && c.Effects.Any(e => e.SpellId == CreatureRules.BarbarianRageSpell);
        int mine = Dice.Roll(20) + BodyCheck(c, false, strengthOnly: true, move: ForkBodyMods.BullRush) + (charging ? 2 : 0) + (improved ? 4 : 0) - (rampaging ? 4 : 0) + (how?.Bonus ?? 0) + SavantForm.Shove(_world, c, target);
        int theirs = Dice.Roll(20) + BodyCheck(target, true, strengthOnly: true, move: ForkBodyMods.BullRush) + SavantForm.Shove(_world, target, c);
        var way = Heading(c, target);
        if (mine > theirs)
        {
            if (!MayBeMoved(target, c)) return false;
            // The one that stays where it is pushes 5 feet and no farther.
            bool follows = how?.Follow != false;
            int squares = follows ? Math.Min(1 + (mine - theirs) / 5, Math.Max(1, ForkFlight.SpeedFeet(_world, c) / 5)) : 1, pushed = 0;
            RushOpportunities(target, c, fromOther: false);
            if (follows && !HitPoints.IsDead(c)) RushOpportunities(c, target, fromOther: false);
            if (HitPoints.IsDead(target)) return false;
            for (; pushed < squares && Movement.StepTo(_world, target, way * Square); pushed++)
                if (follows) Movement.StepTo(_world, c, way * Square);
            bool over = pushed < squares && OverTheEdge(target, way * Square);
            if (over) pushed++;
            TellBoth(c, target, over ? $"Bull rush: pushed over the edge ({mine} vs. {theirs})." : pushed > 0 ? $"Bull rush: pushed back {pushed * 5} feet ({mine} vs. {theirs})." : $"Bull rush: the target has no room to go back ({mine} vs. {theirs}).");
            if (!over && pushed < squares && Progression.ForkVariantEffects.WallSlam(_world, c) is var (dice, sides, factor))   // DS-06: stopped by a wall, the momentum drives it in
            {
                int slam = Dice.Roll(dice, sides) + factor * Math.Max(0, CreatureRules.AbilityModifier(_world, c, NwRules.AbilityStr));
                HitPoints.Damage(_world, target, c.Id, Math.Max(1, slam), CombatK.DamageBludgeoning);
                TellBoth(c, target, $"Bull rush: slammed into the wall for {slam} damage.");
            }
            if (rampaging && pushed > 0 && CanFall(target, c)) KnockProne(c, target);
            return pushed > 0;
        }
        TellBoth(c, target, $"Bull rush failed ({mine} vs. {theirs}).");
        if (how?.NoCounter != true && !Movement.StepTo(_world, c, -way * Square) && CanFall(c, target)) KnockProne(target, c);
        return false;
    }

    /// <summary>The chance in a hundred that a swing at one of a bull rush's two strikes the other (SRD: 25%).</summary>
    public const int RushStrayChance = 25;

    /// <summary>
    /// A bull rush's attacks of opportunity on <paramref name="mover"/>, made now: every enemy threatening it, the other
    /// party only when <paramref name="fromOther"/>; a swing by a third has <see cref="RushStrayChance"/> to go to the other.
    /// </summary>
    void RushOpportunities(Creature mover, Creature other, bool fromOther)
    {
        if (mover.Area == null) return;
        foreach (var o in mover.Area.Objects.ToList())
        {
            if (HitPoints.IsDead(mover)) return;
            if (o is not Creature t || t == mover || t == other && !fromOther || HitPoints.IsDead(t) || !Threatens(t, mover)
                || t.ActionModes.Contains(CombatK.ModeStealth) || t.ActionModes.Contains(CombatK.ModeParry)) continue;
            bool stray = t != other && !HitPoints.IsDead(other) && Dice.Roll(100) <= RushStrayChance;
            int before = t.Actions.Count;
            AttackOfOpportunity(t, stray ? other : mover);
            // A stray swing doesn't turn an idle creature on the one it struck by mistake: it takes up the fight with the mover.
            if (stray && t.Actions.Count > before && t.Actions[0] is AttackAction go && go.Target == other.Id) go.Target = mover.Id;
        }
    }

    // ------------------------------------------------------------------ overrun

    /// <summary>
    /// Overrun: the defender's attack of opportunity, then it steps aside if it may and wants to; otherwise opposed checks
    /// (Strength against the defender's better of Strength and Dexterity and its stability). Won, the defender is
    /// knocked down and the mover goes on past it. Lost, the defender tries to knock it down in return (size and
    /// the abilities alone), and the mover is set back 5 feet, falling if that was a knockdown or if the space is taken.
    /// Returns whether the mover got past.
    /// </summary>
    public bool Overrun(Creature c, Creature target)
    {
        var how = TakeScripted();
        bool improved = ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ImprovedOverrun);
        bool provokes = how?.NoAoo != true && Threatens(target, c);
        _overruns[c.Id] = _world.Time;
        BeginHostility(c, target);
        if (provokes) AttackOfOpportunity(target, c);
        if (HitPoints.IsDead(c) || !CanAttack(c)) return false;
        var way = Heading(c, target);
        // Trample (PHB p.103): a rider's mount does the same as a centaur's hooves.
        var hooves = Steed(c) is { } steed && HasFeat(c, FeatTrample) ? steed : c;
        bool trample = HasFeat(c, FeatCentaurTrample) || hooves != c;
        if (!improved && !trample && target.IsPC && target.Locals.Ints.GetValueOrDefault(AvoidLocal) == 1)
        {
            TellBoth(c, target, "Overrun: the target steps aside.");
            Movement.StepTo(_world, c, way * (Apart(c, target) + Square));
            return true;
        }
        // Mounted, the mount makes the check, with its own size (PHB p.157 "Mounted Combat").
        var body = Steed(c) ?? c;
        if (WinsOpposed(BodyCheck(body, false, move: ForkBodyMods.Overrun) + (improved ? 4 : 0) + (how?.Bonus ?? 0) + SavantForm.Shove(_world, c, target) + OpenWinter.Game.Rules.ForkBonuses.Extra(_world, c, "Overrun"),
                BodyCheck(target, true, overrun: true, move: ForkBodyMods.Overrun) + SavantForm.Shove(_world, target, c), out int mine, out int theirs, c, target))
        {
            bool fell = CanFall(target, c);
            if (fell) KnockProne(c, target);
            // Centaur Trample: a hoof at whoever was knocked down.
            if (fell && trample && !HitPoints.IsDead(target)) Resolve(Rules.Context(hooves, target, hooves.Equipment.GetValueOrDefault(EquipSlot.CreatureBite) ?? hooves.Equipment.GetValueOrDefault(EquipSlot.CreatureLeft), false, Dice), 1f);
            TellBoth(c, target, $"Overrun: ridden down ({mine} vs. {theirs}).");
            Movement.StepTo(_world, c, way * (Apart(c, target) + Square));
            return true;
        }
        TellBoth(c, target, $"Overrun failed ({mine} vs. {theirs}).");
        if (how?.NoCounter == true) return false;
        bool down = CanFall(c, target) && WinsOpposed(SizeCheck(target, false), SizeCheck(body, true), out _, out _, target, body);
        bool back = Movement.StepTo(_world, c, -way * Square);
        if (down || !back && CanFall(c, target))
        {
            KnockProne(target, c);
            TellBoth(c, target, "Overrun: the mover falls.");
        }
        return false;
    }
}

/// <summary>
/// A charge, a bull rush or an overrun as an action: runs up to the target, then carries it out. A charge takes the whole
/// round: one attack with +2 (or the bull rush, for the charge with a bull rush) and -2 AC to the next round.
/// </summary>
public sealed class ForkMoveAction : GameAction
{
    public required ForkManeuvers.Kind Maneuver;
    public uint Target = GameObject.InvalidId;
    MoveAction? _move;
    bool _started;

    bool Charges => Maneuver is ForkManeuvers.Kind.Charge or ForkManeuvers.Kind.ChargeBullRush or ForkManeuvers.Kind.ShieldCharge or ForkManeuvers.Kind.ShieldSlam;
    public override int ActionType => 3;     // ACTION_ATTACKOBJECT
    public override int TurnCost => Charges ? TurnEconomy.FullRound : TurnEconomy.Standard;

    public override ActionStatus Step(World world, GameObject owner, float dt)
    {
        if (owner is not Creature c || !ForkManeuvers.On(world, Maneuver) || !CombatSystem.CanAttack(c)) return ActionStatus.Failed;
        var combat = world.System<CombatSystem>();
        var target = world.Get(Target) as Creature;
        if (!_started)
        {
            if (combat.ManeuverBusy(c)) return ActionStatus.InProgress;
            if (combat.ManeuverRefusal(c, Maneuver, target) is { } why) { ForkManeuvers.Tell(world, c, why); return ActionStatus.Failed; }
            _started = true;
            if (c.HasPlayer) TurnEconomy.Note(world, c, TurnCost);
            if (Charges)
            {
                combat.BeginCharge(c, target);
                if (target != null) world.System<ForkOnAttackSystem>().Trigger(c, target, ForkOnAttackSystem.WhenCharge);   // request 207
            }
        }
        if (target == null || target.IsDead || target.Area != c.Area) return ActionStatus.Failed;
        if (!combat.ManeuverReaches(c, target))
        {
            _move ??= new MoveAction { TargetObject = target.Id, TargetOrigin = true, Range = combat.MeleeDistance(c, target), Run = true };
            var status = _move.Step(world, c, dt);
            if (status == ActionStatus.InProgress) return status;
            _move = null;
            if (!combat.ManeuverReaches(c, target)) return ActionStatus.Failed;
        }
        if (_move != null) { _move.Cancel(world, c); _move = null; Movement.Stop(c); }
        switch (Maneuver)
        {
            case ForkManeuvers.Kind.Charge: combat.ChargeAttack(c, target); break;
            case ForkManeuvers.Kind.ShieldCharge: combat.ShieldChargeAttack(c, target, slam: false); break;
            case ForkManeuvers.Kind.ShieldSlam: combat.ShieldChargeAttack(c, target, slam: true); break;
            case ForkManeuvers.Kind.ChargeBullRush: combat.BullRush(c, target, charging: true); break;
            case ForkManeuvers.Kind.BullRush: combat.BullRush(c, target, charging: false); break;
            default: combat.Overrun(c, target); break;
        }
        if (Maneuver is ForkManeuvers.Kind.BullRush or ForkManeuvers.Kind.ChargeBullRush) combat.SpendRoundOf(c);
        if (c is { HasPlayer: true, IsDead: false } && c.Actions.Count == 1 && !target.IsDead) c.Actions.Add(new AttackAction { Target = target.Id });
        return ActionStatus.Done;
    }

    public override void Cancel(World world, GameObject owner)
    {
        _move?.Cancel(world, owner);
        _move = null;
    }
}
