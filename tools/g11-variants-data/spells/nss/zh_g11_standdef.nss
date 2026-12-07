// Stand Fast (City, paladin 5), second half: immediate; add divine grace (Charisma) to the rolls that resist bull rush, disarm,
// grapple, sunder and trip - only when defending - until the next turn.
#include "ow_inc"
void ZhEnd(object oMe) { OW_Revoke(oMe, "g11standfast/"); }

void main()
{
    object oMe = OBJECT_SELF;
    int nCha = GetAbilityModifier(ABILITY_CHARISMA, oMe);
    if (nCha < 1) { SendMessageToPC(oMe, "魅力调整值不足，没有加值。"); return; }
    OW_Revoke(oMe, "g11standfast/");
    OW_Grant(oMe, "g11standfast/1", "Resist:BullRush", "untyped", nCha);
    OW_Grant(oMe, "g11standfast/2", "Resist:Disarm", "untyped", nCha);
    OW_Grant(oMe, "g11standfast/3", "Resist:Grapple", "untyped", nCha);
    OW_Grant(oMe, "g11standfast/4", "Resist:Sunder", "untyped", nCha);
    OW_Grant(oMe, "g11standfast/5", "Resist:Trip", "untyped", nCha);
    DelayCommand(6.0, ZhEnd(oMe));
}
