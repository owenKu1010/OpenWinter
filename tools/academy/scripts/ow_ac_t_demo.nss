// Shows a fireball at the hostile target; nothing is hurt by it. The helper is a person now, and a person who acts
// ends the conversation, so an invisible object beside it casts the fake spell.
#include "ow_inc"
#include "ow_ac_t_inc"
void main()
{
    object oCaster = CreateObject(OBJECT_TYPE_PLACEABLE, "plc_invisobj", GetLocation(OBJECT_SELF));
    AssignCommand(oCaster, ActionCastFakeSpellAtLocation(SPELL_FIREBALL, GetLocation(GetObjectByTag("TG_T_FOE"))));
    DestroyObject(oCaster, 6.0);
    AcTutorPass(GetPCSpeaker(), GetLocalInt(OBJECT_SELF, "STATION"));
}
