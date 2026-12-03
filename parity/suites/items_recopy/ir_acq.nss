// OnAcquireItem for an item a script replaces by copies and destroys in one run, as PRC8 recolours a beige cloak
// through a store chest that the module may not have.
#include "parity_inc"

string State(object o)
{
    if (!GetIsObjectValid(o)) return "invalid";
    return GetResRef(o) + " c1=" + IntToString(GetItemAppearance(o, ITEM_APPR_TYPE_ARMOR_COLOR, ITEM_APPR_ARMOR_COLOR_CLOTH1))
        + " owner=" + GetTag(GetItemPossessor(o)) + " done=" + IntToString(GetLocalInt(o, "done")) + " n=" + IntToString(GetLocalInt(o, "n"));
}

void main()
{
    object oBy = GetModuleItemAcquiredBy();
    object oItem = GetModuleItemAcquired();
    int n = GetLocalInt(GetModule(), "events") + 1;
    SetLocalInt(GetModule(), "events", n);
    string k = GetTag(oBy) + ".ev" + IntToString(n);
    if (n <= 40) PLog(k, State(oItem));
    if (!GetIsObjectValid(oItem) || GetBaseItemType(oItem) != BASE_ITEM_CLOAK || GetLocalInt(oItem, "done")) return;
    if (GetItemAppearance(oItem, ITEM_APPR_TYPE_ARMOR_COLOR, ITEM_APPR_ARMOR_COLOR_CLOTH1) != 0) return;
    int nRun = GetLocalInt(GetModule(), "runs") + 1;
    SetLocalInt(GetModule(), "runs", nRun);
    if (nRun > 6) return;
    SetLocalInt(oItem, "n", nRun);
    object oChest = GetObjectByTag("NOSUCHCHEST");
    DestroyObject(oItem);
    oItem = CopyItem(oItem, oChest, TRUE);
    PLog(k + ".copy", State(oItem));
    DestroyObject(oItem);
    oItem = CopyItemAndModify(oItem, ITEM_APPR_TYPE_ARMOR_COLOR, ITEM_APPR_ARMOR_COLOR_CLOTH1, 20, TRUE);
    PLog(k + ".mod", State(oItem));
    DestroyObject(oItem);
    oItem = CopyItem(oItem, oBy, TRUE);
    PLog(k + ".back", State(oItem));
    SetLocalInt(oItem, "done", TRUE);
}
