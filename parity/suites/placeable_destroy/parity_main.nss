// What a bashed-open container leaves behind: which placeables exist after a chest is destroyed by damage,
// their tag, name, appearance and whether they hold the item. The original leaves a LootBag1 (placeables.2da 13)
// called "Remains" (TLK 40108) whatever the container was; a placeable's BodyBag byte is not consulted.
#include "parity_inc"

void Report(string k)
{
    object o = GetFirstObjectInArea(GetObjectByTag("PARITY_AREA"));
    int n = 0;
    while (GetIsObjectValid(o))
    {
        if (GetObjectType(o) == OBJECT_TYPE_PLACEABLE && GetTag(o) != "PD_CHEST" && GetTag(o) != "PD_ARM" && GetTag(o) != "PD_BARREL" && GetTag(o) != "PD_EMPTY")
        {
            n++;
            PLog(k + ".p" + IntToString(n), GetTag(o) + ":" + GetName(o) + ":" + IntToString(GetAppearanceType(o)) + ":" + IntToString(GetIsObjectValid(GetFirstItemInInventory(o))));
        }
        o = GetNextObjectInArea(GetObjectByTag("PARITY_AREA"));
    }
    PLogI(k + ".n", n);
}

object Bash(string res, string tag, float x, float y, string item)
{
    object p = CreateObject(OBJECT_TYPE_PLACEABLE, res, PCentre(x, y), FALSE, tag);
    if (item != "") CreateItemOnObject(item, p);
    ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDamage(GetCurrentHitPoints(p) + 5), p);
    return p;
}

void main()
{
    Bash("plc_chest1", "PD_CHEST", 0.0, 0.0, "nw_it_mpotion001");
    Bash("plc_armoire", "PD_ARM", 5.0, 0.0, "nw_it_mpotion002");
    Bash("plc_barrel", "PD_BARREL", 10.0, 0.0, "nw_it_mpotion003");
    Bash("plc_chest2", "PD_EMPTY", 15.0, 0.0, "");
    DelayCommand(6.0, Report("bag"));
    DelayCommand(6.5, PDone());
}
