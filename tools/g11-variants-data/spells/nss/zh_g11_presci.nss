// UA diviner Prescience: free action, add Intelligence modifier (insight) to the next attack, save, skill or ability roll,
// declared before the roll (OW_ONCE_ALWAYS). Kinds: 1 attack, 2 save, 8 skill, 16 ability.
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF;
    int nInt = GetAbilityModifier(ABILITY_INTELLIGENCE, oMe);
    if (nInt < 1) { SendMessageToPC(oMe, "智力调整值不足，预知没有加值。"); return; }
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, OW_EffectBonusOnce(nInt, 1 + 2 + 8 + 16 + OW_ONCE_ALWAYS), oMe, TurnsToSeconds(1));
    SendMessageToPC(oMe, "预知：下一次攻击、豁免、技能或属性检定加上你的智力调整值。");
}
