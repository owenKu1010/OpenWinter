#include "ow_ac_inc"
// The market counter's choice 1: opens the store ST_H_1 to the speaker.
void main()
{
    object oPC = GetPCSpeaker();
    object oStore = GetObjectByTag("ST_H_1");
    if (!GetIsObjectValid(oStore)) { AcSay("no store ST_H_1"); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop ST_H_1");
    OpenStore(oStore, oPC);
}
