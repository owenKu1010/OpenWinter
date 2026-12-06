#include "ow_ac_inc"
// The market counter's choice 5: opens the store ST_H_5 to the speaker.
void main()
{
    object oPC = GetPCSpeaker();
    object oStore = GetObjectByTag("ST_H_5");
    if (!GetIsObjectValid(oStore)) { AcSay("no store ST_H_5"); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop ST_H_5");
    OpenStore(oStore, oPC);
}
