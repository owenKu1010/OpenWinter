// Engine-structure equality (==, !=) on effects and item properties: same value copied, two built alike, two different.
// PRC8 compares effects (prc_inc_combat, sp_heartclutch, sp_shriveling); OpenWinter only matched the same object.
#include "parity_inc"

void main()
{
    effect a = EffectDamage(5, DAMAGE_TYPE_FIRE);
    effect b = a;
    effect c = EffectDamage(5, DAMAGE_TYPE_FIRE);
    effect d = EffectDamage(6, DAMAGE_TYPE_FIRE);
    effect e = EffectHeal(5);
    effect f = EffectLinkEffects(EffectVisualEffect(VFX_DUR_GLOW_RED), EffectACIncrease(1));
    effect g = EffectLinkEffects(EffectVisualEffect(VFX_DUR_GLOW_RED), EffectACIncrease(1));
    effect n1, n2;
    PLogI("eff.copy", a == b);
    PLogI("eff.alike", a == c);
    PLogI("eff.amount", a == d);
    PLogI("eff.type", a == e);
    PLogI("eff.linked_alike", f == g);
    PLogI("eff.unset", n1 == n2);
    PLogI("eff.unset_vs_set", n1 == a);
    PLogI("eff.ne_alike", a != c);
    effect t1 = TagEffect(EffectDamage(5, DAMAGE_TYPE_FIRE), "x");
    PLogI("eff.tag_diff", t1 == c);
    effect s1 = SupernaturalEffect(EffectDamage(5, DAMAGE_TYPE_FIRE));
    PLogI("eff.subtype_diff", s1 == c);
    PLogI("eff.invalid_vs_unset", GetFirstEffect(OBJECT_INVALID) == n1);

    itemproperty p = ItemPropertyACBonus(1);
    itemproperty q = p;
    itemproperty r = ItemPropertyACBonus(1);
    itemproperty s = ItemPropertyACBonus(2);
    PLogI("ip.copy", p == q);
    PLogI("ip.alike", p == r);
    PLogI("ip.amount", p == s);
    itemproperty u1, u2;
    PLogI("ip.unset", u1 == u2);
    PLogI("ip.unset_vs_set", u1 == p);
    PLogI("ip.invalid_vs_unset", GetFirstItemProperty(OBJECT_INVALID) == u1);
    effect unsetTagged; effect other;
    PLogI("eff.unset_tagged", TagEffect(unsetTagged, "x") == other);
    talent ta, tb;
    PLogI("tal.unset", ta == tb);
    PLogI("tal.alike", TalentSpell(SPELL_FIREBALL) == TalentSpell(SPELL_FIREBALL));
    PDone();
}
