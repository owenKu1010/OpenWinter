// Does resting restore an item's uses per day (cast spell property)? A bandit carries a ring with a
// 3-uses-per-day cast spell, spends all three, rests (ForceRest), and the remaining uses are read back.
// A second actor checks that plain time passing (no rest) does not give the uses back.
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

void Check(string sKey, object c)
{
    object it = GetLocalObject(c, "item");
    itemproperty ip = CastProp(it);
    PLogI(sKey + ".left", GetItemPropertyUsesPerDayRemaining(it, ip));
    PLogI(sKey + ".hp", GetCurrentHitPoints(c) == GetMaxHitPoints(c) ? -1 : GetCurrentHitPoints(c));
}

void RestNow(object c)
{
    ForceRest(c);
    DelayCommand(1.0, Check("afterrest", c));
}

void main()
{
    object rested = Actor(0.0);
    object idle = Actor(20.0);
    int i;
    for (i = 0; i < 2; i++)
    {
        object c = i == 0 ? rested : idle;
        object it = CreateItemOnObject("nw_it_mring021", c);
        SetLocalObject(c, "item", it);
        AddItemProperty(DURATION_TYPE_PERMANENT, ItemPropertyCastSpell(IP_CONST_CASTSPELL_LIGHT_1, IP_CONST_CASTSPELL_NUMUSES_3_USES_PER_DAY), it);
        itemproperty ip = CastProp(it);
        PLogI("fresh" + IntToString(i), GetItemPropertyUsesPerDayRemaining(it, ip));
        SetItemPropertyUsesPerDayRemaining(it, ip, 0);
        Check("spent" + IntToString(i), c);
    }
    DelayCommand(1.0, RestNow(rested));
    DelayCommand(1.5, Check("idle", idle));
    DelayCommand(4.0, PDone());
}
