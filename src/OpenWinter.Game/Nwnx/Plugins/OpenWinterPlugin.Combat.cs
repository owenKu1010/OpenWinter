using System.Numerics;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Combat states for scripts: buried under snow or rubble (request 125), carried along (84), wrapped in a shell (118), special grapple actions (88), suppressed items (116), Manyshot and Spring Attack (17), throwing a melee weapon (165).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Bury (push the creature, the kind, the pounds over it; pops 1 buried, 0 it can't be).</summary>
    [NwnxFunc("OpenWinter", "Bury")]
    static void Bury(NwnxCall n)
    {
        int pounds = n.PopInt(), kind = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && Combat.ForkBury.Bury(n.World, c, kind, pounds) ? 1 : 0);
    }

    /// <summary>DigOut (push the digger, the buried creature, 1 with tools; pops the pounds still over it, 0 free, -1 can't dig).</summary>
    [NwnxFunc("OpenWinter", "DigOut")]
    static void DigOut(NwnxCall n)
    {
        bool tools = n.PopInt() != 0;
        var buried = n.PopObject<Creature>();
        var digger = n.PopObject<Creature>();
        n.Push(digger != null && buried != null ? Combat.ForkBury.Dig(n.World, digger, buried, tools) : -1);
    }

    /// <summary>Carry (push the carrier, the carried creature, the seconds, 0 = until let go; pops 1 done, 0 it can't).</summary>
    [NwnxFunc("OpenWinter", "Carry")]
    static void Carry(NwnxCall n)
    {
        float seconds = n.PopFloat();
        var carried = n.PopObject<Creature>();
        var carrier = n.PopObject<Creature>();
        n.Push(carrier != null && carried != null && n.World.System<Combat.ForkCarrySystem>().Carry(carrier, carried, seconds) ? 1 : 0);
    }

    /// <summary>CarryDrop (push the carried creature; pops 1 set down, 0 nobody carried it).</summary>
    [NwnxFunc("OpenWinter", "CarryDrop")]
    static void CarryDrop(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c && n.World.System<Combat.ForkCarrySystem>().Drop(c) ? 1 : 0);

    /// <summary>Mount (push the rider, the mount; pops 1 mounted, 0 classic rules, -1 can't, -2 too small, -3 too far, -4 not here, -5 a script refused).</summary>
    [NwnxFunc("OpenWinter", "Mount")]
    static void Mount(NwnxCall n)
    {
        var mount = n.PopObject<Creature>();
        var rider = n.PopObject<Creature>();
        n.Push(rider != null && mount != null ? n.World.System<Combat.ForkMountSystem>().Mount(rider, mount) : -1);
    }

    /// <summary>Dismount (push the rider; pops 1 got off, 0 wasn't riding).</summary>
    [NwnxFunc("OpenWinter", "Dismount")]
    static void Dismount(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c && n.World.System<Combat.ForkMountSystem>().Dismount(c) ? 1 : 0);

    /// <summary>MountOf (push the rider; pops the creature it rides, or OBJECT_INVALID).</summary>
    [NwnxFunc("OpenWinter", "MountOf")]
    static void MountOf(NwnxCall n) =>
        n.PushObject(n.PopObject<Creature>() is { } c && n.World.System<Combat.ForkMountSystem>().MountOf(c) is { } m ? m.Id : GameObject.InvalidId);

    /// <summary>RiderOf (push the mount; pops the creature riding it, or OBJECT_INVALID).</summary>
    [NwnxFunc("OpenWinter", "RiderOf")]
    static void RiderOf(NwnxCall n) =>
        n.PushObject(n.PopObject<Creature>() is { } c && n.World.System<Combat.ForkMountSystem>().RiderOf(c) is { } r ? r.Id : GameObject.InvalidId);

    /// <summary>NegativeLevel (push the target, the levels, the Fortitude DC, the creator; pops how many were given).</summary>
    [NwnxFunc("OpenWinter", "NegativeLevel")]
    static void NegativeLevel(NwnxCall n)
    {
        var creator = n.PopObject<GameObject>();
        int dc = n.PopInt(), levels = n.PopInt();
        var target = n.PopObject<GameObject>();
        n.Push(target != null ? n.World.System<Combat.ForkNegativeLevelSystem>().Give(target, levels, dc, creator) : 0);
    }

    /// <summary>Swallow (push the swallower, the victim; pops 1 swallowed, 0 it can't): Swallow Whole with no check.</summary>
    [NwnxFunc("OpenWinter", "Swallow")]
    static void Swallow(NwnxCall n)
    {
        var victim = n.PopObject<Creature>();
        var by = n.PopObject<Creature>();
        n.Push(by != null && victim != null && n.World.System<Combat.CombatSystem>().Swallow(by, victim) ? 1 : 0);
    }

    /// <summary>SwallowExpel (push the victim; pops 1 let out, 0 it wasn't inside anyone).</summary>
    [NwnxFunc("OpenWinter", "SwallowExpel")]
    static void SwallowExpel(NwnxCall n)
    {
        var combat = n.World.System<Combat.CombatSystem>();
        if (n.PopObject<Creature>() is { } v && combat.SwallowedBy(v) != null) { combat.Expel(v); n.Push(1); }
        else n.Push(0);
    }

    /// <summary>SetAgainstCharge (push the creature; pops 1 set, 0 classic rules, -1 no weapon that can be set, -2 can't act): a standard action.</summary>
    [NwnxFunc("OpenWinter", "BraceAgainstCharge")]
    static void BraceAgainstCharge(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<Combat.CombatSystem>().SetAgainstCharge(c) : -2);

    /// <summary>BodyMadeOf (push the creature, the materials split by ';'; pops 1 when its body is made of one of them, else 0): its OW_BODY_MATERIAL.</summary>
    [NwnxFunc("OpenWinter", "BodyMadeOf")]
    static void BodyMadeOf(NwnxCall n)
    {
        string materials = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && Combat.CombatSystem.BodyMadeOf(c, materials) ? 1 : 0);
    }

    /// <summary>BladeOut (push the creature, the gear's label; pops 1 got out, 0 not in use, -1 no such blade, -2 not carried, -3 one is out already): a hidden blade, a move action.</summary>
    [NwnxFunc("OpenWinter", "BladeOut")]
    static void BladeOut(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? Combat.ForkHiddenBlade.Draw(n.World, c, label) : 0);
    }

    /// <summary>BladeAway (push the creature; pops 1 put away, -4 none was out): a move action.</summary>
    [NwnxFunc("OpenWinter", "BladeAway")]
    static void BladeAway(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c ? Combat.ForkHiddenBlade.Away(n.World, c) : 0);

    /// <summary>Extract (push the holder, the held; pops 0 not possible, 1 a tentacle more, 2 check lost, 3 brain drawn, 4 no effect, 5 stopped): one attempt of a mind flayer's tentacles.</summary>
    [NwnxFunc("OpenWinter", "Extract")]
    static void Extract(NwnxCall n)
    {
        var held = n.PopObject<Creature>();
        var by = n.PopObject<Creature>();
        n.Push(by != null && held != null ? n.World.System<Combat.CombatSystem>().Extract(by, held) : 0);
    }

    /// <summary>ExtractCount (push the holder; pops how many tentacles it has attached to what it holds).</summary>
    [NwnxFunc("OpenWinter", "ExtractCount")]
    static void ExtractCount(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<Combat.CombatSystem>().ExtractCount(c) : 0);

    /// <summary>Fling (push the holder, the held, the target to throw it toward or OBJECT_INVALID; pops 1 done, 0 old grapple, -1 not holding it so, -2 stopped).</summary>
    [NwnxFunc("OpenWinter", "Fling")]
    static void Fling(NwnxCall n)
    {
        var toward = n.PopObject<GameObject>();
        var held = n.PopObject<Creature>();
        var by = n.PopObject<Creature>();
        n.Push(by != null && held != null ? n.World.System<Combat.CombatSystem>().Fling(by, held, toward?.Position) : -1);
    }

    /// <summary>Encase (push the creature, the hardness, the shell's hit points, the seconds, 0 = until broken; pops 1 done, 0 it can't).</summary>
    [NwnxFunc("OpenWinter", "Encase")]
    static void Encase(NwnxCall n)
    {
        float seconds = n.PopFloat();
        int hp = n.PopInt(), hardness = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && Combat.ForkEncase.Encase(n.World, c, hardness, hp, seconds) ? 1 : 0);
    }

    /// <summary>EncaseFlags (push the creature, the flags: 1 into the Ethereal Plane, 2 opaque; pops 1 set, 0 it has no shell). 接口 307.</summary>
    [NwnxFunc("OpenWinter", "EncaseFlags")]
    static void EncaseFlags(NwnxCall n)
    {
        int flags = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && Combat.ForkEncase.SetFlags(c, flags) ? 1 : 0);
    }

    /// <summary>EncaseBreak (push the creature; pops 1 its shell broke open, 0 it had none).</summary>
    [NwnxFunc("OpenWinter", "EncaseBreak")]
    static void EncaseBreak(NwnxCall n)
    {
        if (n.PopObject<Creature>() is not { } c || !Combat.ForkEncase.Encased(c)) { n.Push(0); return; }
        Combat.ForkEncase.Free(n.World, c);
        n.Push(1);
    }

    /// <summary>GrappleAction (push the holder, the fork_grappleaction label; pops 1 done, 2 stopped, 0 old grapple, negative can't).</summary>
    [NwnxFunc("OpenWinter", "GrappleAction")]
    static void GrappleAction(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<CombatSystem>().GrappleAction(c, label) : CombatSystem.GrappleActionNotGrappling);
    }

    /// <summary>SpecialAttack (push the user, the fork_specialatk label, the object a sweep opens towards or OBJECT_INVALID; pops the number of creatures affected, or negative: -1 no such row, -2 not for this creature, -3 too small, -4 classic rules, -5 can't act). 接口 403.</summary>
    [NwnxFunc("OpenWinter", "SpecialAttack")]
    static void SpecialAttack(NwnxCall n)
    {
        var toward = n.PopObject<GameObject>();
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<CombatSystem>().SpecialAttack(c, label, toward) : CombatSystem.SpecialAttackCannot);
    }

    /// <summary>Breath (push the user, the fork_breath label, the object the breath goes towards or OBJECT_INVALID, a DAMAGE_TYPE bit or 0; pops how many creatures were in it, or negative: -1 no such row, -2 not for this creature, -3 classic rules, -4 can't act, -5 cooling down, -6 grappled, -7 type not listed, -8 too few Hit Dice). 接口 426.</summary>
    [NwnxFunc("OpenWinter", "Breath")]
    static void Breath(NwnxCall n)
    {
        int type = n.PopInt();
        var toward = n.PopObject<GameObject>();
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<CombatSystem>().Breath(c, label, toward, type) : CombatSystem.BreathCannot);
    }

    /// <summary>AbsorbBody (push the golem, the body, the fork_absorb Part, 1 to take the ability the part gives instead of the one it has, the skills it gives up first (skills.2da rows or LABELs, commas; empty: the highest); pops 1 done, -1 no row for the part, -2 not a body it can take, -3 classic rules, -4 it can't act, -5 not an absorbing creature (OW_ABSORB_FLESH 1)). 接口 469 第 3 项, PnP.</summary>
    [NwnxFunc("OpenWinter", "AbsorbBody")]
    static void AbsorbBody(NwnxCall n)
    {
        string lose = n.PopString();
        bool takeNew = n.PopInt() != 0;
        string part = n.PopString();
        var body = n.PopObject<Creature>();
        n.Push(n.PopObject<Creature>() is { } golem ? Rules.ForkAbsorb.Absorb(n.World, golem, body, part, takeNew, lose) : Rules.ForkAbsorb.Cannot);
    }

    /// <summary>GrappleBreath (push the creature, the Concentration DC or 0 for 20; pops 1 it may breathe or use a spell-like or supernatural ability, 0 it may not). 接口 403.</summary>
    [NwnxFunc("OpenWinter", "GrappleBreath")]
    static void GrappleBreath(NwnxCall n)
    {
        int dc = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<CombatSystem>().GrappleBreath(c, dc) : 0);
    }

    /// <summary>SuppressItem (push the item, the seconds, 0 = lift it; pops 1 done, 0 no such item).</summary>
    [NwnxFunc("OpenWinter", "SuppressItem")]
    static void SuppressItem(NwnxCall n)
    {
        float seconds = n.PopFloat();
        if (n.PopObject<Item>() is not { } item) { n.Push(0); return; }
        n.World.System<Inventory.ForkItemSuppression>().Suppress(item, seconds);
        n.Push(1);
    }

    /// <summary>Volley (push the shooter, up to four targets, the arrows, 1 separate rolls; pops the arrows that hit, or 0 classic, negative can't).</summary>
    [NwnxFunc("OpenWinter", "Volley")]
    static void Volley(NwnxCall n)
    {
        bool separate = n.PopInt() != 0;
        int arrows = n.PopInt();
        var targets = new List<GameObject>();
        for (int i = 0; i < 4; i++) if (n.PopObject<GameObject>() is { } t) targets.Insert(0, t);
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<CombatSystem>().Volley(c, targets, arrows, separate) : CombatSystem.VolleyNoTarget);
    }

    /// <summary>MoveAttack (push the attacker, the target, the location to go to first, the location to go to after, either with an invalid area to skip it; pops 1 queued, 0 classic, -1 no target, -2 can't attack).</summary>
    [NwnxFunc("OpenWinter", "MoveAttack")]
    static void MoveAttack(NwnxCall n)
    {
        var after = n.PopLocation();
        var before = n.PopLocation();
        var target = n.PopObject<Creature>();
        Vector3? Point(Location l) => l.Area == GameObject.InvalidId || n.World.Get(l.Area) == null ? null : l.Position;
        n.Push(n.PopObject<Creature>() is { } c
            ? n.World.System<CombatSystem>().MoveAttack(c, target, Point(before), Point(after))
            : CombatSystem.MoveAttackNoTarget);
    }

    /// <summary>FreeAttack (push the attacker, the target; pops 1 hit, 0 missed, -1 could not be made: classic rules, out of reach or dead). Request 451.</summary>
    [NwnxFunc("OpenWinter", "FreeAttack")]
    static void FreeAttack(NwnxCall n)
    {
        var target = n.PopObject<Creature>();
        var c = n.PopObject<Creature>();
        n.Push(c == null || target == null ? -1 : n.World.System<CombatSystem>().FreeMeleeAttack(c, target) is { } o ? (o.Hit ? 1 : 0) : -1);
    }

    /// <summary>GrappleCheck (push the first creature, the second, the first one's extra bonus; pops 1 the first wins, 0 the second wins, -1 classic rules or no creature). Request 456 item 31.</summary>
    [NwnxFunc("OpenWinter", "GrappleCheck")]
    static void GrappleCheck(NwnxCall n)
    {
        int bonus = n.PopInt();
        var b = n.PopObject<Creature>();
        var a = n.PopObject<Creature>();
        n.Push(a == null || b == null ? -1 : n.World.System<CombatSystem>().GrappleCheck(a, b, bonus));
    }

    /// <summary>InWater (push the creature; pops 1 swimming or standing in water, 0 not, -1 no creature). Request 456 item 21.</summary>
    [NwnxFunc("OpenWinter", "InWater")]
    static void InWater(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? (SavantForm.InWater(n.World, c) ? 1 : 0) : -1);

    /// <summary>PowerResistance (push the creature; pops its power resistance, 0 none or the classic rules, -1 no creature). Request 467.</summary>
    [NwnxFunc("OpenWinter", "PowerResistance")]
    static void PowerResistance(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkPowerResistance.Value(n.World, c) : -1);

    /// <summary>FlybyAttack (push the attacker, the target, the location to go to first, the location to go to after, either with an invalid area to skip it; pops 1 queued, 0 classic, -1 no target, -2 can't attack, -3 not flying, -4 no Flyby Attack). Request 427.</summary>
    [NwnxFunc("OpenWinter", "FlybyAttack")]
    static void FlybyAttack(NwnxCall n)
    {
        var after = n.PopLocation();
        var before = n.PopLocation();
        var target = n.PopObject<Creature>();
        Vector3? Point(Location l) => l.Area == GameObject.InvalidId || n.World.Get(l.Area) == null ? null : l.Position;
        n.Push(n.PopObject<Creature>() is { } c
            ? n.World.System<CombatSystem>().FlybyAttack(c, target, Point(before), Point(after))
            : CombatSystem.MoveAttackNoTarget);
    }

    /// <summary>CanTouch (push the attacker, the defender; pops 0 when Protection from Evil or a magic circle/Hallow keeps the attacker's natural weapons and hands off the defender, else 1). Request 432.</summary>
    [NwnxFunc("OpenWinter", "CanTouch")]
    static void CanTouch(NwnxCall n)
    {
        var defender = n.PopObject<Creature>();
        var attacker = n.PopObject<Creature>();
        n.Push(attacker != null && defender != null && n.World.System<CombatSystem>().ContactBarred(attacker, defender) ? 0 : 1);
    }

    /// <summary>CreateSimulacrum (push the original, the location, the master, the caster level; pops the copy or an invalid object): request 708.</summary>
    [NwnxFunc("OpenWinter", "CreateSimulacrum")]
    static void CreateSimulacrum(NwnxCall n)
    {
        int level = n.PopInt();
        var master = n.PopObject<Creature>();
        var at = n.PopLocation();
        var original = n.PopObject<Creature>();
        var made = original != null && master != null ? Rules.ForkSimulacrum.Create(n.World, original, at, master, level) : null;
        n.PushObject(made?.Id ?? GameObject.InvalidId);
    }

    /// <summary>SimulacrumHD (push the original; pops the Hit Dice a copy of it would have): request 708.</summary>
    [NwnxFunc("OpenWinter", "SimulacrumHD")]
    static void SimulacrumHD(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkSimulacrum.HitDice(c) : 0);

    /// <summary>LoseLevel (push the creature, the levels; pops the levels lost for good, -1 when a 1st-level creature lost 2 Constitution instead). Request 432.</summary>
    [NwnxFunc("OpenWinter", "LoseLevel")]
    static void LoseLevel(NwnxCall n)
    {
        int levels = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<ForkNegativeLevelSystem>().LoseLevels(c, levels) : 0);
    }

    /// <summary>DeadSince (push the creature; pops the whole game days since it died, -1 alive). Request 432.</summary>
    [NwnxFunc("OpenWinter", "DeadSince")]
    static void DeadSince(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkRaiseDead.DeadDays(n.World, c) : -1);

    /// <summary>RaisedHitPoints (push the creature; pops its hit points now: as many as its Hit Dice; 0 dead or none, -1 classic rules). Request 432.</summary>
    [NwnxFunc("OpenWinter", "RaisedHitPoints")]
    static void RaisedHitPoints(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkRaiseDead.RaisedHitPoints(n.World, c) : 0);

    /// <summary>GuardianShield (push the shield guardian, 1 on or 0 off; pops 1 done, 0 can't: no wearer, too far, not a guardian, -1 classic rules). Request 431.</summary>
    [NwnxFunc("OpenWinter", "GuardianShield")]
    static void GuardianShield(NwnxCall n)
    {
        bool on = n.PopInt() != 0;
        n.Push(n.PopObject<Creature>() is { } c ? ForkShieldGuardian.Shield(n.World, c, on) : 0);
    }

    /// <summary>GuardianStore (push the guardian, the spell, the caster level, the save DC; pops 1 stored, 0 it holds one or the spell is above 4th level, -1 classic, -2 not a guardian). Request 431.</summary>
    [NwnxFunc("OpenWinter", "GuardianStore")]
    static void GuardianStore(NwnxCall n)
    {
        int dc = n.PopInt(), level = n.PopInt(), spell = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkShieldGuardian.Store(n.World, c, spell, level, dc) : -2);
    }

    /// <summary>GuardianRelease (push the guardian, the target; pops 1 cast, 0 it holds none, -1 classic, -2 not a guardian). Request 431.</summary>
    [NwnxFunc("OpenWinter", "GuardianRelease")]
    static void GuardianRelease(NwnxCall n)
    {
        var target = n.PopObject<GameObject>();
        n.Push(n.PopObject<Creature>() is { } c ? ForkShieldGuardian.Release(n.World, c, target) : -2);
    }

    /// <summary>SpellLoss (push the creature, the percent chance each prepared spell or use left is lost; pops how many). Request 432.</summary>
    [NwnxFunc("OpenWinter", "SpellLoss")]
    static void SpellLoss(NwnxCall n)
    {
        int percent = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkRaiseDead.SpellLoss(n.World, c, percent) : 0);
    }

    /// <summary>SpendAction (push the creature, the TurnEconomy cost 1-6; pops 1 spent, 0 not there).</summary>
    [NwnxFunc("OpenWinter", "SpendAction")]
    static void SpendAction(NwnxCall n)
    {
        int cost = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && TurnEconomy.Spend(n.World, c, cost) ? 1 : 0);
    }

    /// <summary>MayBeMoved (push the target, the mover, telekinetic, bonus; pops 1 may be moved, 0 held).</summary>
    [NwnxFunc("OpenWinter", "MayBeMoved")]
    static void MayBeMoved(NwnxCall n)
    {
        int bonus = n.PopInt();
        bool telekinetic = n.PopInt() != 0;
        var mover = n.PopObject<GameObject>() as Creature;
        n.Push(n.PopObject<Creature>() is not { } c || n.World.System<CombatSystem>().MayBeMoved(c, mover, telekinetic, bonus) ? 1 : 0);
    }

    /// <summary>ThrowMelee (push the thrower, the target; pops 1 hit, 2 missed, 0 classic, -1 no melee weapon, -2 too far, -3 no target).</summary>
    [NwnxFunc("OpenWinter", "ThrowMelee")]
    static void ThrowMelee(NwnxCall n)
    {
        var target = n.PopObject<GameObject>();
        n.Push(n.PopObject<Creature>() is { } c ? n.World.System<CombatSystem>().ThrowMelee(c, target) : CombatSystem.ThrowNoTarget);
    }

    /// <summary>DanceStart (push the wielder, the weapon; pops 1 started, 0 classic, -1 not a dancing weapon, -2 not in a hand, -3 already loose).</summary>
    [NwnxFunc("OpenWinter", "DanceStart")]
    static void DanceStart(NwnxCall n)
    {
        var weapon = n.PopObject<Item>();
        n.Push(n.PopObject<Creature>() is { } c && weapon != null ? n.World.System<CombatSystem>().DanceStart(c, weapon) : CombatSystem.DanceNoWeapon);
    }

    /// <summary>QuenchItem (push the item, the seconds, 0 = lift it; pops how many of its properties are fire, -1 no such item). Request 748.</summary>
    [NwnxFunc("OpenWinter", "QuenchItem")]
    static void QuenchItem(NwnxCall n)
    {
        float seconds = n.PopFloat();
        n.Push(n.PopObject<Item>() is { } item ? n.World.System<Inventory.ForkItemSuppression>().Quench(item, seconds) : -1);
    }
}
