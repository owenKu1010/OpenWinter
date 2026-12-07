// Armor of God (CC, fighter, feat 29063): immediate; the base Will save becomes +0 and its value goes to armor class until the next turn.
int ZhBaseWill(object oMe)
{
    int i, nSum = 0;
    for (i = 1; i <= 8; i++)
    {
        int nClass = GetClassByPosition(i, oMe);
        if (nClass == CLASS_TYPE_INVALID) continue;
        int nLevel = GetLevelByPosition(i, oMe);
        string sTable = GetStringLowerCase(Get2DAString("classes", "SavingThrowTable", nClass));
        nSum += StringToInt(Get2DAString(sTable, "WillSave", nLevel - 1));
    }
    return nSum;
}

void main()
{
    object oMe = OBJECT_SELF;
    int n = ZhBaseWill(oMe);
    if (n <= 0) { SendMessageToPC(oMe, "基础意志豁免是0，没有可以换的数值。"); return; }
    effect e = EffectLinkEffects(EffectACIncrease(n > 20 ? 20 : n, AC_DODGE_BONUS), EffectSavingThrowDecrease(SAVING_THROW_WILL, n > 20 ? 20 : n));
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, SupernaturalEffect(e), oMe, 6.0);
}
