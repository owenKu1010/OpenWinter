// A shop counter: opens the store whose tag is in the counter's string variable STORE.
void main()
{
    object oPC = GetLastUsedBy();
    object oStore = GetObjectByTag(GetLocalString(OBJECT_SELF, "STORE"));
    if (!GetIsObjectValid(oStore)) { WriteTimestampedLogEntry("VISUAL|note|academy|no store " + GetLocalString(OBJECT_SELF, "STORE")); return; }
    WriteTimestampedLogEntry("VISUAL|note|academy|shop " + GetLocalString(OBJECT_SELF, "STORE"));
    OpenStore(oStore, oPC);
}
