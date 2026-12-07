using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Actions in combat that everyone has under the tabletop rules and the game lacks (SRD "Sunder", "Total Defense", "Aid
/// Another"), and repairing what was sundered. Trip, disarm, bull rush, overrun, charge, grapple, shield bash and
/// the rest are PRC8's, replaced here under the tabletop rules (<see cref="Replaces"/>). fork_maneuver.2da (Feat, Spell, Kind) says which feats, and which choices of a radial feat (Spell),
/// are which; whatever it doesn't list, and everything under the classic rules, is left to its script.
/// </summary>
public static class ForkManeuvers
{
    public enum Kind { None, SunderWeapon, SunderShield, TotalDefense, AidAnother, RepairItem, ImprovedSunder, FightDefensively, Trip, Disarm, ImprovedTrip, ImprovedDisarm, BullRush, Overrun, Charge, ChargeBullRush, ImprovedBullRush, ImprovedOverrun, ShieldBash, ImprovedShieldBash,
        Grapple, ImprovedGrapple, GrappleDamage, GrappleAttack, GrappleEscape, GrapplePin, GrappleBreakPin, GrappleMove, GrappleUseWeapon, GrappleDraw, GrappleRelease, GrappleAuto, Feint, ImprovedFeint,
        ShieldWard, ShieldCharge, ShieldSlam, AwesomeBlow, EarthsEmbrace, ScorpionsGrasp }

    /// <summary>Module variable: 1 leaves the maneuvers PRC8 has to its own scripts (whatever the rules).</summary>
    public const string PrcVariable = "OW_PRC_MANEUVERS";

    /// <summary>The engine's own versions of the maneuvers PRC8 has are in use.</summary>
    public static bool Replaces(World w) => On(w) && w.Module.Locals.Ints.GetValueOrDefault(PrcVariable) != 1;

    /// <summary>The same for one maneuver, which may be left out by itself.</summary>
    public static bool Replaces(World w, Kind kind) => On(w, kind) && w.Module.Locals.Ints.GetValueOrDefault(PrcVariable) != 1;

    /// <summary>The maneuvers are played and this one isn't left out by itself.</summary>
    public static bool On(World w, Kind kind) => On(w) && (PartOf(kind) is not { } part || w.Pnp(part));

    /// <summary>The single sub-rule a maneuver (or the feat that betters it) goes by.</summary>
    public static PnpRule? PartOf(Kind kind) => kind switch
    {
        Kind.SunderWeapon or Kind.SunderShield or Kind.ImprovedSunder or Kind.RepairItem => PnpRule.Sunder,
        Kind.Trip or Kind.ImprovedTrip => PnpRule.Trip,
        Kind.Disarm or Kind.ImprovedDisarm => PnpRule.Disarm,
        Kind.BullRush or Kind.ImprovedBullRush or Kind.Overrun or Kind.ImprovedOverrun or Kind.AwesomeBlow => PnpRule.BullRushAndOverrun,
        Kind.Charge or Kind.ChargeBullRush or Kind.ShieldCharge => PnpRule.Charge,
        Kind.TotalDefense or Kind.FightDefensively => PnpRule.FightingDefensively,
        Kind.AidAnother => PnpRule.AidAnother,
        Kind.ShieldBash or Kind.ImprovedShieldBash or Kind.ShieldSlam or Kind.ShieldWard => PnpRule.ShieldBash,
        Kind.EarthsEmbrace or Kind.ScorpionsGrasp => PnpRule.Grapple,
        Kind.Feint or Kind.ImprovedFeint => PnpRule.Feint,
        _ => null,
    };

    /// <summary>Whether this maneuver is played: the grapple and its choices go by their own part of the rules (<see cref="PnpRule.Grapple"/>).</summary>
    public static bool Played(World w, Kind kind) =>
        kind is Kind.Grapple or Kind.ImprovedGrapple || GrappleOptionOf(kind) != null ? ForkClassRules.Pnp(w) && w.Pnp(PnpRule.Grapple) : On(w, kind);

    /// <summary>The maneuvers are played: tabletop rules, and their part of them (<see cref="PnpRule.Maneuvers"/>) not left out.</summary>
    public static bool On(World w) => ForkClassRules.Pnp(w) && w.Pnp(PnpRule.Maneuvers);

    public const string TotalDefenseTag = "OW_TOTAL_DEFENSE";
    /// <summary>spells.2da: PRC8's fighting defensively, an effect that lasts until it is turned off.</summary>
    public const int SpellFightingDefensively = 3495;

    /// <summary>What a feat is, or the choice of a radial feat (<paramref name="sub"/>, its spells.2da row).</summary>
    public static Kind KindOf(World w, int feat, int sub = 0)
    {
        var t = w.Resources.TwoDA("fork_maneuver");
        for (int i = 0; i < t.RowCount; i++)
            if ((sub > 0 ? t.GetInt(i, "Spell", -1) == sub : t.GetInt(i, "Feat", -1) == feat) && Enum.TryParse<Kind>(t.Get(i, "Kind"), out var kind)) return kind;
        return Kind.None;
    }

    /// <summary>The row of fork_maneuver.2da a feat (or radial choice) is, or -1.</summary>
    public static int RowOf(World w, int feat, int sub = 0)
    {
        var t = w.Resources.TwoDA("fork_maneuver");
        for (int i = 0; i < t.RowCount; i++)
            if ((sub > 0 ? t.GetInt(i, "Spell", -1) == sub : t.GetInt(i, "Feat", -1) == feat) && Enum.TryParse<Kind>(t.Get(i, "Kind"), out _)) return i;
        return -1;
    }

    /// <summary>The maneuvers PRC8 has too: left to its scripts unless <see cref="Replaces"/>.</summary>
    static bool IsPrc(Kind kind) => kind is Kind.FightDefensively or Kind.Trip or Kind.Disarm or Kind.BullRush or Kind.Overrun or Kind.Charge or Kind.ChargeBullRush or Kind.ShieldBash
        or Kind.Grapple or Kind.ShieldCharge or Kind.ShieldSlam or Kind.AwesomeBlow or Kind.ScorpionsGrasp || GrappleOptionOf(kind) != null;

    /// <summary>Feats that only better a maneuver.</summary>
    static bool IsPassive(Kind kind) => kind is Kind.None or Kind.ImprovedSunder or Kind.ImprovedTrip or Kind.ImprovedDisarm or Kind.ImprovedBullRush or Kind.ImprovedOverrun or Kind.ImprovedShieldBash or Kind.ImprovedGrapple or Kind.ImprovedFeint
        or Kind.ShieldWard or Kind.EarthsEmbrace;

    /// <summary>What a choice of the grapple menus has a grappling creature do.</summary>
    public static GrappleOption? GrappleOptionOf(Kind kind) => kind switch
    {
        Kind.GrappleDamage => GrappleOption.Damage, Kind.GrappleAttack => GrappleOption.Attack, Kind.GrappleEscape => GrappleOption.Escape,
        Kind.GrapplePin => GrappleOption.Pin, Kind.GrappleBreakPin => GrappleOption.BreakPin, Kind.GrappleMove => GrappleOption.Move,
        Kind.GrappleUseWeapon => GrappleOption.UseTheirWeapon, Kind.GrappleDraw => GrappleOption.DrawWeapon,
        Kind.GrappleRelease => GrappleOption.Release, Kind.GrappleAuto => GrappleOption.Auto, _ => null,
    };

    /// <summary>fork_maneuver.2da has a row of this kind.</summary>
    public static bool Lists(World w, Kind kind)
    {
        var t = w.Resources.TwoDA("fork_maneuver");
        string name = kind.ToString();
        for (int i = 0; i < t.RowCount; i++) if (t.Get(i, "Kind") == name) return true;
        return false;
    }

    /// <summary>Creature int OW_HAS_&lt;Kind&gt; (OW_HAS_ImprovedOverrun): it has that betterment without the feat.</summary>
    public const string GrantLocalPrefix = "OW_HAS_";

    /// <summary>Has a feat that fork_maneuver.2da gives this meaning (the Improved ones).</summary>
    public static bool Has(World w, Creature c, Kind kind)
    {
        if (c.Locals.Ints.GetValueOrDefault(GrantLocalPrefix + kind) > 0) return true;   // request 742: a form's Specials
        var t = w.Resources.TwoDA("fork_maneuver");
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Kind") == kind.ToString() && CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) return true;
        return false;
    }

    /// <summary>
    /// A feat of fork_maneuver.2da was used. False leaves it to its script: any other feat, and sundering a weapon under
    /// the classic rules, whose script says there is none.
    /// </summary>
    public static bool Use(World w, Creature c, int feat, uint target, int sub = 0)
    {
        // A feat that fork_breath.2da gives a breath that grows with Hit Dice (request 426).
        if (w.System<CombatSystem>().BreathByFeat(c, feat, sub, target)) return true;
        // A feat that fork_specialatk.2da gives an area attack (a dragon's crush, tail sweep; request 403).
        if (sub == 0 && w.System<CombatSystem>().SpecialAttackByFeat(c, feat, target)) return true;
        var kind = KindOf(w, feat, sub);
        if (IsPassive(kind)) return false;
        bool played = Played(w, kind);
        if (IsPrc(kind) && !(played && w.Module.Locals.Ints.GetValueOrDefault(PrcVariable) != 1)) return false;   // its script
        if (!played)
        {
            if (kind == Kind.SunderWeapon) return false;
            Tell(w, c, On(w) ? "That action is turned off in the PnP sub-rules." : "The classic rules have no such action.");
            return true;
        }
        if (kind == Kind.FightDefensively) { ForkStances.ToggleDefensive(w, c); return true; }
        if (kind == Kind.ShieldBash) { ForkShieldBash.Toggle(w, c); return true; }
        if (kind == Kind.ScorpionsGrasp) { w.System<CombatSystem>().ToggleScorpion(c); return true; }
        if (GrappleOptionOf(kind) is { } option)
        {
            if (!w.System<CombatSystem>().ChooseGrapple(c, option, null, w.Get(target) as Creature)) Tell(w, c, "You aren't grappling.");
            return true;
        }
        // Used on someone it already grapples: hurting them.
        if (kind == Kind.Grapple && w.Get(target) is Creature partner && w.System<CombatSystem>().GrapplingWith(c, partner))
        {
            w.System<CombatSystem>().ChooseGrapple(c, GrappleOption.Damage, null, partner);
            return true;
        }
        if (kind == Kind.RepairItem)
        {
            var item = w.Get(target) as Item ?? ForkSunder.FirstDamaged(w, c);
            Tell(w, c, item == null ? "You have nothing damaged." : item.Possessor != c.Id ? "You aren't holding that." : ForkSunder.Repair(w, c, item));
            return true;
        }
        if (kind != Kind.TotalDefense && w.System<CombatSystem>().ManeuverRefusal(c, kind, w.Get(target) as Creature) is { } why)
        {
            Tell(w, c, why);
            return true;
        }
        // A friend nobody is fighting: help with their next skill check.
        if (kind == Kind.AidAnother && w.Get(target) is Creature friend && w.System<CombatSystem>().AidOpponent(c, friend) == null)
        {
            w.System<CombatSystem>().AidSkill(c, friend);
            return true;
        }
        if (kind is Kind.Trip or Kind.Disarm or Kind.Grapple or Kind.SunderWeapon or Kind.SunderShield) { w.System<CombatSystem>().QueueStrike(c, kind, (Creature)w.Get(target)!); return true; }
        // Shield Slam is a charge when the target can be charged, else a full-round action where it stands.
        bool slamCharges = kind == Kind.ShieldSlam && w.System<CombatSystem>().ChargeHindrance(c, (Creature)w.Get(target)!) == null;
        if (kind is Kind.BullRush or Kind.Overrun or Kind.Charge or Kind.ChargeBullRush or Kind.ShieldCharge || slamCharges)
        {
            var rush = new ForkMoveAction { Maneuver = kind, Target = target };
            if (c.HasPlayer) ActionQueues.EnqueuePlayerTask(w, c, rush);
            else c.Actions.Insert(0, rush);
            return true;
        }
        var action = new ForkManeuverAction { Maneuver = kind, Target = target };
        if (kind == Kind.Feint)
        {
            // Request 545: the row of the feat can ask for a blade in hand (NeedBlade 1, fork_blade), once a round (PerRound 1), and a feat that makes the Bluff take 10 (Take10Feat).
            int row = RowOf(w, feat, sub);
            if (row >= 0 && w.System<CombatSystem>().FeintRowRefusal(c, feat, row) is { } no) { Tell(w, c, no); return true; }
            if (row >= 0) action.Take10 = w.Resources.TwoDA("fork_maneuver").GetInt(row, "Take10Feat", -1) is var t10 and >= 0 && CreatureRules.HasFeat(w, c, t10, ignoreUses: true) ? true : null;
            action.Feat = feat;
        }
        if (kind == Kind.Feint) action.Cost = w.System<CombatSystem>().FeintCost(c);
        if (kind == Kind.ShieldSlam) action.Cost = TurnEconomy.FullRound;
        if (c.HasPlayer) ActionQueues.EnqueuePlayerTask(w, c, action);
        else c.Actions.Insert(0, action);
        return true;
    }

    public static void Tell(World w, Creature c, string text) { if (c.HasPlayer) w.Output?.SendMessage(c, text); }

    // ------------------------------------------------------------------ total defence

    /// <summary>+4; +6 with 5 ranks in Tumble, +10 with 25, and 2 more per 10 ranks beyond.</summary>
    public static int TotalDefenseBonus(int tumbleRanks) => tumbleRanks < 5 ? 4 : tumbleRanks < 25 ? 6 : 10 + 2 * ((tumbleRanks - 25) / 10);

    public static bool InTotalDefense(Creature c) => c.Effects.Any(e => e.Tag == TotalDefenseTag);

    /// <summary>By the stance, or by PRC8's own effect where that is still used.</summary>
    public static bool FightingDefensively(World w, Creature c) =>
        ForkStances.DefensiveActive(w, c) || c.Effects.Any(e => e.SpellId == SpellFightingDefensively);

    /// <summary>Fighting defensively or in total defence, for class features that ask (tabletop rules).</summary>
    public static bool Defending(World w, Creature c) => On(w, Kind.TotalDefense) && (InTotalDefense(c) || FightingDefensively(w, c));

    /// <summary>
    /// A round of total defence: a dodge bonus for six seconds. It can't be combined with fighting defensively or with
    /// Expertise, so those are turned off first.
    /// </summary>
    public static int BeginTotalDefense(World w, Creature c)
    {
        var effects = w.System<EffectSystem>();
        effects.RemoveWhere(c, e => e.SpellId == SpellFightingDefensively || e.Tag == TotalDefenseTag);
        foreach (int mode in new[] { CombatK.ModeExpertise, CombatK.ModeImprovedExpertise })
            if (c.ActionModes.Contains(mode)) Requests.AbilityRequests.SetMode(w, c, mode, false);
        RulesToggles.SetExpertiseStep(c, 0);
        int bonus = TotalDefenseBonus(CreatureRules.SkillRank(w, c, SkillIds.Tumble, baseOnly: true)) + ForkStances.ClassBonus(w, c);
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = NwRules.EffectAcIncrease, SubType = k.Extraordinary, Creator = c.Id, Tag = TotalDefenseTag };
        e.Ints[0] = bonus;
        e.Ints[1] = NwRules.AcDodge;
        e.Ints[2] = NwRules.AcVsDamageTypeAll;
        effects.Apply(e, k.Temporary, c, CombatSystem.RoundSeconds);
        return bonus;
    }

    // ------------------------------------------------------------------ aid another

    /// <summary>What helpers gave this attack's attacker (+2 each, against that opponent), and fighting defensively.</summary>
    public static int AttackModifier(World w, AttackContext a) => ForkStances.AttackModifier(w, a.Attacker) + w.System<CombatSystem>().AidBonus(a.Attacker, a.Target, attack: true);

    /// <summary>What helpers gave this attack's target (+2 AC each, against that opponent), and fighting defensively.</summary>
    public static int ArmorModifier(World w, AttackContext a) => a.Target is Creature t
        ? ForkStances.ArmorModifier(w, a) + w.System<CombatSystem>().AidBonus(t, a.Attacker, attack: false) + w.System<CombatSystem>().GrappleArmor(t, a.Attacker) : 0;   // with Earth's Embrace's
}

/// <summary>
/// A maneuver as a standard action (total defence, aid another): walks up, waits out an attack round already begun,
/// carries it out and takes up the rest of the round. Total defence goes on round after round until the fight is over
/// or another order comes. (A sunder takes the place of one attack: <see cref="CombatSystem.QueueStrike"/>.)
/// </summary>
public sealed class ForkManeuverAction : GameAction
{
    public required ForkManeuvers.Kind Maneuver;
    public uint Target = GameObject.InvalidId;
    MoveAction? _move;
    bool _started;

    public override int ActionType => Maneuver == ForkManeuvers.Kind.TotalDefense ? 36 : 3; // ACTION_WAIT, ACTION_ATTACKOBJECT
    /// <summary>What it costs (TurnEconomy): a feint's cost depends on the feinter (<see cref="CombatSystem.FeintCost"/>).</summary>
    public int Cost = TurnEconomy.Standard;
    public override int TurnCost => Cost;
    /// <summary>Request 545: the feat the feint was made with (0 = none), and whether its feat makes the Bluff take 10.</summary>
    public int Feat;
    public bool? Take10;

    public override ActionStatus Step(World world, GameObject owner, float dt)
    {
        if (owner is not Creature c || !ForkManeuvers.On(world, Maneuver) || !CombatSystem.CanAttack(c)) return ActionStatus.Failed;
        var combat = world.System<CombatSystem>();
        if (Maneuver == ForkManeuvers.Kind.TotalDefense)
        {
            if (combat.ManeuverBusy(c)) return ActionStatus.InProgress;
            if (_started && !c.InCombat) return ActionStatus.Done;
            _started = true;
            if (c.HasPlayer) TurnEconomy.Note(world, c, TurnEconomy.Standard);
            combat.TotalDefense(c);
            return c.InCombat ? ActionStatus.InProgress : ActionStatus.Done;
        }
        var target = world.Get(Target) as Creature;
        if (combat.ManeuverRefusal(c, Maneuver, target) is { } why) { ForkManeuvers.Tell(world, c, why); return ActionStatus.Failed; }
        var foe = Maneuver == ForkManeuvers.Kind.AidAnother ? combat.AidOpponent(c, target!) : target;
        if (foe == null) return ActionStatus.Failed;
        if (!combat.ManeuverReaches(c, foe))
        {
            if (Maneuver is ForkManeuvers.Kind.Charge or ForkManeuvers.Kind.ChargeBullRush or ForkManeuvers.Kind.ShieldCharge) combat.StrikeCharger(c, foe);   // request 522: others who set a weapon against it
            if (c.IsDead || HitPoints.IsDead(c)) return ActionStatus.Failed;
            _move ??= new MoveAction { TargetObject = foe.Id, TargetOrigin = true, Range = combat.MeleeDistance(c, foe), Run = true };
            var status = _move.Step(world, c, dt);
            if (status == ActionStatus.InProgress) return status;
            _move = null;
            if (!combat.ManeuverReaches(c, foe)) return ActionStatus.Failed;
        }
        if (_move != null) { _move.Cancel(world, c); _move = null; Movement.Stop(c); }
        if (combat.ManeuverBusy(c)) return ActionStatus.InProgress;
        if (Maneuver == ForkManeuvers.Kind.Feint) { combat.NoteFeintRow(c, Feat); combat.Feint(c, target!, Take10); }
        else if (Maneuver == ForkManeuvers.Kind.AwesomeBlow) combat.AwesomeBlow(c, target!);
        else if (Maneuver == ForkManeuvers.Kind.ShieldSlam) combat.ShieldChargeAttack(c, target!, slam: true, charging: false);
        else if (Maneuver != ForkManeuvers.Kind.AidAnother) return ActionStatus.Failed;
        else combat.AidAnother(c, target!);
        // A player's character goes on fighting afterwards; anyone else's attack is still queued behind this.
        if (c is { HasPlayer: true, IsDead: false } && c.Actions.Count == 1 && !foe.IsDead) c.Actions.Add(new AttackAction { Target = foe.Id });
        return ActionStatus.Done;
    }

    public override void Cancel(World world, GameObject owner)
    {
        _move?.Cancel(world, owner);
        _move = null;
        // Breaking off total defence gives up its bonus; the round stays spent.
        if (Maneuver == ForkManeuvers.Kind.TotalDefense && owner is Creature c)
            world.System<EffectSystem>().RemoveWhere(c, e => e.Tag == ForkManeuvers.TotalDefenseTag);
    }
}
