using OpenWinter.Game.Combat;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;
using CombatK = OpenWinter.Game.Combat.CombatK;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 624 item 3 (Complete Mage, Eldritch Disciple "Gift of the Divine Patron"), natively. A disciple (class <see cref="Class"/>) who knows a gift uses it (OW_DivineGift) by spending one turn or rebuke undead use as a swift action.
/// Which gifts it knows: a bit (1 &lt;&lt; (gift - 1)) of the int local <see cref="KnownLocal"/>, or a row of fork_divine_gift.2da (Gift, Feat) whose feat it has; picking them at 1st, 4th, 7th and 10th level is the data's work.
/// Gifts: 1 Corrupting Blast (the next blast; each creature it harms takes half the disciple level, at least 1, off Will saves until the end of the disciple's next turn); 2 damage reduction (half the level, at least 1)/cold iron;
/// 3 Fearful Glare (a creature within 30 feet with no more Hit Dice than the disciple level is shaken for 1 round, Will DC 10 + level + Charisma negates); 4 Fiendish Resistance (fire and acid resistance 10 + level; an evil disciple only);
/// 5 Healing Blast (the next blast heals the living, harms the undead, does nothing to constructs and objects; not an evil disciple); 6 Protective Aura (+2 deflection AC and +2 on saves against evil creatures; a good disciple);
/// 7 Strength of Will (half the level, at least 1, on saves against mind-affecting effects); 8 Wild Frenzy (+2 on attack and damage rolls and twice the level in temporary hit points; a chaotic disciple).
/// Gifts 2, 4, 6, 7 and 8 last 3 + Charisma modifier rounds (at least 1). The patron's alignment is not kept by the game, so the disciple's own stands for it.
/// </summary>
public static class ForkDivineGift
{
    public const int Class = 184;
    public const int CorruptingBlast = 1, Reduction = 2, FearfulGlare = 3, FiendishResistance = 4, HealingBlast = 5, ProtectiveAura = 6, StrengthOfWill = 7, WildFrenzy = 8;
    public const string KnownLocal = "OW_DIVINE_GIFTS", BlastLocal = "OW_DIVINE_BLAST", Table = "fork_divine_gift", Tag = "OW_DIVINE_GIFT_";

    public static bool Knows(World w, Creature c, int gift)
    {
        if (gift < CorruptingBlast || gift > WildFrenzy) return false;
        if ((c.Locals.Ints.GetValueOrDefault(KnownLocal) & (1 << (gift - 1))) != 0) return true;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Gift", 0) == gift && t.GetInt(r, "Feat", -1) is >= 0 and var feat && c.Feats.Contains(feat)) return true;
        return false;
    }

    static bool Allowed(Creature c, int gift) => gift switch
    {
        FiendishResistance => c.GoodEvil <= 30,
        HealingBlast => c.GoodEvil > 30,
        ProtectiveAura => c.GoodEvil >= 70,
        WildFrenzy => c.LawfulChaotic <= 30,
        _ => true,
    };

    /// <summary>Uses the gift; <paramref name="target"/> matters only for Fearful Glare. False (nothing spent) when it can't be used.</summary>
    public static bool Use(World w, Creature c, int gift, Creature? target = null)
    {
        int level = CreatureRules.ClassLevel(c, Class);
        if (level <= 0 || !Knows(w, c, gift) || !Allowed(c, gift) || c.IsDead) return false;
        if (gift == FearfulGlare && (target == null || target == c || target.IsDead || target.Area != c.Area
            || System.Numerics.Vector3.Distance(target.Position, c.Position) > 30 * CreatureRules.FeetToMeters
            || target.Classes.Sum(x => x.Level) > level)) return false;
        if (!CreatureRules.HasFeat(w, c, NwRules.FeatTurnUndead, ignoreUses: true) || CreatureRules.RemainingFeatUses(w, c, NwRules.FeatTurnUndead) < 1) return false;
        if (!TurnEconomy.Spend(w, c, TurnEconomy.Swift)) return false;
        CreatureRules.AdjustFeatUses(w, c, NwRules.FeatTurnUndead, -1);

        var k = EffectConstants.Of(w);
        int cha = CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha), half = Math.Max(1, level / 2);
        float seconds = Math.Max(1, 3 + cha) * 6f;
        switch (gift)
        {
            case CorruptingBlast or HealingBlast:
                c.Locals.Ints[BlastLocal] = gift;
                break;
            case Reduction:
                var dr = Make(k.DamageReduction, half);
                dr.Strings[ForkReduction.BypassString] = "coldiron";
                Put(c, dr);
                break;
            case FearfulGlare:
                var combat = w.System<CombatSystem>();
                if (combat.SavingThrow(target!, NativeSpell.Will, 10 + level + cha, k["SAVING_THROW_TYPE_FEAR"], c) == 0) combat.Frighten(c, target!, 1, false);
                break;
            case FiendishResistance:
                Put(c, Make(k.DamageResistance, CombatK.DamageFire, 10 + level), Make(k.DamageResistance, CombatK.DamageAcid, 10 + level));
                break;
            case ProtectiveAura:
                var ac = Make(k["EFFECT_TYPE_AC_INCREASE"], 2, NwRules.AcDeflection);
                var save = Make(k["EFFECT_TYPE_SAVING_THROW_INCREASE"], NwRules.SaveAll, 2, NwRules.SaveTypeAll);
                ac.VersusGoodEvil = save.VersusGoodEvil = 3;   // against evil
                Put(c, ac, save);
                break;
            case StrengthOfWill:
                Put(c, Make(k["EFFECT_TYPE_SAVING_THROW_INCREASE"], NwRules.SaveAll, half, k["SAVING_THROW_TYPE_MIND_SPELLS"]));
                break;
            case WildFrenzy:
                Put(c, Make(k["EFFECT_TYPE_ATTACK_INCREASE"], 2, CombatK.AttackBonusMisc), Make(k["EFFECT_TYPE_DAMAGE_INCREASE"], 2, CombatK.DamageBaseWeapon),
                    Make(k.TemporaryHitpoints, 2 * level));
                break;
        }
        return true;

        Effect Make(int type, params int[] ints)
        {
            var e = new Effect { Type = type, SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = Tag + gift };
            for (int i = 0; i < ints.Length; i++) e.Ints[i] = ints[i];
            return e;
        }

        void Put(Creature on, params Effect[] effects)
        {
            var system = w.System<EffectSystem>();
            system.RemoveWhere(on, e => e.Tag == Tag + gift);
            foreach (var e in effects) system.Apply(e, k.Temporary, on, seconds);
        }
    }

    /// <summary>The blast gift waiting for the next blast (0 none), taken.</summary>
    public static int TakeBlast(Creature c) => c.Locals.Ints.Remove(BlastLocal, out int gift) ? gift : 0;

    /// <summary>Corrupting Blast's mark on a creature the blast harmed.</summary>
    public static void Corrupt(World w, Creature c, Creature target)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k["EFFECT_TYPE_SAVING_THROW_DECREASE"], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = Tag + CorruptingBlast };
        e.Ints[0] = NwRules.SaveWill; e.Ints[1] = Math.Max(1, CreatureRules.ClassLevel(c, Class) / 2); e.Ints[2] = NwRules.SaveTypeAll;
        var system = w.System<EffectSystem>();
        system.RemoveWhere(target, x => x.Tag == Tag + CorruptingBlast);
        system.Apply(e, k.Temporary, target, 12f);
    }

    /// <summary>DivineGift (push the disciple, the gift, the creature glared at or OBJECT_INVALID; pops 1 when used).</summary>
    [NwnxFunc("OpenWinter", "DivineGift")]
    static void Call(NwnxCall n)
    {
        var target = n.PopObject<Creature>();
        int gift = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && Use(n.World, c, gift, target) ? 1 : 0);
    }
}
