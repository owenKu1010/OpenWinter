using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

public sealed partial class CombatSystem
{
    /// <summary>A thrown mind blade whose throw is done dissipates (tabletop, without Multiple Throw: <see cref="SoulknifeRules.GoneWhenThrown"/>).</summary>
    void ThrownBladeGone(AttackContext a)
    {
        if (!SoulknifeRules.GoneWhenThrown(a) || a.Weapon is not { IsDestroyed: false } blade) return;
        if (a.Attacker.Equipment.ContainsValue(blade)) _world.Inventory.Unequip(a.Attacker, blade, force: true);
        if (!blade.IsDestroyed) _world.Destroy(blade);
    }

    /// <summary>
    /// A mind blade (or a soulbow's mind arrow) that hit with a psychic strike charged (Expanded Psionics Handbook 27): the
    /// strike is spent (its dice are in the damage already) and Knife to the Soul deals its ability points. Against what
    /// has no mind the strike stays charged, as it does after a miss. Then what Mind Blade Enhancement gave the blade
    /// (<see cref="BladeAbilities"/>).
    /// </summary>
    void SoulknifeHit(AttackOutcome o)
    {
        var a = o.Context;
        BladeAbilities(o);
        var (dice, ability, points) = SoulknifeRules.Strike(a);
        if (dice <= 0 && points <= 0) return;
        SoulknifeRules.Spend(a);
        o.Feedback.Add("Psychic Strike");
        if (points > 0 && !o.Killed && a.Target is Creature t && !t.IsDead)
            ApplyEffect(MakeEffect("ABILITY_DECREASE", a.Attacker, ability, points), t, -1);
    }

    /// <summary>
    /// The abilities of a mind blade that hit, beyond its item properties:
    /// vicious hurts the wielder 1d6 (Dungeon Master's Guide 225);
    /// mindcrusher takes power points, half the damage, from the target, or one without points saves (Will, DC 17) or takes
    /// 1d2 Wisdom (Expanded Psionics Handbook 166);
    /// suppression dispels the target's powers (Expanded Psionics Handbook 167);
    /// and on a critical hit bodyfeeder gives temporary hit points as many as the damage, mindfeeder temporary power points as
    /// many (not from constructs or undead), both for 10 minutes and the higher standing, and soulbreaker a negative level
    /// (Expanded Psionics Handbook 165-167).
    /// </summary>
    void BladeAbilities(AttackOutcome o)
    {
        var a = o.Context;
        if (!SoulknifeRules.IsStrike(a)) return;
        var me = a.Attacker;
        var t = a.Target as Creature;
        if (SoulknifeRules.Flagged(a, SoulknifeRules.FlagVicious) && !me.IsDead)
        {
            int type = SoulknifeRules.ViciousType(a);
            ApplyEffect(MakeEffect("DAMAGE", me, a.Dice.Roll(1, 6), type, 0), me, 0);
        }
        if (t == null || t.IsDead && !o.Critical) return;
        if (!o.Killed && !t.IsDead && SoulknifeRules.Flagged(a, SoulknifeRules.FlagMindcrusher))
        {
            o.Feedback.Add("Mindcrusher");
            // Half the damage the weapon dealt (XPH p.166): a sneak or death attack's dice are the wielder's, not the blade's.
            int byWeapon = Math.Max(0, o.Dealt - (o.Damage?.Sneak ?? 0));
            if (SoulknifeRules.PowerPoints(_world, t) > 0) SoulknifeRules.DrainPowerPoints(_world, t, Math.Max(1, byWeapon / 2));
            else if (CreatureRules.RollSave(_world, t, NwRules.SaveWill, SoulknifeRules.MindcrusherDc, versus: me, random: n => a.Dice.Roll(n) - 1) == CreatureRules.SaveFailed)
                ApplyEffect(MakeEffect("ABILITY_DECREASE", me, NwRules.AbilityWis, a.Dice.Roll(1, 2)), t, -1);
        }
        if (!o.Killed && !t.IsDead && SoulknifeRules.Flagged(a, SoulknifeRules.FlagSuppression))
        {
            o.Feedback.Add("Suppression");
            Suppress(a, t);
        }
        if (!o.Critical || o.Dealt <= 0) return;
        if (SoulknifeRules.Flagged(a, SoulknifeRules.FlagBodyfeeder) && !me.IsDead)
        {
            var fx = _world.System<EffectSystem>();
            var had = me.Effects.Where(e => e.Tag == SoulknifeRules.BodyfeederTag).ToList();
            if (had.All(e => e.Ints[0] < o.Dealt))
            {
                if (had.Count > 0) fx.RemoveWhere(me, e => e.Tag == SoulknifeRules.BodyfeederTag);
                var hp = MakeEffect("TEMPORARY_HITPOINTS", me, o.Dealt);
                hp.Tag = SoulknifeRules.BodyfeederTag;
                ApplyEffect(hp, me, SoulknifeRules.FeedSeconds);
                o.Feedback.Add("Bodyfeeder");
            }
        }
        if (SoulknifeRules.Flagged(a, SoulknifeRules.FlagMindfeeder) && !me.IsDead && SoulknifeRules.Feeds(t)
            && ForkPsiTemp.Give(_world, me, o.Dealt, SoulknifeRules.FeedSeconds, SoulknifeRules.FeedTag, me.Id))
            o.Feedback.Add("Mindfeeder");   // 接口 215: they don't stack, go in 10 minutes, are saved with the game
        if (SoulknifeRules.Flagged(a, SoulknifeRules.FlagSoulbreaker) && !t.IsDead
            && _world.System<ForkNegativeLevelSystem>().Give(t, 1, SoulknifeRules.SoulbreakerDc, me) > 0)
            o.Feedback.Add("Soulbreaker");  // 接口 216: after 24 hours a Fortitude save DC 18 or the level is lost for good
    }
}
