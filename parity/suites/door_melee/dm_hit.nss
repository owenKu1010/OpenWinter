#include "parity_inc"
#include "parity_time"
void main()
{
    object a = GetLastDamager();
    object m = OBJECT_SELF;
    string k = GetLocalString(m, "K");
    string g = GetStringLeft(k, 1);
    string key = "HIT_" + g;
    int n = GetLocalInt(GetModule(), key) + 1;
    SetLocalInt(GetModule(), key, n);
    PLogF("hit." + g + "." + IntToString(n), PSince(), 0.25);
    PLogI("hit." + g + "." + IntToString(n) + ".los", LineOfSightObject(a, m));
}
