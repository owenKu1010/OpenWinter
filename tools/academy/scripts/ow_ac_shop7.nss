#include "ow_ac_inc"
// The market counter's choice 7: opens the store ST_H_7 to the speaker.
void main()
{
    object oPC = GetPCSpeaker();
    object oStore = GetObjectByTag("ST_H_7");
    if (!GetIsObjectValid(oStore)) { AcSay("no store ST_H_7"); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop ST_H_7");
    OpenStore(oStore, oPC);
}
