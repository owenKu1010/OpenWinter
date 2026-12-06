// What becomes of a dead creature's gold: from its blueprint or given by a script, on a lootable body and on an
// ordinary one, alone and with a droppable item beside it (a module's gold pouch turns into gold as the creature
// spawns, so its bandits carry gold and nothing droppable).
#include "parity_inc"

object Area() { return GetObjectByTag("PARITY_AREA"); }

void Watch(object c, string tag, float t)
{
    if (GetLocalInt(GetModule(), "gone." + tag)) return;
    if (!GetIsObjectValid(c))
    {
        SetLocalInt(GetModule(), "gone." + tag, 1);
        SetLocalFloat(GetModule(), "goneat." + tag, t);
    }
}

// What is near where the body lay: placeables, the items in them (gold as its amount), and the body's own inventory.
void Look(string tag)
{
    object body = GetLocalObject(GetModule(), "body." + tag);
    location l = GetLocalLocation(GetModule(), "at." + tag);
    PLogI(tag + ".bodyvalid", GetIsObjectValid(body));
    if (GetIsObjectValid(body))
    {
        PLogI(tag + ".bodygold", GetGold(body));
        string held = "";
        object it = GetFirstItemInInventory(body);
        while (GetIsObjectValid(it)) { held += GetResRef(it) + "x" + IntToString(GetItemStackSize(it)) + " "; it = GetNextItemInInventory(body); }
        PLog(tag + ".bodyinv", held);
    }
    object o = GetFirstObjectInArea(Area());
    int n = 0;
    string found = "";
    while (GetIsObjectValid(o))
    {
        if (GetObjectType(o) == OBJECT_TYPE_PLACEABLE && GetDistanceBetweenLocations(GetLocation(o), l) < 1.5)
        {
            n++;
            object it = GetFirstItemInInventory(o);
            while (GetIsObjectValid(it))
            {
                found += IntToString(GetBaseItemType(it)) + ":" + GetResRef(it) + "x" + IntToString(GetItemStackSize(it)) + " ";
                it = GetNextItemInInventory(o);
            }
        }
        if (GetObjectType(o) == OBJECT_TYPE_ITEM && GetDistanceBetweenLocations(GetLocation(o), l) < 1.5)
            found += "ground:" + GetResRef(o) + "x" + IntToString(GetItemStackSize(o)) + " ";
        o = GetNextObjectInArea(Area());
    }
    PLogI(tag + ".bags", n);
    PLog(tag + ".bag", found);
}

void Kill(object c, string tag)
{
    PLogI(tag + ".gold", GetGold(c));
    PLogI(tag + ".lootable", GetLootable(c));
    SetLocalObject(GetModule(), "body." + tag, c);
    SetLocalLocation(GetModule(), "at." + tag, GetLocation(c));
    ApplyEffectToObject(DURATION_TYPE_INSTANT, EffectDeath(), c);
    float t;
    for (t = 0.5; t <= 20.0; t += 0.5) DelayCommand(t, Watch(c, tag, t));
    DelayCommand(3.0, Look(tag + "@3"));
    DelayCommand(3.0, SetLocalObject(GetModule(), "body." + tag + "@3", c));
    DelayCommand(3.0, SetLocalLocation(GetModule(), "at." + tag + "@3", GetLocation(c)));
}

void Report(string tags)
{
    while (tags != "")
    {
        int p = FindSubString(tags, " ");
        string tag = GetStringLeft(tags, p);
        tags = GetSubString(tags, p + 1, 1000);
        if (GetLocalInt(GetModule(), "gone." + tag)) PLogF(tag + ".gone", GetLocalFloat(GetModule(), "goneat." + tag), 0.6);
        else PLog(tag + ".gone", "never");
        Look(tag);
    }
    PDone();
}

object Spawn(string res, string tag, float x, float y)
{
    return CreateObject(OBJECT_TYPE_CREATURE, res, PCentre(x, y), FALSE, "CG_" + tag);
}

void main()
{
    Kill(Spawn("cg_loot", "loot", 0.0, 0.0), "loot");
    Kill(Spawn("cg_plain", "plain", 6.0, 0.0), "plain");
    object g = Spawn("cg_none", "given", 12.0, 0.0);
    GiveGoldToCreature(g, 7);
    Kill(g, "given");
    object gp = Spawn("cg_plain", "givenplain", 18.0, 0.0);
    GiveGoldToCreature(gp, 7);
    Kill(gp, "givenplain");
    object i = Spawn("cg_loot", "lootitem", 0.0, 8.0);
    SetDroppableFlag(CreateItemOnObject("nw_it_mpotion001", i), TRUE);
    Kill(i, "lootitem");
    object pi = Spawn("cg_plain", "plainitem", 6.0, 8.0);
    SetDroppableFlag(CreateItemOnObject("nw_it_mpotion001", pi), TRUE);
    Kill(pi, "plainitem");
    object u = Spawn("cg_loot", "lootundrop", 12.0, 8.0);
    SetDroppableFlag(CreateItemOnObject("nw_it_mpotion001", u), FALSE);
    Kill(u, "lootundrop");
    DelayCommand(22.0, Report("loot plain given givenplain lootitem plainitem lootundrop "));
}
