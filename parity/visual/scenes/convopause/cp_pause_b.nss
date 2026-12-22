// The pause is in a reply's script this time: pause, queue an action setting a local, resume.
void main()
{
    ActionPauseConversation();
    ActionDoCommand(SetLocalInt(GetModule(), "cp_done_b", 1));
    ActionResumeConversation();
}
