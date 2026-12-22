#include "parity_inc"
void Go() { AssignCommand(GetObjectByTag("TIMER"), ActionStartConversation(GetObjectByTag("TIMER"), "", FALSE, FALSE)); }
void Finish() { PDone(); }
void main() { DelayCommand(0.5, Go()); DelayCommand(25.0, Finish()); }
