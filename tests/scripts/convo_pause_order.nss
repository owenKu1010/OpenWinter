// Pauses the conversation, queues an action that changes the world, then resumes it — the shape of the
// stock dialog scripts that hand over a quest item (e.g. Chapter 2 m2q1a03alhlr_p22: pause, take the
// ring, resume). The answers of this line must be worked out after the queued action ran.
void main()
{
    ActionPauseConversation();
    ActionDoCommand(SetLocalInt(GetModule(), "convo_pause_order_done", 1));
    ActionResumeConversation();
}
