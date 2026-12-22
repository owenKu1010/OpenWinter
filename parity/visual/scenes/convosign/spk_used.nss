// Stock sign shape (2q4_gen_sign / 2Q6G_Sign_Used): the placeable's OnUsed asks for its own conversation.
void main()
{
    WriteTimestampedLogEntry("VISUAL|note|convosign|used|bypc=" + IntToString(GetLastUsedBy() == GetFirstPC())
        + "|self=" + GetResRef(OBJECT_SELF));
    ActionStartConversation(OBJECT_SELF);
}
