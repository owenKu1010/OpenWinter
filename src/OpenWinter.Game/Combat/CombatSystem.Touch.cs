using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>Touch attacks (TouchAttackMelee / TouchAttackRanged) for spells.</summary>
public sealed partial class CombatSystem
{
    /// <summary>While set, the first creature's touch attacks on the second hit without a roll (Greatreach Blast: the blast already touched it).</summary>
    public (uint Attacker, uint Target)? SureTouch;

    /// <summary>
    /// A scripted touch attack: BAB + ability + effects against touch AC (size, deflection and negative
    /// Dexterity only), with concealment and no weapon-combat situation modifiers. Returns 0 miss, 1 hit, 2 critical (natural 20 confirmed).
    /// </summary>
    public int TouchAttack(Creature attacker, GameObject target, bool ranged, bool feedback)
    {
        if (SureTouch is { } sure && sure.Attacker == attacker.Id && sure.Target == target.Id) return 1;
        var a = Rules.Context(attacker, target, null, false, Dice);
        a.Touch = true;
        a.Ranged = ranged;
        Rules.Prepare(a);
        int ab = Rules.AttackBonus(a) + ForkLuck.TakeLuck(_world, attacker, ForkLuck.Attack);   // request 100
        ab += ForkOnceEffect.TakeAlways(_world, attacker, ForkOnceBonus.Attack);   // request 642
        int ac = Rules.ArmorClass(a) + CreatureRules.ForkSpellAc(_world, target, a.TargetDeniedDex || a.FlatFooted);   // fork_spellac
        if (target is Creature met) CreatureRules.UseUpNextArmor(_world, met, attacker);
        int roll = Dice.Roll(20);
        bool hit = roll == 20 || (roll != 1 && roll + ab >= ac);
        if (!hit && (CreatureRules.TakeReroll(_world, attacker, CreatureRules.RerollAttack)
            || ForkOnceEffect.TakeReroll(_world, attacker, ForkOnceBonus.Attack)))   // 接口 293
        {
            roll = Dice.Roll(20);
            hit = roll == 20 || (roll != 1 && roll + ab >= ac);
        }
        if (!hit && roll != 1 && ForkOnceBonus.TakeAfter(_world, attacker, ForkOnceBonus.Attack, ac - roll - ab) is var after and > 0)
        {
            ab += after;
            hit = true;
        }
        if (!hit && roll != 1 && ForkOnceEffect.TakeBonus(_world, attacker, ForkOnceBonus.Attack, ac - roll - ab) is var kept and > 0)
        {
            ab += kept;
            hit = true;
        }
        // Request 100, Fate's Proof: the target makes a touch that hit it be rolled again (its damage isn't known yet: 0).
        if (hit && target is Creature fated && ForkLuck.TakeFate(_world, fated, ForkLuck.FateAttack, 0, attacker))
        {
            roll = Dice.Roll(20);
            hit = roll == 20 || (roll != 1 && roll + ab >= ac);
        }
        if (hit && ForkOnceEffect.TakeMiss(_world, target, ForkOnceEffect.MissTouch)) hit = false;   // 接口 417 item 9
        string result = hit ? "*hit*" : "*miss*";
        if (hit && Rules.Concealment(a) is var pct and > 0)
        {
            int r = Dice.Roll(100);
            if (r <= pct && HasFeat(attacker, CombatK.FeatBlindFight)) r = Dice.Roll(100);
            if (r <= pct) { hit = false; result = $"*target concealed: {pct}%*"; }
        }
        int outcome = hit ? 1 : 0;
        if (hit && roll == 20 && !Rules.IsCriticalImmune(a))
        {
            int confirm = Dice.Roll(20);
            if (confirm == 20 || confirm + ab >= ac) { outcome = 2; result = "*critical hit*"; }
        }
        if (feedback)
        {
            var line = $"{Name(attacker)} attempts {(ranged ? "Touch Attack (Ranged)" : "Touch Attack (Melee)")} on {Name(target)} : {result} : ({roll} + {ab} = {roll + ab})";
            foreach (var who in new[] { attacker, target as Creature }.Distinct())
                if (who is { HasPlayer: true }) _world.Output?.SendFeedback(who, line, FeedbackKind.TouchAttack);
        }
        return outcome;
    }
}
