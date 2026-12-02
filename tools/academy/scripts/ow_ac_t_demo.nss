// Shows a fireball at the hostile target; nothing is hurt by it.
#include "ow_inc"
#include "ow_ac_t_inc"
void main()
{
    ActionCastFakeSpellAtLocation(SPELL_FIREBALL, GetLocation(GetObjectByTag("TG_T_FOE")));
    AcTutorPass(GetPCSpeaker(), GetLocalInt(OBJECT_SELF, "STATION"));
}
