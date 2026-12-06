#include "ow_ac_inc"
// The market counter's choice 3: opens the store ST_H_3 to the speaker.
void main()
{
    object oPC = GetPCSpeaker();
    object oStore = GetObjectByTag("ST_H_3");
    if (!GetIsObjectValid(oStore)) { AcSay("no store ST_H_3"); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop ST_H_3");
    OpenStore(oStore, oPC);
}
