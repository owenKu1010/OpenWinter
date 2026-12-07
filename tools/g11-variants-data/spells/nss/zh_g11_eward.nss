// UA abjurer Resistance to Energy: standard, touch, resistance 5 + 1.5 x wizard level against one energy for an hour; does not stack.
// The spell Label ends in the energy: ZH_G11_EWARD_<ACID|COLD|ELEC|FIRE|SONI>.
void main()
{
    object oMe = OBJECT_SELF, oT = GetSpellTargetObject();
    if (!GetIsObjectValid(oT)) oT = oMe;
    string s = GetStringRight(GetStringUpperCase(Get2DAString("spells", "Label", GetSpellId())), 4);
    int nType = s == "ACID" ? DAMAGE_TYPE_ACID : s == "COLD" ? DAMAGE_TYPE_COLD : s == "ELEC" ? DAMAGE_TYPE_ELECTRICAL :
                s == "FIRE" ? DAMAGE_TYPE_FIRE : DAMAGE_TYPE_SONIC;
    int nLevel = GetLevelByClass(CLASS_TYPE_WIZARD, oMe);
    ApplyEffectToObject(DURATION_TYPE_TEMPORARY, SupernaturalEffect(EffectDamageResistance(nType, 5 + nLevel * 3 / 2)), oT, HoursToSeconds(1));
    ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectVisualEffect(VFX_IMP_AC_BONUS), oT);
}
