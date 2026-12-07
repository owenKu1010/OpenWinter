using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The maneuvers made in place of one melee attack (tabletop rules; SRD "Trip", "Disarm", "Sunder"): chosen, they take the place of
/// the next main-hand attack on that target, at that attack's bonus; the round's other attacks go on.
/// </summary>
public sealed partial class CombatSystem
{
    const int MediumSize = 3;
    /// <summary>
    /// How long a tripped creature lies: getting up is a move action, half a round. (The book lets it act lying down, at
    /// -4; the game's knockdown doesn't.)
    /// </summary>
    public const float ProneSeconds = RoundSeconds / 2;

    readonly Dictionary<uint, (ForkManeuvers.Kind Kind, uint Target)> _strikes = new();

    /// <summary>The maneuver waiting for this creature's next main-hand attack.</summary>
    public ForkManeuvers.Kind PendingStrike(Creature c) => _strikes.TryGetValue(c.Id, out var s) ? s.Kind : ForkManeuvers.Kind.None;

    /// <summary>Chooses a maneuver for the next main-hand attack on a target, and fights it.</summary>
    public void QueueStrike(Creature c, ForkManeuvers.Kind kind, Creature target)
    {
        _strikes[c.Id] = (kind, target.Id);
        if (TargetOf(c) == target.Id && c.Actions.Count > 0 && c.Actions[0] is AttackAction) return;
        var attack = new AttackAction { Target = target.Id };
        if (c.HasPlayer) ActionQueues.EnqueuePlayerTask(_world, c, attack);
        else if (!AttackAction.Retarget(_world, c, target.Id)) c.Actions.Insert(0, attack);
    }

    /// <summary>The creature's own chance in a hundred, each round, to sunder; -1 never. Unset: <see cref="NpcSunderModuleLocal"/>.</summary>
    public const string NpcSunderLocal = "OW_SUNDER";
    /// <summary>On the module: the chance for creatures without Improved Sunder that have none of their own; -1 none.</summary>
    public const string NpcSunderModuleLocal = "OW_NPC_SUNDER";
    public const int NpcSunderChance = 5, NpcImprovedSunderChance = 30;
    /// <summary>Intelligence at or under this (beasts, the mindless) never thinks of it, unless its own local says so.</summary>
    public const int NpcSunderMind = 3;

    /// <summary>
    /// A creature nobody plays may sunder with the first attack of its round (the book lets anyone; how often is the
    /// game's): the weapon the target holds, else its shield. Those that follow a player don't, unless they are told to
    /// by their own local, so that they leave the spoils whole; nor do the witless, nor one whose hardest blow the item's
    /// hardness would stop.
    /// </summary>
    public int NpcSunderChanceOf(Creature c)
    {
        if (c.IsPC || c.Player != null) return 0;
        int own = c.Locals.Ints.GetValueOrDefault(NpcSunderLocal);
        if (own != 0) return own;
        if (Society.AssociateService.PlayerMaster(_world, c) != null || CreatureRules.AbilityScore(_world, c, NwRules.AbilityInt) <= NpcSunderMind) return 0;
        if (ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ImprovedSunder)) return NpcImprovedSunderChance;
        int all = _world.Module.Locals.Ints.GetValueOrDefault(NpcSunderModuleLocal);
        return all != 0 ? all : NpcSunderChance;
    }

    void ChooseNpcSunder(Creature c, GameObject target, PlannedAttack planned)
    {
        if (c.IsPC || planned.OffHand || planned.Extra || planned.Penalty != 0 || planned.OpportunityTarget != GameObject.InvalidId
            || target is not Creature t || _strikes.ContainsKey(c.Id) || !ForkManeuvers.On(_world, ForkManeuvers.Kind.SunderWeapon) || !ForkManeuvers.Lists(_world, ForkManeuvers.Kind.SunderWeapon)
            || c.Equipment.GetValueOrDefault(EquipSlot.RightHand) == null) return;
        int chance = NpcSunderChanceOf(c);
        if (chance <= 0) return;
        var kind = ManeuverRefusal(c, ForkManeuvers.Kind.SunderWeapon, t) == null ? ForkManeuvers.Kind.SunderWeapon
            : ManeuverRefusal(c, ForkManeuvers.Kind.SunderShield, t) == null ? ForkManeuvers.Kind.SunderShield : ForkManeuvers.Kind.None;
        if (kind == ForkManeuvers.Kind.None || !CanMarItem(c, t, SunderedItem(t, kind == ForkManeuvers.Kind.SunderShield)!)) return;
        if (Dice.Roll(100) <= chance) _strikes[c.Id] = (kind, t.Id);
    }

    /// <summary>Its hardest blow with the weapon in hand (dice, Strength, enhancement) gets past the item's hardness.</summary>
    public bool CanMarItem(Creature c, Creature holder, Item item)
    {
        if (Creature is not { } r || NaturalWeapons.Melee(_world, r, c) is not { } weapon || NaturalWeapons.IsUnarmedStrike(_world, weapon) || ForkSunder.Of(_world, item) is not { } d) return false;
        var a = Rules.Context(c, holder, weapon, false, Dice);
        var stats = r.Stats(weapon);
        var (count, die) = r.WeaponDiceOf(a, stats);
        int most = count * die + r.StrengthDamage(a, stats) + Math.Max(0, ForkSunder.Enhancement(_world, weapon)) + (ForkClassRules.ExoticSunder(_world, c, weapon) ? 6 : 0);
        return most > (OpenWinter.Game.Rules.ForkBonuses.IgnoresHardness(_world, c, ranged: false) ? 0 : ForkSunder.EffectiveHardness(OpenWinter.Game.Rules.ForkBonuses.CutHardness(_world, c, d.Hardness), weapon));
    }

    /// <summary>A planned attack comes up: carries out the maneuver chosen in its place. False leaves the attack as it is.</summary>
    bool TakeStrike(Creature c, GameObject target, PlannedAttack planned, float swing)
    {
        ChooseNpcSunder(c, target, planned);
        if (_strikes.Count == 0 || planned.OffHand || planned.OpportunityTarget != GameObject.InvalidId || !_strikes.Remove(c.Id, out var strike)) return false;
        bool sunder = strike.Kind is ForkManeuvers.Kind.SunderWeapon or ForkManeuvers.Kind.SunderShield;   // not one of PRC8's
        if (strike.Target != target.Id || target is not Creature t || !(sunder ? ForkManeuvers.On(_world, strike.Kind) : strike.Kind == ForkManeuvers.Kind.Grapple ? GrappleReplaced : ForkManeuvers.Replaces(_world, strike.Kind))) return false;
        if (ManeuverRefusal(c, strike.Kind, t) is { } why) { ForkManeuvers.Tell(_world, c, why); return false; }
        State(c).SwingTarget = t.Id;
        State(c).LastSwingAt = _world.Time;
        if (sunder) Sunder(c, t, strike.Kind == ForkManeuvers.Kind.SunderShield, planned.Penalty, swing);
        else if (strike.Kind == ForkManeuvers.Kind.Trip) Trip(c, t, planned.Penalty, swing);
        else if (strike.Kind == ForkManeuvers.Kind.Grapple) GrappleAttempt(c, t, planned.Penalty, swing);
        else DisarmAttempt(c, t, planned.Penalty, swing);
        return true;
    }

    /// <summary>The one attacked is told, and both are in combat.</summary>
    void BeginHostility(Creature c, Creature target)
    {
        TellAttacked(c, target);
        foreach (var fighter in new[] { c, target })
        {
            State(fighter).LastHostile = _world.Time;
            Engage(fighter, fighter == c ? target : c);
        }
        State(target).LastAttacker = c.Id;
        Society.SocietyService.SetLastHostileActor(_world, target, c);
    }

    /// <summary>Shows the swing of a maneuver; what came of it is told in words.</summary>
    void ShowStrike(AttackContext a, bool hit, int roll, int bonus, int against, float swing)
    {
        a.ShowFeedback = false;
        var o = new AttackOutcome { Context = a, Swing = swing, Roll = roll, AttackBonus = bonus, ArmorClass = against, Hit = hit, Animation = Animation(a), Landed = true };
        State(a.Attacker).LastAttack = o;
        Report(o);
        AttackResolved?.Invoke(o);
    }

    // ------------------------------------------------------------------ shield bash

    readonly Dictionary<uint, double> _bashes = new();

    void NoteShieldBash(AttackContext a)
    {
        if (a.Weapon is { } shield && _world.Resources.TwoDA("baseitems").GetInt(shield.BaseItem, "WeaponWield", 0) == ForkShieldBash.WieldShield
            && !ForkManeuvers.Has(_world, a.Attacker, ForkManeuvers.Kind.ImprovedShieldBash)) _bashes[a.Attacker.Id] = _world.Time;
    }

    /// <summary>It attacked with its shield within the last round, and so has no AC from it (Improved Shield Bash keeps it).</summary>
    public bool ShieldLowered(Creature c) => _bashes.TryGetValue(c.Id, out double at) && _world.Time - at < RoundSeconds;

    // ------------------------------------------------------------------ trip

    /// <summary>The AC a touch meets by the book: size, deflection, and Dexterity and dodge unless denied (the game's own touch attacks leave those out).</summary>
    public int TouchArmor(AttackContext a)
    {
        if (a.Target is not Creature t) return 10;
        var p = CreatureRules.ArmorClass(_world, t, a.Attacker);
        int dex = a.TargetDeniedDex ? Math.Min(0, p.Dex) : p.Dex, dodge = a.TargetDeniedDex ? 0 : p.Dodge;
        return 10 + p.Size + p.Deflection + dex + dodge - p.Penalty + CreatureRules.InsightArmor(_world, t, a.Attacker, a.TargetDeniedDex)
            + ForkManeuvers.ArmorModifier(_world, a) + ShieldWard(t);
    }

    /// <summary>A Strength check of these maneuvers, or (for the defender) Dexterity if better: 4 for each size from Medium, and being stable.</summary>
    public int BodyCheck(Creature c, bool defending, bool strengthOnly = false, bool overrun = false, char move = ForkBodyMods.Trip)
    {
        int ability = CreatureRules.AbilityModifier(_world, c, NwRules.AbilityStr), which = NwRules.AbilityStr;
        if (defending && !strengthOnly)
        {
            // What is granted to checks of one ability counts in the choice; what is kept for one roll goes to the one chosen.
            int dexterity = CreatureRules.AbilityModifier(_world, c, NwRules.AbilityDex);
            if (dexterity + OpenWinter.Game.Rules.ForkBonuses.ToCheck(_world, c, NwRules.AbilityDex) > ability + OpenWinter.Game.Rules.ForkBonuses.ToCheck(_world, c, NwRules.AbilityStr))
                (ability, which) = (dexterity, NwRules.AbilityDex);
        }
        return ability + 4 * (ManeuverSize(c, move) - MediumSize) + (defending ? ForkWeapons.Stability(_world, c, overrun) : 0)
            + ForkClassRules.AbilityCheck(_world, c, which, rolled: true) + ForkBodyMods.Bonus(_world, c, move, defending)
            + (defending ? ShieldWard(c) + OpenWinter.Game.Rules.ForkBonuses.ToResist(_world, c, move) : 0);
    }

    /// <summary>The creature's size for a maneuver's checks and limits: a size larger with a powerful build (fork_bodymod.2da, Size).</summary>
    public int ManeuverSize(Creature c, char move) => c.Size + ForkBodyMods.SizeStep(_world, c, move);

    /// <summary>
    /// Opposed checks whose rule names no winner of a tie (trip, overrun): the higher modifier wins one, and with the
    /// same modifier both roll again (PHB "Opposed Checks"). True when the first side wins.
    /// </summary>
    bool WinsOpposed(int myModifier, int theirModifier, out int mine, out int theirs, Creature? me = null, Creature? them = null, int kind = OpenWinter.Game.Rules.ForkOnceBonus.Check)
    {
        // request 706-2: a bonus kept to be used at once counts on the engine's own opposed checks, and one that turns the loss around is spent on it
        if (me != null) myModifier += OpenWinter.Game.Rules.ForkOnceEffect.TakeAlways(_world, me, kind);
        if (them != null) theirModifier += OpenWinter.Game.Rules.ForkOnceEffect.TakeAlways(_world, them, kind);
        bool won = Opposed(myModifier, theirModifier, out mine, out theirs);
        // An ability check (trip, bull rush, overrun: the callers that name the two sides): the loser may use a kept reroll (request 564 item 7).
        if ((won ? them : me) is { } loser && OpenWinter.Game.Rules.ForkOnceEffect.TakeReroll(_world, loser, kind))
        {
            if (won) theirs = Dice.Roll(20) + theirModifier; else mine = Dice.Roll(20) + myModifier;
            if (mine != theirs) won = mine > theirs;
            else if (myModifier != theirModifier) won = myModifier > theirModifier;
        }
        if ((won ? them : me) is { } behind && OpenWinter.Game.Rules.ForkOnceEffect.TakeBonus(_world, behind, kind, Math.Abs(mine - theirs) + 1) is > 0 and var more)
        {
            if (won) theirs += more; else mine += more;
            won = !won;
        }
        return won;
    }

    /// <summary>
    /// Request 774 item 1: opposed attack rolls already thrown (disarm, sunder; the attacker wins only by more). Whoever is behind may use a
    /// kept reroll, then a kept bonus that turns it round. <paramref name="die"/> follows the attacker's reroll.
    /// </summary>
    bool KeptOnAttacks(Creature me, Creature them, ref int die, int myBonus, int theirBonus, ref int mine, ref int theirs)
    {
        const int Kind = OpenWinter.Game.Rules.ForkOnceBonus.Attack;
        bool won = mine > theirs;
        var loser = won ? them : me;
        if (OpenWinter.Game.Rules.ForkOnceEffect.TakeReroll(_world, loser, Kind))
        {
            if (won) theirs = Dice.Roll(20) + theirBonus;
            else { die = Dice.Roll(20); mine = die + myBonus; }
            won = mine > theirs;
        }
        loser = won ? them : me;
        if (OpenWinter.Game.Rules.ForkOnceEffect.TakeBonus(_world, loser, Kind, Math.Abs(mine - theirs) + 1) is > 0 and var more)
        {
            if (won) theirs += more; else mine += more;
            won = mine > theirs;
        }
        return won;
    }

    int KeptAtOnce(Creature c) => OpenWinter.Game.Rules.ForkOnceEffect.TakeAlways(_world, c, OpenWinter.Game.Rules.ForkOnceBonus.Attack);

    bool Opposed(int myModifier, int theirModifier, out int mine, out int theirs)
    {
        for (int again = 0; ; again++)
        {
            mine = Dice.Roll(20) + myModifier;
            theirs = Dice.Roll(20) + theirModifier;
            if (mine != theirs) return mine > theirs;
            if (myModifier != theirModifier) return myModifier > theirModifier;
            if (again == 20) return false;
        }
    }

    /// <summary>
    /// Knocked down by a maneuver. Classic rules: <see cref="ProneSeconds"/>. Tabletop rules (PHB p.311 "Prone"): it lies
    /// until its own next turn begins and gets up then, spending that turn's move action (<see cref="ForkProne.StandUp"/>),
    /// at most a round.
    /// </summary>
    void KnockProne(Creature by, Creature c)
    {
        bool pnp = ForkClassRules.Pnp(_world);
        // Tabletop rules: a rider knocked down comes out of the saddle; a mount that goes down throws its rider (PHB p.80 "Ride").
        if (pnp && _world.Systems.OfType<ForkMountSystem>().FirstOrDefault() is { } mounts)
        {
            if (Steed(c) != null && mounts.Throw(c) == 0) return;   // fell out of the saddle: already lying there
            if (mounts.RiderOf(c) is { } rider && rider != c) mounts.Throw(rider);
        }
        var e = MakeEffect("KNOCKDOWN", by);
        ApplyEffect(e, c, pnp ? RoundSeconds : ProneSeconds);
        // The one applied is a copy that carries the id it is removed by.
        if (pnp && c.Effects.LastOrDefault(x => x.Type == e.Type && x.Creator == by.Id) is { } applied) _proneTillTurn[c.Id] = (applied, _world.Time);
    }

    readonly Dictionary<uint, (Scripting.Effect Knockdown, double Since)> _proneTillTurn = new();

    /// <summary>The creature's turn begins: a maneuver's knockdown from before now ends, and it gets up (tabletop rules).</summary>
    void RiseOnTurn(Creature c)
    {
        if (!_proneTillTurn.TryGetValue(c.Id, out var p) || p.Since >= _world.Time) return;
        _proneTillTurn.Remove(c.Id);
        _world.System<EffectSystem>().Remove(c, p.Knockdown);
    }

    /// <summary>A creature thrown down by another (a crush, request 409), unless it can't be knocked down.</summary>
    public void Knockdown(Creature by, Creature c)
    {
        if (CanFall(c, by) && !HasKnockdown(c)) KnockProne(by, c);
    }

    bool CanFall(Creature c, Creature by) => !CreatureRules.IsImmune(_world, c, NwRules.ImmunityKnockdown, by);

    /// <summary>
    /// Trip: a touch attack, bare-handed (which draws an attack of opportunity) or with a weapon that trips, then opposed
    /// checks. Lost, the target may trip back at once; a tripper with a weapon that can be dropped drops it instead of
    /// falling if so set (<see cref="ForkClassRules.TripDropLocal"/>). Improved Trip: no attack of opportunity, +4, and the
    /// attack is made after all. Returns whether the target went down.
    /// </summary>
    /// <summary>
    /// The trip of a creature whose bite trips (the wolf): on a hit, an opposed check at once, with no touch attack and
    /// nothing provoked, and the target can't trip it back.
    /// </summary>
    public bool TripOnHit(Creature c, Creature target, int bonus = 0)
    {
        if (target.Size > ManeuverSize(c, ForkBodyMods.Trip) + 1 || !CanFall(target, c)) return false;
        bool won = WinsOpposed(BodyCheck(c, defending: false) + bonus, BodyCheck(target, defending: true), out int mine, out int theirs, c, target);
        if (won) KnockProne(c, target);
        TellBoth(c, target, won ? $"Trip: knocked down ({mine} vs. {theirs})." : $"Trip failed ({mine} vs. {theirs}).");
        return won;
    }

    /// <summary>
    /// Creature or module int, bits: 1 = the defender doesn't trip back when a trip on it fails, 2 = doesn't try to disarm
    /// back when a disarm on it fails. The book lets it (SRD "Trip", "Disarm"); unset, it always does. The creature's own
    /// local wins where it is set (-1 = it does, whatever the module says).
    /// </summary>
    public const string NoCounterLocal = "OW_NO_COUNTER";
    public const int NoCounterTrip = 1, NoCounterDisarm = 2;

    bool Declines(Creature defender, int bit)
    {
        int own = defender.Locals.Ints.GetValueOrDefault(NoCounterLocal);
        int bits = own != 0 ? own : _world.Module.Locals.Ints.GetValueOrDefault(NoCounterLocal);
        return bits > 0 && (bits & bit) != 0;
    }

    public bool Trip(Creature c, Creature target, int penalty = 0, float swing = 1f)
    {
        if (Creature is not { } r) return false;
        var how = TakeScripted();
        bool improved = ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ImprovedTrip);
        var main = r.Weapons(c).Main;
        var weapon = ForkWeapons.Trips(_world, main) ? main : null;
        bool provokes = how?.NoAoo != true && weapon == null && !improved && !HasFeat(c, CombatK.FeatImprovedUnarmedStrike) && !NaturalWeapons.ArmedByNature(_world, r, c) && Threatens(target, c);
        BeginHostility(c, target);
        if (provokes) AttackOfOpportunity(target, c);
        if (HitPoints.IsDead(c) || !CanAttack(c)) return false;

        var a = Rules.Context(c, target, weapon, false, Dice);
        a.Penalty = penalty;
        int bonus = Rules.AttackBonus(a), armor = TouchArmor(a), roll = how?.NoTouch == true ? 20 : Dice.Roll(20);
        bool touched = how?.NoTouch == true || roll == 20 || roll != 1 && roll + bonus >= armor;
        if (touched && how?.NoTouch != true && Rules.Concealment(a) is var pct and > 0 && Dice.Roll(100) <= pct) touched = false;
        if (how?.NoTouch != true) { ShowStrike(a, touched, roll, bonus, armor, swing); CreatureRules.UseUpNextArmor(_world, target, c); }
        if (!touched) { TellBoth(c, target, "Trip: the touch misses."); return false; }

        // A rider may resist with Ride instead (PHB p.158 "Mounted Combat"): won, it is pulled from the saddle.
        int resist = BodyCheck(target, defending: true);
        if (Steed(target) != null) resist = Math.Max(resist, CreatureRules.SkillRank(_world, target, ForkMountSystem.SkillRide));
        if (WinsOpposed(BodyCheck(c, defending: false) + (improved ? 4 : 0) + (how?.Bonus ?? 0), resist, out int mine, out int theirs, c, target))
        {
            if (!CanFall(target, c)) { TellBoth(c, target, "Trip: the target can't be knocked down."); return false; }
            KnockProne(c, target);
            TellBoth(c, target, $"Trip: knocked down ({mine} vs. {theirs}).");
            if (improved && !HitPoints.IsDead(target))
            {
                var after = Rules.Context(c, target, NaturalWeapons.Melee(_world, r, c), false, Dice);
                after.Penalty = penalty;
                if (!after.Ranged) Resolve(after, swing);
            }
            return true;
        }
        TellBoth(c, target, $"Trip failed ({mine} vs. {theirs}).");
        if (how?.NoCounter == true || Declines(target, NoCounterTrip) || !CanAttack(target) || c.Size > ManeuverSize(target, ForkBodyMods.Trip) + 1 || !CanFall(c, target)) return false;
        if (WinsOpposed(BodyCheck(c, defending: true), BodyCheck(target, defending: false), out mine, out theirs, c, target)) return false;
        if (weapon is { Plot: false, Cursed: false } && ForkWeapons.DropsToStayUp(_world, weapon) && ForkClassRules.DropsWeaponToAvoidFall(c))
        {
            Disarm(c, weapon);
            TellBoth(c, target, "Tripped back: dropped the weapon to stay up.");
            return false;
        }
        KnockProne(target, c);
        TellBoth(c, target, $"Tripped back: knocked down ({theirs} vs. {mine}).");
        return false;
    }

    // ------------------------------------------------------------------ disarm

    /// <summary>What a disarm goes for: the weapon in the main hand, else one in the off hand (never a shield).</summary>
    public Item? DisarmedItem(Creature target) => SunderedItem(target, shield: false);

    /// <summary>A disarm's opposed attack roll: two-handed +4, light (and bare hands) -4, the larger +4 per size, and the weapon's own bonus.</summary>
    public int DisarmModifier(Creature c, Item? weapon, Creature other) =>
        (ForkWeapons.GripOf(_world, c, weapon) switch { ForkSunder.Grip.TwoHanded => 4, ForkSunder.Grip.Light => -4, _ => 0 })
        + 4 * Math.Max(0, ManeuverSize(c, ForkBodyMods.Disarm) - ManeuverSize(other, ForkBodyMods.Disarm)) + ForkWeapons.DisarmBonus(_world, weapon);

    /// <summary>
    /// Disarm: the target makes an attack of opportunity, and one that hurts spoils the attempt; then opposed attack rolls.
    /// The weapon falls to the ground, or into the hands of a bare-handed attacker. Lost, the target may try to disarm the
    /// attacker at once. Improved Disarm: no attack of opportunity, +4, no try in return.
    /// </summary>
    public bool DisarmAttempt(Creature c, Creature target, int penalty = 0, float swing = 1f)
    {
        if (Creature is not { } r || DisarmedItem(target) is not { } item) return false;
        // A locked gauntlet keeps the weapon in the hand (PHB "Gauntlet, Locked"): no disarm attempt can take it.
        if (OpenWinter.Game.Rules.ForkGear.LockedHand(target))
        {
            TellBoth(c, target, "Disarm: its gauntlet is locked.");
            return false;
        }
        var how = TakeScripted();
        bool improved = ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ImprovedDisarm);
        bool provokes = how?.NoAoo != true && !improved && Threatens(target, c);
        BeginHostility(c, target);
        if (provokes && AttackOfOpportunity(target, c) is { Dealt: > 0 })
        {
            TellBoth(c, target, "Disarm: the attack of opportunity spoils the attempt.");
            return false;
        }
        if (HitPoints.IsDead(c) || !CanAttack(c) || item.IsDestroyed || !target.Equipment.Values.Contains(item)) return false;

        var weapon = r.Weapons(c).Main;
        bool melee = ForkWeapons.IsMelee(_world, item);
        var a = Rules.Context(c, target, NaturalWeapons.Melee(_world, r, c), false, Dice);   // a natural weapon disarms as itself
        a.Penalty = penalty;
        int roll = Dice.Roll(20), bonus = Rules.AttackBonus(a) + DisarmModifier(c, weapon, target) + (improved ? 4 : 0) + ForkBodyMods.Bonus(_world, c, ForkBodyMods.Disarm, false) + (how?.Bonus ?? 0) + KeptAtOnce(c);
        // Something that isn't a melee weapon is defended bare-handed, at -4 more.
        var held = melee ? item : null;
        int defence = Rules.AttackBonus(Rules.Context(target, c, held, false, Dice)) + DisarmModifier(target, held, c) - (melee ? 0 : 4) + ForkBodyMods.Bonus(_world, target, ForkBodyMods.Disarm, true) + ShieldWard(target) + OpenWinter.Game.Rules.ForkBonuses.ToResist(_world, target, ForkBodyMods.Disarm) + KeptAtOnce(target);
        int total = roll + bonus, theirs = Dice.Roll(20) + defence;
        bool won = KeptOnAttacks(c, target, ref roll, bonus, defence, ref total, ref theirs);
        ShowStrike(a, won, roll, total - roll, theirs, swing);
        TellBoth(c, target, won ? $"Disarm: disarmed ({total} vs. {theirs})." : $"Disarm failed ({total} vs. {theirs}).");
        if (won) return LoseWeapon(target, item, c, bareHanded: weapon == null && !NaturalWeapons.ArmedByNature(_world, r, c) && how?.Drop != true);
        if (how?.NoCounter == true || Declines(target, NoCounterDisarm) || improved || !melee || weapon == null || !CanAttack(target)) return false;

        int back = Dice.Roll(20) + Rules.AttackBonus(Rules.Context(target, c, item, false, Dice)) + DisarmModifier(target, item, c) + ForkBodyMods.Bonus(_world, target, ForkBodyMods.Disarm, false);
        int keep = Dice.Roll(20) + Rules.AttackBonus(Rules.Context(c, target, weapon, false, Dice)) + DisarmModifier(c, weapon, target) + ForkBodyMods.Bonus(_world, c, ForkBodyMods.Disarm, true);
        if (back <= keep || !c.Disarmable || weapon.Plot) return false;
        TellBoth(c, target, $"Disarmed in return ({back} vs. {keep}).");
        LoseWeapon(c, weapon, target, bareHanded: false);
        return false;
    }

    /// <summary>
    /// A disarm by a force (telekinesis): d20 + <paramref name="bonus"/> against the target's opposed attack roll, from
    /// any area and under either rules; no attack of opportunity, no try in return, and the weapon falls to the ground (or, <paramref name="seize"/>, goes into the force's own pack; request 564-8).
    /// </summary>
    public int ForceDisarm(Creature c, Creature target, int bonus, bool seize = false)
    {
        if (c == target || target.Area == null || HitPoints.IsDead(c) || HitPoints.IsDead(target) || ForkTimeStop.HeldFrom(target, c) || ForkCannotTarget.Barred(target, c)
            || Creature == null || DisarmedItem(target) is not { } item || !target.Disarmable || item.Plot) return ManeuverCannot;
        BeginHostility(c, target);
        bool melee = ForkWeapons.IsMelee(_world, item);
        var held = melee ? item : null;
        int mine = Dice.Roll(20) + bonus;
        int theirs = Dice.Roll(20) + Rules.AttackBonus(Rules.Context(target, c, held, false, Dice)) + DisarmModifier(target, held, target) - (melee ? 0 : 4) + ForkBodyMods.Bonus(_world, target, ForkBodyMods.Disarm, true) + ShieldWard(target) + OpenWinter.Game.Rules.ForkBonuses.ToResist(_world, target, ForkBodyMods.Disarm);
        bool won = mine > theirs;
        TellBoth(c, target, won ? $"Disarm: disarmed ({mine} vs. {theirs})." : $"Disarm failed ({mine} vs. {theirs}).");
        return won && LoseWeapon(target, item, c, bareHanded: false, seize: seize) ? ManeuverDone : ManeuverFailed;
    }

    /// <summary>The weapon goes (NWNX_ON_DISARM around it; a skip keeps it): to the ground, or to whoever took it bare-handed.</summary>
    bool LoseWeapon(Creature loser, Item weapon, Creature taker, bool bareHanded, bool seize = false)
    {
        var ev = Nwnx.NwnxEvent.Begin(_world, "NWNX_ON_DISARM", loser)?.Add("DISARMER_OBJECT_ID", taker).Add("FEAT_ID", FeatDisarm);
        bool lost = ev?.Before() != true;
        if (lost)
        {
            if (seize && weapon.Droppable && !weapon.Cursed && _world.Inventory.MoveTo(weapon, taker, taker) != null) { }   // 564-8: seized into the taker's pack, not dropped
            else if (bareHanded && weapon.Droppable && !weapon.Cursed && _world.Inventory.MoveTo(weapon, taker, taker) is { } taken)
                _world.Inventory.Equip(taker, taken, EquipSlot.RightHand);
            else Disarm(loser, weapon);
            _world.MarkChanged(loser);
        }
        ev?.Add("ACTION_RESULT", lost).After();
        return lost;
    }
}
