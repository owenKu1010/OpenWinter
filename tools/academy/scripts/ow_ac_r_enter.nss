// The study: the chest is locked, and picking its lock is a check of 20.
void main()
{
    object oChest = GetObjectByTag("PL_R_CHEST");
    if (!GetIsObjectValid(oChest)) return;
    SetLocked(oChest, TRUE);
    SetLockUnlockDC(oChest, 20);
}
