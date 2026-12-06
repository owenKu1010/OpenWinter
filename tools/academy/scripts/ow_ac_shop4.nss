#include "ow_ac_inc"
// The market counter's choice 4: opens the store ST_H_4 to the speaker.
void main()
{
    object oPC = GetPCSpeaker();
    object oStore = GetObjectByTag("ST_H_4");
    if (!GetIsObjectValid(oStore)) { AcSay("no store ST_H_4"); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop ST_H_4");
    OpenStore(oStore, oPC);
}
