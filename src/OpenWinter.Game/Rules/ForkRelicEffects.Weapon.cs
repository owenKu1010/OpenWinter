using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 598, what was left (MIC relic weapons): effect codes of an open tier that work through the relic weapon's own blows.
/// <list type="bullet">
/// <item><c>KeenHurt</c>: keen while the wielder is below its full hit points.</item>
/// <item><c>SpeedHalf</c>: a speed weapon (one more attack on a full attack, not with haste) while the wielder is below half its hit points.</item>
/// <item><c>Retribution:n</c> (2): against a creature that has hurt the wielder, +n morale on attack and damage; keen against one whose critical hit hurt it.</item>
/// <item><c>Dominate:dc</c> (22): what it hits saves on Will or is dominated, as by Dominate Monster at caster level 20; one thrall at a time.</item>
/// <item><c>Poison:dc:dice:uses</c> (20, 2, 5): once armed (<see cref="Arm"/>), the next hit poisons: Fortitude or dice d6 Strength, and again a minute
/// later; after a critical hit the loss is drain.</item>
/// <item><c>GrappleLight</c>: wielded in a grapple as a light weapon is.</item>
/// </list>
/// </summary>
public static partial class ForkRelicEffects
{
    public const string HurtPrefix = "OW_RELIC_HURT_", ArmedLocal = "OW_RELIC_ARMED", ThrallLocal = "OW_RELIC_THRALL",
        PoisonDayLocal = "OW_RELIC_POISON_DAY", PoisonUsedLocal = "OW_RELIC_POISON_USED", DominateTag = "OW_RELIC_DOMINATE";
    const int CasterDays = 20;

    static bool Code(World w, Creature c, Item? weapon, string code, out string[] args)
    {
        args = [];
        if (weapon == null || !ForkRelic.IsRelic(weapon)) return false;
        foreach (var e in Of(w, c, weapon))
            if (e.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) { args = e.Args; return true; }
        return false;
    }

    static int Arg(string[] args, int i, int fallback) => i < args.Length && int.TryParse(args[i], out int n) && n > 0 ? n : fallback;

    static int HurtBy(Creature c, GameObject? foe) => foe == null ? 0 : c.Locals.Ints.GetValueOrDefault(HurtPrefix + foe.Id);

    /// <summary>The wielder of a relic remembers who has hurt it (2: with a critical hit).</summary>
    public static void Hurt(World w, GameObject target, uint damager, bool critical)
    {
        if (target is not Creature c || damager == c.Id || c.Equipment.Count == 0 || !c.Equipment.Values.Any(ForkRelic.IsRelic)
            || w.Get(damager) is not Creature) return;
        string key = HurtPrefix + damager;
        int now = critical ? 2 : 1;
        if (c.Locals.Ints.GetValueOrDefault(key) < now) { c.Locals.Ints[key] = now; c.Locals.Touch(key); }
    }

    /// <summary><c>SpeedHalf</c>: the weapon in hand has the speed quality now.</summary>
    public static bool Speed(World w, Creature c, Item? weapon) =>
        c.CurrentHitPoints * 2 < c.MaxHitPoints && Code(w, c, weapon, "SpeedHalf", out _);

    public static bool Keen(World w, AttackContext a) =>
        Code(w, a.Attacker, a.Weapon, "KeenHurt", out _) && a.Attacker.CurrentHitPoints < a.Attacker.MaxHitPoints
        || HurtBy(a.Attacker, a.Target) == 2 && Code(w, a.Attacker, a.Weapon, "Retribution", out _);

    /// <summary>What <c>Retribution</c> adds to this blow's attack and damage.</summary>
    public static int Retribution(World w, AttackContext a) =>
        HurtBy(a.Attacker, a.Target) > 0 && Code(w, a.Attacker, a.Weapon, "Retribution", out var args) ? Arg(args, 0, 2) : 0;

    public static bool LightInGrapple(World w, Creature c, Item? weapon) => Code(w, c, weapon, "GrappleLight", out _);

    /// <summary>A blow of a relic weapon hit.</summary>
    public static void Landed(World w, AttackOutcome o)
    {
        var a = o.Context;
        if (!o.Hit || a.Weapon is not { } weapon || a.Target is not Creature t || !ForkRelic.IsRelic(weapon) || HitPoints.IsDead(t)) return;
        var me = a.Attacker;
        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        if (Code(w, me, weapon, "Dominate", out var dom) && !t.Effects.Any(e => e.Tag == DominateTag && e.Creator == me.Id)
            && w.System<CombatSystem>().SavingThrow(t, 3, Arg(dom, 0, 22), NwRules.SaveTypeMind, me) == 0)
        {
            if (me.Locals.Objects.TryGetValue(ThrallLocal, out var old) && w.Get(old) is Creature before)
                foreach (var e in before.Effects.Where(e => e.Tag == DominateTag && e.Creator == me.Id).ToList()) fx.Remove(before, e);
            var hold = new Effect { Type = CombatK.EffectDominated, SubType = k.Supernatural, Creator = me.Id, SpellId = -1, Tag = DominateTag };
            fx.Apply(hold, k.Temporary, t, (float)(CasterDays * 24 * w.Clock.HourMs / 1000.0));
            me.Locals.Objects[ThrallLocal] = t.Id;
        }
        if (weapon.Locals.Ints.GetValueOrDefault(ArmedLocal) == 1 && Code(w, me, weapon, "Poison", out var poison))
        {
            weapon.Locals.Ints.Remove(ArmedLocal);
            weapon.Locals.Touch(ArmedLocal);
            int dc = Arg(poison, 0, 20), dice = Arg(poison, 1, 2);
            bool drain = o.Critical;
            Poison(w, me, t, dc, dice, drain);
            w.After(60, () => { if (!t.IsDestroyed && !HitPoints.IsDead(t)) Poison(w, me, t, dc, dice, drain); });
        }
    }

    static void Poison(World w, Creature by, Creature t, int dc, int dice, bool drain)
    {
        var combat = w.System<CombatSystem>();
        if (combat.SavingThrow(t, 1, dc, NwRules.SaveTypePoison, by) != 0) return;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = NwRules.EffectAbilityDecrease, SubType = k.Supernatural, Creator = by.Id, SpellId = -1, Tag = drain ? ForkAbilityRecovery.DrainTag : "" };
        e.Ints[0] = NwRules.AbilityStr;
        for (int i = 0; i < dice; i++) e.Ints[1] += Random.Shared.Next(1, 7);
        w.System<EffectSystem>().Apply(e, k.Permanent, t, 0);
    }

    /// <summary>Arms the poison of the relic weapon in hand: the uses left today after this one, or -1 when there is none to arm.</summary>
    public static int Arm(World w, Creature c)
    {
        foreach (int slot in new[] { EquipSlot.RightHand, EquipSlot.LeftHand })
        {
            if (c.Equipment.GetValueOrDefault(slot) is not { } weapon || !Code(w, c, weapon, "Poison", out var args)) continue;
            int today = (int)(w.Clock.TotalMs / (24 * w.Clock.HourMs));
            int used = weapon.Locals.Ints.GetValueOrDefault(PoisonDayLocal) == today ? weapon.Locals.Ints.GetValueOrDefault(PoisonUsedLocal) : 0;
            int most = Arg(args, 2, 5);
            if (used >= most || weapon.Locals.Ints.GetValueOrDefault(ArmedLocal) == 1) return -1;
            weapon.Locals.Ints[ArmedLocal] = 1;
            weapon.Locals.Ints[PoisonDayLocal] = today;
            weapon.Locals.Ints[PoisonUsedLocal] = used + 1;
            foreach (var key in new[] { ArmedLocal, PoisonDayLocal, PoisonUsedLocal }) weapon.Locals.Touch(key);
            return most - used - 1;
        }
        return -1;
    }

    /// <summary>RelicArm (push the wielder; pops the uses left today, -1 nothing armed).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "RelicArm")]
    static void ArmCall(Nwnx.NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Arm(n.World, c) : -1);
}
