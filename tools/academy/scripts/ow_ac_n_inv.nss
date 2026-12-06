// An invisible foe stands in the dark room, 8 m in front of the start.
#include "ow_ac_inc"
#include "ow_ac_tg_inc"
void main()
{
    object oPC = GetPCSpeaker();
    AcFoesGone(GetArea(oPC));
    object oFoe = CreateObject(OBJECT_TYPE_CREATURE, "nw_bandit001", GetLocation(GetWaypointByTag("WP_N_INV")), FALSE, "FO_N");
    if (!GetIsObjectValid(oFoe)) { AcSay("no foe"); return; }
    ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectInvisibility(INVISIBILITY_TYPE_NORMAL), oFoe);
    AcSay("invisible foe");
}
