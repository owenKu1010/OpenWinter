// Exactly Morag's call shape: inside a script running on the creature, ActionStartConversation(OBJECT_SELF).
void main()
{
    WriteTimestampedLogEntry("VISUAL|note|convoself|goself.ran|self=" + GetTag(OBJECT_SELF));
    ActionStartConversation(OBJECT_SELF);
}
