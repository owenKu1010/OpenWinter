using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 624 item 5 (FC2 Hellfire Warlock, p.118-119), natively with the native invocations (system INVOCATIONS on). Hellfire Warlock levels are <see cref="ForkInvocationsClass.HellfireWarlock"/>.
/// <list type="bullet">
/// <item><b>Hellfire blast</b>: while the warlock's int local <see cref="ModeLocal"/> (PRC8's own INV_HELLFIRE toggle, so its feat still turns it on) is not 0, an eldritch blast (any shape and essence) deals 2d6 more for every
/// Hellfire Warlock level to each target it hits, of a damage type that is not fire (magical). Each throw costs 1 point of Constitution damage, once, however many it hits; with no Constitution score, or immune to ability damage, or
/// with none left to give, the blast is thrown as an ordinary one.</item>
/// <item><b>Hellfire shield</b> (level 3): while the int local <see cref="ShieldLocal"/> is not 0, a creature that makes a melee attack against the warlock is struck by a bolt of hellfire (as the ordinary blast with the hellfire dice, no touch roll, no
/// spell resistance), Reflex DC 10 + half the character level + Charisma modifier for half; 1 point of Constitution damage each time; none without one to give. As a free action, so each attack.</item>
/// <item><b>Hellfire infusion</b> (level 2; OW_HellfireInfuse): a swift action, as many times a day as the Charisma modifier (at least 1): the next use of a charged item (wand, staff...) is empowered (kind 1), enlarged (2), extended (3)
/// or energy-substituted (10 + 1 acid, 2 cold, 3 electricity, 4 fire, 5 sonic) as the feat does. The kind waits in <see cref="InfuseLocal"/> and goes with the next item cast.</item>
/// </list>
/// </summary>
public static class ForkHellfire
{
    public const string ModeLocal = "INV_HELLFIRE", ShieldLocal = "OW_INV_HELLSHIELD", InfuseLocal = "OW_INV_INFUSE", InfuseUsedLocal = "OW_UNTIL_REST_HELLINFUSE";
    const int Con = NwRules.AbilityCon;
    const string ConTag = "OW_HELLFIRE_CON";

    public static int Levels(Creature c) => CreatureRules.ClassLevel(c, ForkInvocationsClass.HellfireWarlock);

    static bool CanPay(World w, Creature c) =>
        CreatureRules.AbilityScore(w, c, Con) > 1 && !CreatureRules.IsImmune(w, c, NwRules.ImmunityAbilityDecrease, c);

    /// <summary>The creature pays 1 point of Constitution damage (false: it cannot).</summary>
    static bool PayCon(World w, Creature c)
    {
        if (!CanPay(w, c)) return false;
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = NwRules.EffectAbilityDecrease, SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = ConTag };
        e.Ints[0] = Con; e.Ints[1] = 1;
        w.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
        return true;
    }

    /// <summary>How many hellfire d6 the next blast of this creature adds (0: not in hellfire mode, no levels, or it cannot pay); the payment is made here.</summary>
    public static int BeginBlast(World w, Creature c)
    {
        int levels = Levels(c);
        if (!ForkInvocations.On(w) || c.Locals.Ints.GetValueOrDefault(ModeLocal) == 0 || levels <= 0) return 0;
        return PayCon(w, c) ? 2 * levels : 0;
    }

    /// <summary>Hellfire damage for one target: <paramref name="dice"/> d6 (magical).</summary>
    public static int Roll(World w, int dice) => dice <= 0 ? 0 : w.System<CombatSystem>().Dice.Roll(dice, 6);

    /// <summary>CombatSystem, as a melee attack on <paramref name="a"/>'s target is made: its hellfire shield answers it.</summary>
    public static void Shield(World w, AttackContext a)
    {
        if (a.Ranged || a.Target is not Creature me || a.Attacker == me || a.Attacker.IsDead || me.IsDead || !ForkInvocations.On(w)) return;
        if (me.Locals.Ints.GetValueOrDefault(ShieldLocal) == 0 || Levels(me) < 3 || !CanPay(w, me)) return;
        var plan = ForkInvocationsCast.PlanFor(w, me, 0, ForkInvocationsCast.BlastSpell);
        if (plan == null || !PayCon(w, me)) return;
        int dice = CreatureRules.AbilityModifier(w, me, NwRules.AbilityCha) is var cha ? cha : 0;
        int amount = w.System<CombatSystem>().Dice.Roll(plan.Dice, 6) + Roll(w, 2 * Levels(me));
        int dc = 10 + me.Classes.Sum(x => x.Level) / 2 + dice;
        if (CreatureRules.RollSave(w, a.Attacker, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, me) != CreatureRules.SaveFailed) amount /= 2;
        if (amount > 0) HitPoints.Damage(w, a.Attacker, me.Id, amount, CombatK.DamageMagical, 0);
    }

    /// <summary>Hellfire infusion: puts the kind on the next item cast; false when not allowed (no level, none left today, swift action used).</summary>
    public static bool Infuse(World w, Creature c, int kind)
    {
        if (!ForkInvocations.On(w) || Levels(c) < 2 || KindMeta(kind) == 0) return false;
        int allowed = Math.Max(1, CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha));
        if (c.Locals.Ints.GetValueOrDefault(InfuseUsedLocal) >= allowed) return false;
        if (!TurnEconomy.Spend(w, c, TurnEconomy.Swift)) return false;
        if (!ForkCheat.NoCost(c)) c.Locals.Ints[InfuseUsedLocal] = c.Locals.Ints.GetValueOrDefault(InfuseUsedLocal) + 1;
        c.Locals.Ints[InfuseLocal] = kind;
        w.MarkChanged(c);
        return true;
    }

    static int KindMeta(int kind) => kind switch
    {
        1 => NwRules.MetaEmpower, 2 => ForkMetaMagic.Enlarge, 3 => NwRules.MetaExtend,
        > 10 and <= 15 => ForkMetaMagic.EnergyMeta(kind - 10), _ => 0,
    };

    /// <summary>The metamagic of the infusion that is waiting, without spending it.</summary>
    public static int PendingInfusion(Creature c) => KindMeta(c.Locals.Ints.GetValueOrDefault(InfuseLocal));

    /// <summary>InventorySystem, as a creature uses a charged item: the metamagic its infusion waits with (and it is spent).</summary>
    public static int TakeInfusion(Creature c)
    {
        if (!c.Locals.Ints.Remove(InfuseLocal, out int kind)) return 0;
        return KindMeta(kind);
    }

    /// <summary>HellfireInfuse (push the warlock, the kind; pops 1 when the infusion was put on).</summary>
    [NwnxFunc("OpenWinter", "HellfireInfuse")]
    static void InfuseCall(NwnxCall n)
    {
        int kind = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && Infuse(n.World, c, kind) ? 1 : 0);
    }
}
