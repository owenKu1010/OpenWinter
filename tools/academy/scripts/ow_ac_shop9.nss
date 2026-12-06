#include "ow_ac_inc"
// The market counter's choice 9: opens the store ST_H_9 to the speaker.
void main()
{
    object oPC = GetPCSpeaker();
    object oStore = GetObjectByTag("ST_H_9");
    if (!GetIsObjectValid(oStore)) { AcSay("no store ST_H_9"); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop ST_H_9");
    OpenStore(oStore, oPC);
}
