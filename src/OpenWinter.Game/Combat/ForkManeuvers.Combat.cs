using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>Carrying out the tabletop maneuvers of <see cref="ForkManeuvers"/>.</summary>
public sealed partial class CombatSystem
{
    /// <summary>Has attacked this round, or is spending it on a spell or another maneuver.</summary>
    public bool ManeuverBusy(Creature c) => TryState(c) is { } s && (_world.Time < s.SpellRoundEnd
        || s.RoundStart >= 0 && s.NextAttack > 0 && _world.Time < s.RoundStart + s.RoundLength);

    /// <summary>Has swung within its round: its running round of attacks, or the last six seconds.</summary>
    public bool AttackedThisRound(Creature c) => TryState(c) is { } s && (_world.Time - s.LastSwingAt < RoundSeconds
        || s.RoundStart >= 0 && s.NextAttack > 0 && _world.Time < s.RoundStart + s.RoundLength);

    /// <summary>The round is spent: no attacks left in the one running, and no new one for six seconds.</summary>
    public void SpendRoundOf(Creature c) => SpendRound(c);

    void SpendRound(Creature c)
    {
        var s = State(c);
        s.NextAttack = s.Plan.Count;
        s.PendingFeat = -1;
        BeginSpellRound(c, RoundSeconds);
    }

    public bool ManeuverReaches(Creature c, Creature foe) => c.Area != null && c.Area == foe.Area && Distance2(c, foe) <= MeleeReach(c, foe);

    /// <summary>The held item a sunder goes for, or null: the weapon in the main hand, else the off hand, or the shield.</summary>
    public Item? SunderedItem(Creature target, bool shield)
    {
        foreach (int slot in new[] { EquipSlot.RightHand, EquipSlot.LeftHand })
            if (target.Equipment.GetValueOrDefault(slot) is { } item && ForkSunder.BuildOf(_world, item) != ForkSunder.Build.None
                && ForkSunder.IsShield(_world, item) == shield) return item;
        return null;
    }

    /// <summary>Why the maneuver can't be used on this target, or null. (Armour someone wears can't be sundered: there is no such choice.)</summary>
    public string? ManeuverRefusal(Creature c, ForkManeuvers.Kind kind, Creature? target)
    {
        const string BadTarget = "You can't do that to this target.";
        if (target == null || target == c || target.Area == null || target.Area != c.Area || target.IsDestroyed || HitPoints.IsDead(target)
            || Creature is not { } r) return BadTarget;
        if (ForkTimeStop.HeldFrom(target, c)) return ForkTimeStop.Refusal;
        if (ForkCannotTarget.Barred(target, c)) return ForkCannotTarget.Refusal;
        var main = r.Weapons(c).Main;
        if (kind is ForkManeuvers.Kind.ShieldCharge or ForkManeuvers.Kind.ShieldSlam)
        {
            if (BashingShield(c) == null) return "You need a light or heavy shield for that.";
            if (_world.RefusesPvp(c, target)) return BadTarget;
            return kind == ForkManeuvers.Kind.ShieldCharge ? ChargeHindrance(c, target) : null;
        }
        if (main != null && r.Stats(main).Ranged && kind is not (ForkManeuvers.Kind.BullRush or ForkManeuvers.Kind.Overrun or ForkManeuvers.Kind.ChargeBullRush)) return "You need a melee weapon for that.";
        if (kind == ForkManeuvers.Kind.AidAnother) return AidOpponent(c, target) == null && !Friendly(c, target) ? "There is nobody to help here." : null;
        if (_world.RefusesPvp(c, target)) return BadTarget;
        if (kind == ForkManeuvers.Kind.Feint) return FeintPenalty(target) == null ? "The target can't be feinted." : null;
        if (kind == ForkManeuvers.Kind.AwesomeBlow) return AwesomeBlowRefusal(c, target);
        if (kind is ForkManeuvers.Kind.BullRush or ForkManeuvers.Kind.Overrun)
            return target.Size > ManeuverSize(kind == ForkManeuvers.Kind.Overrun ? Steed(c) ?? c : c, kind == ForkManeuvers.Kind.Overrun ? ForkBodyMods.Overrun : ForkBodyMods.BullRush) + 1 ? "The target is too large." : kind == ForkManeuvers.Kind.Overrun && OverranRecently(c) ? "You have already overrun someone this round." : null;
        if (kind is ForkManeuvers.Kind.Charge or ForkManeuvers.Kind.ChargeBullRush)
            return ChargeHindrance(c, target) ?? (kind == ForkManeuvers.Kind.ChargeBullRush && target.Size > ManeuverSize(c, ForkBodyMods.BullRush) + 1 ? "The target is too large." : null);
        if (kind == ForkManeuvers.Kind.Trip)
            return target.Size > ManeuverSize(c, ForkBodyMods.Trip) + 1 ? "The target is too large." : HasKnockdown(target) ? "The target is already down." : null;
        if (kind == ForkManeuvers.Kind.Grapple) return GrappleRefusal(c, target);
        if (kind == ForkManeuvers.Kind.Disarm)
            return DisarmedItem(target) is not { } held ? "The target holds no weapon."
                : !target.Disarmable || held.Plot ? "The target can't be disarmed."
                : OpenWinter.Game.Rules.ForkGear.LockedHand(target) ? "Its gauntlet is locked; the weapon stays in its hand."
                : null;
        var blade = NaturalWeapons.Melee(_world, r, c);   // a claw or a slam sunders too; an unarmed strike does not
        if (NaturalWeapons.IsUnarmedStrike(_world, blade) || r.Stats(blade).Type == 1) return "You need a slashing or bludgeoning weapon to sunder.";
        bool shield = kind == ForkManeuvers.Kind.SunderShield;
        if (SunderedItem(target, shield) is not { } item) return shield ? "The target holds no shield." : "The target holds no weapon.";
        return item.Plot ? "That can't be damaged." : null;
    }

    static bool HasKnockdown(Creature c) => c.Effects.Any(e => e.Type == CombatK.EffectKnockdown);

    /// <summary>Opposed attack roll modifiers: two-handed +4, light -4; the larger +4 per size category; Improved Sunder +4.</summary>
    public int SunderModifier(Creature c, Item? weapon, Creature other, bool improved)
    {
        int m = weapon == null || ForkSunder.IsShield(_world, weapon) ? 0
            : ForkWeapons.GripOf(_world, c, weapon) switch { ForkSunder.Grip.TwoHanded => 4, ForkSunder.Grip.Light => -4, _ => 0 };
        return m + 4 * Math.Max(0, c.Size - other.Size) + (improved ? 4 : 0);
    }

    /// <summary>
    /// Sunder, in place of one melee attack (PHB p.158 "You can use a melee attack..."): the target makes an attack of
    /// opportunity (unless the attacker has Improved Sunder), then opposed attack rolls, then the weapon's damage, never
    /// a critical hit, to the item. Returns whether the roll was won.
    /// </summary>
    public bool Sunder(Creature c, Creature target, bool shield, int penalty = 0, float swing = 1f)
    {
        if (Creature is not { } r || SunderedItem(target, shield) is not { } item) return false;
        var how = TakeScripted();
        bool improved = ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ImprovedSunder) || SoulknifeRules.Sundering(_world, c);
        // Judged before the sunder itself puts the target in combat: one taken unawares makes none.
        bool provokes = how?.NoAoo != true && !improved && Threatens(target, c);
        BeginHostility(c, target);
        if (provokes) AttackOfOpportunity(target, c);
        if (HitPoints.IsDead(c) || !CanAttack(c) || item.IsDestroyed || NaturalWeapons.Melee(_world, r, c) is not { } weapon || NaturalWeapons.IsUnarmedStrike(_world, weapon)) return false;

        var theirWeapon = r.Weapons(target).Main;
        var a = Rules.Context(c, target, weapon, false, Dice);
        a.Penalty = penalty;
        int die = Dice.Roll(20), bonus = Rules.AttackBonus(a) + SunderModifier(c, weapon, target, improved) + (how?.Bonus ?? 0) + OpenWinter.Game.Rules.ForkBonuses.Extra(_world, c, "Sunder") + KeptAtOnce(c), myRoll = die + bonus;
        // The one attacked defends with what is struck at; behind a shield, with the weapon in hand.
        int defence = Rules.AttackBonus(Rules.Context(target, c, shield ? theirWeapon : item, false, Dice))
            + SunderModifier(target, shield ? theirWeapon : item, c, false) + OpenWinter.Game.Rules.ForkBonuses.ToResist(_world, target, OpenWinter.Game.Rules.ForkBonuses.SunderMove) + KeptAtOnce(target);
        int theirRoll = Dice.Roll(20) + defence;
        // Request 736-4: a creature within 30 feet, no enemy of the one struck, spends luck so the sunder is rolled again.
        if (myRoll > theirRoll && c.Area?.Objects.OfType<Creature>().Any(o => o != c && !o.IsDead && !_world.Factions.IsEnemyOf(o, target)
            && _world.Factions.IsEnemyOf(o, c) && System.Numerics.Vector3.Distance(o.Position, c.Position) <= 9.2f
            && OpenWinter.Game.Rules.ForkLuckFeats.Take(_world, o, "sunder")) == true)
        {
            die = Dice.Roll(20);
            myRoll = die + bonus;
        }
        bool won = KeptOnAttacks(c, target, ref die, bonus, defence, ref myRoll, ref theirRoll);
        ShowStrike(a, won, die, myRoll - die, theirRoll, swing);
        if (!won)
        {
            TellBoth(c, target, $"Sunder failed ({myRoll} vs. {theirRoll}).");
            return false;
        }
        // Against the item itself, so bonuses versus the wielder don't count.
        var blow = new AttackContext { World = _world, Attacker = c, Target = item, Dice = Dice, Weapon = weapon };
        int damage = ForkSunder.AgainstObject(Rules.Damage(blow, critical: false));
        if (ForkClassRules.ExoticSunder(_world, c, weapon)) damage += Dice.Roll(6);
        var (dealt, destroyed) = ForkSunder.Damage(_world, item, damage, weapon, c);
        TellBoth(c, target, destroyed ? $"Sunder: destroyed ({myRoll} vs. {theirRoll})."
            : dealt > 0 ? $"Sunder: {dealt} damage ({myRoll} vs. {theirRoll})." : $"Sunder: the hardness stops the blow ({myRoll} vs. {theirRoll}).");
        return true;
    }

    void TellBoth(Creature a, Creature b, string text) { ForkManeuvers.Tell(_world, a, text); ForkManeuvers.Tell(_world, b, text); }

    /// <summary>A round of total defence: no attacks, a dodge bonus, no attacks of opportunity.</summary>
    public int TotalDefense(Creature c)
    {
        SpendRound(c);
        return ForkManeuvers.BeginTotalDefense(_world, c);
    }

    // ------------------------------------------------------------------ aid another

    sealed record Aid(uint Friend, uint Foe, bool Attack, double Since);
    readonly List<Aid> _aids = new();
    bool _watchingAid;

    bool Friendly(Creature a, Creature b) => !_world.Factions.IsEnemyOf(a, b) && !_world.Factions.IsEnemyOf(b, a)
        && (_world.Factions.IsFriendOf(a, b) || _world.Factions.IsFriendOf(b, a));

    /// <summary>In melee: one of them is attacking the other and one threatens the other.</summary>
    bool Engaged(Creature a, Creature b) => (TargetOf(a) == b.Id || TargetOf(b) == a.Id) && (Threatens(a, b) || Threatens(b, a));

    /// <summary>The opponent that helping this target is against: an enemy fighting a friend is it itself; for a friend, the nearest enemy fighting them.</summary>
    public Creature? AidOpponent(Creature c, Creature target)
    {
        if (_world.Factions.IsEnemyOf(c, target)) return AidFriend(c, target) != null ? target : null;
        if (!Friendly(c, target) || c.Area == null) return null;
        return c.Area.Objects.OfType<Creature>()
            .Where(o => o != c && o != target && !o.IsDead && _world.Factions.IsEnemyOf(c, o) && Engaged(o, target))
            .OrderBy(o => Distance2(c, o)).FirstOrDefault();
    }

    /// <summary>The friend helped against this foe: the nearest one in melee with it.</summary>
    public Creature? AidFriend(Creature c, Creature foe) => c.Area?.Objects.OfType<Creature>()
        .Where(o => o != c && o != foe && !o.IsDead && Friendly(c, o) && Engaged(o, foe)).OrderBy(o => Distance2(c, o)).FirstOrDefault();

    /// <summary>
    /// Aid another: an attack roll against AC 10. Used on an enemy, a friend in melee with it gets +2 on the next attack
    /// on it; used on a friend, that friend gets +2 AC against the next attack of the enemy fighting them. Either lasts
    /// until the helper's next turn, a round later. Helpers add up. Returns whether it worked.
    /// </summary>
    public bool AidAnother(Creature c, Creature target)
    {
        if (Creature is not { } r || AidOpponent(c, target) is not { } foe) return false;
        bool attack = foe == target;
        var friend = attack ? AidFriend(c, foe) : target;
        if (friend == null) return false;
        SpendRound(c);
        int roll = Dice.Roll(20), total = roll + Rules.AttackBonus(Rules.Context(c, foe, NaturalWeapons.Melee(_world, r, c), false, Dice));
        bool helped = roll == 20 || roll != 1 && total >= 10;
        TellBoth(c, friend, !helped ? "Aid another failed." : attack ? "Aid another: +2 to hit" : "Aid another: +2 AC");
        if (!helped) return false;
        if (!_watchingAid) { _watchingAid = true; AttackResolved += SpendAid; }
        _aids.RemoveAll(a => _world.Time - a.Since >= RoundSeconds);
        _aids.Add(new Aid(friend.Id, foe.Id, attack, _world.Time));
        return true;
    }

    /// <summary>+2 for each helper, for the next attack only (one already swung but not landed has had it).</summary>
    public int AidBonus(Creature friend, GameObject foe, bool attack)
    {
        if (_aids.Count == 0 || !ForkManeuvers.On(_world, ForkManeuvers.Kind.AidAnother)) return 0;
        GameObject attacker = attack ? friend : foe, target = attack ? foe : friend;
        double swung = TryState(attacker) is { LastAttack: { Pending: true, Landed: false } last } s && last.Context.Target == target
            ? s.LastSwingAt : double.NegativeInfinity;
        return 2 * _aids.Count(a => a.Friend == friend.Id && a.Foe == foe.Id && a.Attack == attack
            && _world.Time - a.Since < RoundSeconds && a.Since > swung);
    }

    // ------------------------------------------------------------------ aid another: skill checks

    /// <summary>How long an offer of help with a skill check stands, and how near the helper must be when the check is made.</summary>
    public const double SkillAidSeconds = 60;
    public const float SkillAidReach = 3.048f;   // 10 feet
    readonly List<(uint Helper, uint Friend, double Since)> _skillAids = new();

    /// <summary>
    /// Aid another on a friend nobody is fighting (PHB p.65 "Aid Another"): the helper stands ready, and makes the same
    /// skill check against DC 10 when the friend next makes one; a success gives the friend +2. (The book has them
    /// roll together; the game has no shared action, so the offer waits for the check.)
    /// </summary>
    public bool AidSkill(Creature c, Creature friend)
    {
        if (c == friend || !Friendly(c, friend) || !ForkManeuvers.On(_world, ForkManeuvers.Kind.AidAnother)) return false;
        _skillAids.RemoveAll(a => a.Helper == c.Id || _world.Time - a.Since >= SkillAidSeconds);
        _skillAids.Add((c.Id, friend.Id, _world.Time));
        TellBoth(c, friend, "Aid another: ready to help with the next skill check.");
        return true;
    }

    /// <summary>
    /// A skill check is being made: every helper standing ready within reach rolls the same skill against DC 10 (one
    /// that can't use the skill can't help), +2 for each that makes it. The offers are used up.
    /// </summary>
    public int SkillAidBonus(Creature c, int skill)
    {
        if (_skillAids.Count == 0 || !ForkManeuvers.On(_world, ForkManeuvers.Kind.AidAnother)) return 0;
        int bonus = 0;
        foreach (var aid in _skillAids.Where(a => a.Friend == c.Id).ToList())
        {
            _skillAids.Remove(aid);
            if (_world.Time - aid.Since >= SkillAidSeconds || _world.Get(aid.Helper) is not Creature helper || helper.IsDestroyed || HitPoints.IsDead(helper)
                || helper.Area == null || helper.Area != c.Area || System.Numerics.Vector3.Distance(helper.Position, c.Position) > SkillAidReach + Radius(helper) + Radius(c)
                || !CreatureRules.HasSkill(_world, helper, skill)) continue;
            int total = Dice.Roll(20) + CreatureRules.SkillRank(_world, helper, skill);
            if (total >= 10) bonus += 2;
            TellBoth(helper, c, total >= 10 ? $"Aid another: +2 to the skill check ({total} vs. DC 10)." : $"Aid another: no help with the skill check ({total} vs. DC 10).");
        }
        return bonus;
    }

    void SpendAid(AttackOutcome o)
    {
        var (att, t) = (o.Context.Attacker.Id, o.Context.Target.Id);
        double swung = o.Pending ? State(o.Context.Attacker).LastSwingAt : _world.Time;
        _aids.RemoveAll(a => a.Since <= swung && (a.Attack ? a.Friend == att && a.Foe == t : a.Friend == t && a.Foe == att));
    }
}
