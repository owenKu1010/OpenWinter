// Draconic Fist hit: 1d6 of the chosen energy, 2d6 at monk 5, +1d6 every 5 levels after. Energy resistance applies.
void main()
{
    object oMe = OBJECT_SELF;
    int nType = GetLocalInt(oMe, "ZH_G11_DF_TYPE");
    if (nType == 0) return;   // not declared, or the round is over
    DeleteLocalInt(oMe, "ZH_G11_DF_TYPE");
    object oTarget = GetSpellTargetObject();
    if (!GetIsObjectValid(oTarget)) return;
    int nLevel = GetLevelByClass(CLASS_TYPE_MONK, oMe);
    int nDice = nLevel < 5 ? 1 : 2 + (nLevel - 5) / 5;
    ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(d6(nDice), nType), oTarget);
}
