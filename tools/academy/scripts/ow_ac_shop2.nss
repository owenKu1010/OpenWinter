#include "ow_ac_inc"
// The market counter's choice 2: opens the store ST_H_2 to the speaker.
void main()
{
    object oPC = GetPCSpeaker();
    object oStore = GetObjectByTag("ST_H_2");
    if (!GetIsObjectValid(oStore)) { AcSay("no store ST_H_2"); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop ST_H_2");
    OpenStore(oStore, oPC);
}
