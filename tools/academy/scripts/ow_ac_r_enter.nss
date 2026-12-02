// The study: the chest is locked (check 20), and three spike traps lie in the northern path.
void Trap(string sTag, float fX, float fY, int nDetect, int nDisarm)
{
    if (GetIsObjectValid(GetObjectByTag(sTag))) return;
    object oArea = GetArea(OBJECT_SELF);
    object oTrap = CreateTrapAtLocation(TRAP_BASE_TYPE_AVERAGE_SPIKE, Location(oArea, Vector(fX, fY, 5.0), 0.0), 2.0, sTag);
    if (!GetIsObjectValid(oTrap)) return;
    SetTrapDetectDC(oTrap, nDetect);
    SetTrapDisarmDC(oTrap, nDisarm);
}
void main()
{
    object oChest = GetObjectByTag("PL_R_CHEST");
    if (GetIsObjectValid(oChest))
    {
        SetLocked(oChest, TRUE);
        SetLockUnlockDC(oChest, 20);
    }
    Trap("TP_R_1", 45.0, 20.0, 15, 15);
    Trap("TP_R_2", 45.0, 26.0, 20, 20);
    Trap("TP_R_3", 45.0, 32.0, 25, 25);
}
