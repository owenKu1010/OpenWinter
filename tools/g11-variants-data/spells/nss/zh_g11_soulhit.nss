// Soulwarp Strike hit: DC 10 + half character level + Wisdom; failed Fortitude = nauseated 1 round, saved = sickened 1 round.
// Creatures immune to necromancy (constructs, undead) are not affected.
#include "ow_inc"

void main()
{
    object oMe = OBJECT_SELF;
    if (!GetLocalInt(oMe, "ZH_G11_SOUL_ON")) return;
    DeleteLocalInt(oMe, "ZH_G11_SOUL_ON");
    object oTarget = GetSpellTargetObject();
    if (GetObjectType(oTarget) != OBJECT_TYPE_CREATURE) return;
    int nRace = GetRacialType(oTarget);
    if (nRace == RACIAL_TYPE_UNDEAD || nRace == RACIAL_TYPE_CONSTRUCT) return;
    int nDC = 10 + GetHitDice(oMe) / 2 + GetAbilityModifier(ABILITY_WISDOM, oMe);
    int nSave = FortitudeSave(oTarget, nDC, SAVING_THROW_TYPE_NONE, oMe);
    if (nSave == 2) return;
    effect e = nSave == 0 ? OW_EffectNauseated() : OW_EffectSickened();
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, SupernaturalEffect(e), oTarget, 6.0);
}
