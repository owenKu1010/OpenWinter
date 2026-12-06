#include "ow_ac_inc"
// The market counter's choice 6: opens the store ST_H_6 to the speaker.
void main()
{
    object oPC = GetPCSpeaker();
    object oStore = GetObjectByTag("ST_H_6");
    if (!GetIsObjectValid(oStore)) { AcSay("no store ST_H_6"); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop ST_H_6");
    OpenStore(oStore, oPC);
}
