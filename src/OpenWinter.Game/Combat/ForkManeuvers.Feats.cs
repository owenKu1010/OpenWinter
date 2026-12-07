using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The feats that better the maneuvers (tabletop rules), PRC8's feats with the engine's own rules (fork_maneuver.2da names
/// them): Shield Ward (PH2 p.82), Shield Charge and Shield Slam (CW p.105), Awesome Blow (MM p.303), Earth's Embrace (CW
/// p.97), Scorpion's Grasp (Sandstorm; PRC8 has the feat too). Sidestep Charge is <see cref="ForkPsiClassRules.SidestepBonus"/>.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Creature local int: Scorpion's Grasp is on (its feat's button turns it on and off).</summary>
    public const string ScorpionLocal = "OW_SCORPION_GRASP";

    // ------------------------------------------------------------------ Shield Ward

    /// <summary>
    /// Shield Ward: the shield's bonus to AC (base and enhancement; nothing while it is lowered after a bash) counts toward
    /// touch AC and toward the checks that resist a bull rush, disarm, grapple, overrun or trip. 0 without the feat.
    /// </summary>
    public int ShieldWard(Creature c)
    {
        if (!ForkManeuvers.On(_world) || !ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ShieldWard)
            || c.Equipment.GetValueOrDefault(EquipSlot.LeftHand) is not { } shield || !ForkSunder.IsShield(_world, shield)) return 0;
        var p = CreatureRules.ArmorClass(_world, c);
        return Math.Max(0, p.Shield + p.ShieldEnchant);
    }

    // ------------------------------------------------------------------ Shield Charge, Shield Slam

    /// <summary>The shield it can bash with, in its off hand, or null.</summary>
    public Item? BashingShield(Creature c) =>
        c.Equipment.GetValueOrDefault(EquipSlot.LeftHand) is { } shield && ForkShieldBash.Row(_world, shield.BaseItem) >= 0 ? shield : null;

    /// <summary>The save against Shield Slam: 10 + half the slammer's character level + its Strength modifier.</summary>
    public int ShieldSlamDc(Creature c) => 10 + c.TotalLevel / 2 + CreatureRules.AbilityModifier(_world, c, NwRules.AbilityStr);

    /// <summary>Can't be dazed by a blow: constructs, oozes, undead, the incorporeal, and those immune to critical hits.</summary>
    public bool SlamImmune(Creature t, Creature by) => t.Race is CombatK.RaceConstruct or CombatK.RaceOoze or CombatK.RaceUndead
        || ForkIncorporeal.Is(_world, t) || CreatureRules.IsImmune(_world, t, NwRules.ImmunityCriticalHit, by);

    /// <summary>
    /// The one attack of a charge made with the shield (a shield bash: the off hand, not two weapons): +2, and the round is
    /// spent. Shield Charge: on a hit, a free trip, with no touch, nothing provoked and no trip back. Shield Slam
    /// (<paramref name="slam"/>, the charge or a full-round action): on a hit, a Fortitude save
    /// (<see cref="ShieldSlamDc"/>) or dazed for a round; with Shield Charge too, the trip as well when charging.
    /// Returns whether the shield hit.
    /// </summary>
    public bool ShieldChargeAttack(Creature c, Creature target, bool slam, bool charging = true)
    {
        if (Creature is not { } r || BashingShield(c) is not { } shield) return false;
        var charge = charging ? ChargeOf(c, target) : new ForkBodyMods.Charge();
        SpendRound(c);
        BeginHostility(c, target);
        if (charging && !MeetCharge(c, target)) return false;
        var a = Rules.Context(c, target, shield, true, Dice);
        a.Modifier += (charging ? 2 + charge.Attack - ForkPsiClassRules.SidestepBonus(_world, a) : 0) - r.TwoWeaponModifier(a);
        if (charging) (a.ExtraDice, a.ExtraFlat) = (charge.Dice, charge.Flat);
        var o = Resolve(a, 1f);
        if (!o.Hit)
        {
            if (charging) SidestepOpening(c, target, a);
            return false;
        }
        if (HitPoints.IsDead(target)) return true;
        if (slam)
        {
            if (SlamImmune(target, c)) TellBoth(c, target, "Shield Slam: the target can't be dazed.");
            else if (SavingThrow(target, NwRules.SaveFort, ShieldSlamDc(c), NwRules.SaveTypeAll, c) == 0)
            {
                ApplyEffect(MakeEffect("DAZED", c), target, RoundSeconds);
                TellBoth(c, target, "Shield Slam: dazed.");
            }
            else TellBoth(c, target, "Shield Slam: the target shakes it off.");
        }
        if (charging && (!slam || ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ShieldCharge)) && !HitPoints.IsDead(target)
            && target.Size <= ManeuverSize(c, ForkBodyMods.Trip) + 1 && !HasKnockdown(target))
        {
            _scripted = new ScriptedManeuver { NoAoo = true, NoTouch = true, NoCounter = true };
            Trip(c, target);
            _scripted = null;
        }
        return true;
    }

    /// <summary>A charge that misses one who sidesteps it (and isn't caught flat-footed) lays the charger open.</summary>
    void SidestepOpening(Creature c, Creature target, AttackContext a)
    {
        if (!target.IsDead && !c.IsDead && !a.TargetDeniedDex && !a.FlatFooted
            && CreatureRules.HasFeat(_world, target, ForkPsiClassRules.FeatSidestepCharge, ignoreUses: true) && Threatens(target, c))
            AttackOfOpportunity(target, c);
    }

    // ------------------------------------------------------------------ Awesome Blow

    /// <summary>
    /// Awesome Blow, a standard action: a melee attack at -4. One that hits a smaller corporeal creature knocks it 10 feet
    /// straight away and down, unless it makes a Reflex save against the damage dealt. Stopped short by something in the
    /// way, it takes 1d6 more and stops there. Returns whether it was knocked away.
    /// </summary>
    public bool AwesomeBlow(Creature c, Creature target)
    {
        if (Creature is not { } r) return false;
        SpendRound(c);
        BeginHostility(c, target);
        var a = Rules.Context(c, target, NaturalWeapons.Melee(_world, r, c), false, Dice);
        a.Modifier -= 4;
        var o = Resolve(a, 1f);
        if (!o.Hit || o.Dealt <= 0 || HitPoints.IsDead(target)) return false;
        if (SavingThrow(target, NwRules.SaveReflex, o.Dealt, NwRules.SaveTypeAll, c) != 0)
        {
            TellBoth(c, target, $"Awesome Blow: the target holds its ground (DC {o.Dealt}).");
            return false;
        }
        if (!MayBeMoved(target, c)) return false;
        var way = Heading(c, target);
        int moved = 0;
        while (moved < 2 && Movement.StepTo(_world, target, way * Square)) moved++;
        bool over = moved < 2 && OverTheEdge(target, way * Square);
        if (over) moved = 2;
        if (moved < 2)
        {
            int crash = OpenWinter.Game.Rules.ForkGravity.FallHurt(target, Dice.Roll(6));
            if (crash > 0) HitPoints.Damage(_world, target, c.Id, new Dictionary<int, int> { [CombatK.DamageBludgeoning] = crash }, 0, combat: true);
        }
        if (!HitPoints.IsDead(target) && CanFall(target, c)) KnockProne(c, target);
        TellBoth(c, target, over ? "Awesome Blow: knocked over the edge." : moved < 2 ? $"Awesome Blow: knocked {moved * 5} feet into something in the way." : "Awesome Blow: knocked 10 feet away.");
        return true;
    }

    /// <summary>Why Awesome Blow can't be used on this target, or null: only a smaller, corporeal creature.</summary>
    string? AwesomeBlowRefusal(Creature c, Creature target) =>
        target.Size >= c.Size ? "The target must be smaller than you." : ForkIncorporeal.Is(_world, target) ? "You can't do that to this target." : null;

    // ------------------------------------------------------------------ Earth's Embrace

    /// <summary>Earth's Embrace: holding a pin a round longer crushes, 1d12 (not those immune to critical hits).</summary>
    void EarthsEmbrace(Creature c, Creature foe)
    {
        if (!ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.EarthsEmbrace) || CreatureRules.IsImmune(_world, foe, NwRules.ImmunityCriticalHit, c)) return;
        int dealt = HitPoints.Damage(_world, foe, c.Id, new Dictionary<int, int> { [DamageBludgeoning] = Dice.Roll(12) }, 0, combat: true);
        TellBoth(c, foe, $"Earth's Embrace: {dealt} damage.");
    }

    /// <summary>Earth's Embrace holds its user still too: +4 to everyone's attacks on it but the one it pins.</summary>
    int EmbraceArmor(Creature c, GameObject attacker) =>
        Pinning(c) is { } held && held != attacker && ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.EarthsEmbrace) ? -4 : 0;

    // ------------------------------------------------------------------ Scorpion's Grasp

    /// <summary>Turns Scorpion's Grasp on or off: while on, a blow of a bare hand or a light or one-handed weapon that hurts grabs (its fork_grab row).</summary>
    public bool ToggleScorpion(Creature c)
    {
        bool on = c.Locals.Ints.GetValueOrDefault(ScorpionLocal) == 0;
        if (on) c.Locals.Ints[ScorpionLocal] = 1;
        else c.Locals.Ints.Remove(ScorpionLocal);
        c.Locals.Touch(ScorpionLocal);
        _world.MarkChanged(c);
        ForkManeuvers.Tell(_world, c, on ? "Scorpion's Grasp: on" : "Scorpion's Grasp: off");
        return on;
    }

    /// <summary>Scorpion's Grasp: a light weapon strikes the one it grapples without the -4.</summary>
    bool GraspsLight(Creature c, Item? weapon) => weapon != null && !NaturalWeapons.Is(weapon)
        && ForkWeapons.GripOf(_world, c, weapon) == ForkSunder.Grip.Light && ForkManeuvers.Has(_world, c, ForkManeuvers.Kind.ScorpionsGrasp);
}
