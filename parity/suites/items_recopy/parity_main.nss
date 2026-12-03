// Starts items_recopy: a creature gets a beige cloak; ir_acq replaces it. Later its inventory is listed.
#include "parity_inc"

void List(string sKey)
{
    object o = GetObjectByTag("holder");
    int n = 0;
    object oItem = GetFirstItemInInventory(o);
    while (GetIsObjectValid(oItem))
    {
        if (GetBaseItemType(oItem) == BASE_ITEM_CLOAK) n++;
        oItem = GetNextItemInInventory(o);
    }
    PLogI(sKey + ".cloaks", n);
    PLogI(sKey + ".events", GetLocalInt(GetModule(), "events"));
    PLogI(sKey + ".runs", GetLocalInt(GetModule(), "runs"));
}

void Beige(object oCloak)
{
    CopyItemAndModify(oCloak, ITEM_APPR_TYPE_ARMOR_COLOR, ITEM_APPR_ARMOR_COLOR_CLOTH1, 0, TRUE);
    DestroyObject(oCloak);
}

void Give()
{
    object o = CreateObject(OBJECT_TYPE_CREATURE, "nw_commale", PCentre(), FALSE, "holder");
    object oCloak = CreateItemOnObject("nw_maarcl056", o);
    DelayCommand(1.0, Beige(oCloak));
}

void main()
{
    DelayCommand(1.0, Give());
    DelayCommand(8.0, List("after"));
    DelayCommand(9.0, PDone());
}
