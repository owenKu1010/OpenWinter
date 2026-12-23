#include "parity_inc"
#include "parity_time"
void main()
{
    object a = GetLastAttacker();
    object m = OBJECT_SELF;
    string k = GetLocalString(m, "K");
    string g = GetStringLeft(k, 1);
    string key = "SW_" + g;
    int n = GetLocalInt(GetModule(), key) + 1;
    SetLocalInt(GetModule(), key, n);
    vector pa = GetPosition(a), pm = GetPosition(m);
    PLogF("swing." + g + "." + IntToString(n), PSince(), 0.25);
    PLogF("swing." + g + "." + IntToString(n) + ".ax", pa.x, 0.15);
    PLogF("swing." + g + "." + IntToString(n) + ".ay", pa.y, 0.15);
    PLogF("swing." + g + "." + IntToString(n) + ".dist", GetDistanceBetween(a, m), 0.15);
    PLogI("swing." + g + "." + IntToString(n) + ".los", LineOfSightObject(a, m));
}
