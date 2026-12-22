#include "parity_inc"
// What does the original do with ActionStartConversation when the target is the actor itself (or a
// placeable's OnUsed calls it on itself)? nwserver has no players, so only the event dispatch and the
// context the script sees are measured (whether the conversation window opens is a visual-scene question).
object N(string sTag) { return GetObjectByTag(sTag); }
void GoSelf() { AssignCommand(N("SELFN"), ActionStartConversation(N("SELFN"), "", FALSE, FALSE)); }
void GoSelfNamed() { AssignCommand(N("SELFNAMED"), ActionStartConversation(N("SELFNAMED"), "cs_talk", FALSE, FALSE)); }
void GoOther() { AssignCommand(N("TALKER"), ActionStartConversation(N("TARGET"), "", FALSE, FALSE)); }
void GoSign() { ExecuteScript("cs_signuse", N("SIGN")); }
void Finish() { PLogI("after.self.action", GetCurrentAction(N("SELFN"))); PDone(); }
void main()
{
    DelayCommand(0.5, GoSelf());
    DelayCommand(0.6, GoSelfNamed());
    DelayCommand(0.7, GoOther());
    DelayCommand(0.8, GoSign());
    DelayCommand(9.0, Finish());
}
