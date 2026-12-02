// Opens the conversation named in the object's string variable DIALOG for whoever used it.
void main()
{
    object oPC = GetLastUsedBy();
    string sDialog = GetLocalString(OBJECT_SELF, "DIALOG");
    if (GetIsObjectValid(oPC) && sDialog != "")
        AssignCommand(OBJECT_SELF, ActionStartConversation(oPC, sDialog, TRUE, FALSE));
}
