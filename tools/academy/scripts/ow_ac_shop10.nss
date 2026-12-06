#include "ow_ac_inc"
// The market counter's choice 10: opens the store ST_H_10 to the speaker.
void main()
{
    object oPC = GetPCSpeaker();
    object oStore = GetObjectByTag("ST_H_10");
    if (!GetIsObjectValid(oStore)) { AcSay("no store ST_H_10"); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop ST_H_10");
    OpenStore(oStore, oPC);
}
