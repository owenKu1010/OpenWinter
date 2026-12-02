// A target appears: what its integer variables say it resists, until it is made anew.
void Keep(effect e) { ApplyEffectToObject(DURATION_TYPE_PERMANENT, SupernaturalEffect(e), OBJECT_SELF); }

void main()
{
    int nResist = GetLocalInt(OBJECT_SELF, "AC_RESIST");        // DAMAGE_TYPE_*, 20 points
    int nImmune = GetLocalInt(OBJECT_SELF, "AC_IMMUNE");        // DAMAGE_TYPE_*
    int nSR = GetLocalInt(OBJECT_SELF, "AC_SR");
    int nReduce = GetLocalInt(OBJECT_SELF, "AC_REDUCE");        // points, all weapons below +1
    if (nResist) Keep(EffectDamageResistance(nResist, 20));
    if (nImmune) Keep(EffectDamageImmunityIncrease(nImmune, 100));
    if (nSR) Keep(EffectSpellResistanceIncrease(nSR));
    if (nReduce) Keep(EffectDamageReduction(nReduce, DAMAGE_POWER_PLUS_ONE));
}
