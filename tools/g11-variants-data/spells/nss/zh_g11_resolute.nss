// Resolute (CC, fighter, feat 29064): immediate; base attack bonus halved, what is taken off goes to Will saves until the next turn.
void main()
{
    object oMe = OBJECT_SELF;
    int nBab = GetBaseAttackBonus(oMe);
    int n = nBab - nBab / 2;
    if (n <= 0) { SendMessageToPC(oMe, "基本攻击加值是0。"); return; }
    if (n > 20) n = 20;
    effect e = EffectLinkEffects(EffectAttackDecrease(n), EffectSavingThrowIncrease(SAVING_THROW_WILL, n));
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, SupernaturalEffect(e), oMe, 6.0);
}
