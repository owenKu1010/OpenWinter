#include "parity_inc"
void main()
{
    int n = GetLocalInt(OBJECT_SELF, "n");
    SetLocalInt(OBJECT_SELF, "n", n + 1);
    PLog("timer.entry", IntToString(n));
}
