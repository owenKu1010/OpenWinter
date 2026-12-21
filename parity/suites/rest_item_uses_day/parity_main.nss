// Does an item's uses per day come back with a new day (calendar day rollover) without a rest?
// A bandit spends its 3 uses at 13:00 on day 1; the calendar is moved to day 2 and the uses are read again.
#include "parity_inc"

object Actor(float fX)
{
    object c = CreateObject(OBJECT_TYPE_CREATURE, "nw_bandit001", PCentre(fX, 0.0));
    int i;
    for (i = 5000; i <= 5013; i++) SetEventScript(c, i, "");
    SetAILevel(c, AI_LEVEL_NORMAL);
    SetPlotFlag(c, TRUE);
    return c;
}

itemproperty CastProp(object it)
{
    itemproperty ip = GetFirstItemProperty(it);
    while (GetIsItemPropertyValid(ip) && GetItemPropertyType(ip) != ITEM_PROPERTY_CAST_SPELL) ip = GetNextItemProperty(it);
    return ip;
}

void Read(string sKey, object c)
{
    object it = GetLocalObject(c, "item");
    PLogI(sKey + ".left", GetItemPropertyUsesPerDayRemaining(it, CastProp(it)));
}

void NextDay()
{
    PLog("before", IntToString(GetCalendarDay()) + " " + IntToString(GetTimeHour()) + ":" + IntToString(GetTimeMinute()));
    SetCalendar(GetCalendarYear(), GetCalendarMonth(), GetCalendarDay() + 1);
    PLog("after", IntToString(GetCalendarDay()) + " " + IntToString(GetTimeHour()) + ":" + IntToString(GetTimeMinute()));
}

void Dawn()
{
    SetTime(6, 0, 0, 0);
    PLog("dawn", IntToString(GetCalendarDay()) + " " + IntToString(GetTimeHour()) + ":" + IntToString(GetTimeMinute()));
}

void Spend(object c)
{
    object it = GetLocalObject(c, "item");
    SetItemPropertyUsesPerDayRemaining(it, CastProp(it), 0);
    Read("spent", c);
}

void main()
{
    object c = Actor(0.0);
    object it = CreateItemOnObject("nw_it_mring021", c);
    SetLocalObject(c, "item", it);
    AddItemProperty(DURATION_TYPE_PERMANENT, ItemPropertyCastSpell(IP_CONST_CASTSPELL_LIGHT_1, IP_CONST_CASTSPELL_NUMUSES_3_USES_PER_DAY), it);
    PLogI("fresh", GetItemPropertyUsesPerDayRemaining(it, CastProp(it)));
    DelayCommand(1.0, Spend(c));
    DelayCommand(1.5, NextDay());
    DelayCommand(1.6, Read("afterday", c));
    DelayCommand(2.0, Dawn());
    DelayCommand(2.6, Read("afterdawn", c));
    DelayCommand(4.0, PDone());
}
