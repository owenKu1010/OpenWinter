// Pauses the conversation, queues an action that sets a module local, then resumes — the shape of the
// stock Chapter 2 dialog scripts that take a ring from the player and ask, in their answers, whether the
// NPC now holds three rings (m2q1a03alhlr_p22/p23/p24).
void main()
{
    ActionPauseConversation();
    ActionDoCommand(SetLocalInt(GetModule(), "cp_done_a", 1));
    ActionResumeConversation();
}
