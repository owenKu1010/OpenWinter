#include "ow_ac_inc"
// The market counter's choice 8: opens the store ST_H_8 to the speaker.
void main()
{
    object oPC = GetPCSpeaker();
    object oStore = GetObjectByTag("ST_H_8");
    if (!GetIsObjectValid(oStore)) { AcSay("no store ST_H_8"); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop ST_H_8");
    OpenStore(oStore, oPC);
}
