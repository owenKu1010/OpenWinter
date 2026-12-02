// Opens the conversation named in the object's string variable DIALOG for whoever used it, in combat too:
// ActionStartConversation is refused while the player fights, and the training ground's desk is wanted just then.
void main()
{
    object oPC = GetLastUsedBy();
    string sDialog = GetLocalString(OBJECT_SELF, "DIALOG");
    if (GetIsObjectValid(oPC) && sDialog != "")
        BeginConversation(sDialog, oPC);
}
