// Spiritual Connection (CC, ranger, feat 29068): speak with animals and plants, 1 minute a ranger level; used on one, it answers at once.
#include "ow_inc"
void ZhDone(object oMe)
{
    DeleteLocalInt(oMe, "OW_TALK_ANIMALS");
    DeleteLocalInt(oMe, "OW_TALK_PLANTS");
    SendMessageToPC(oMe, "与动植物交谈的能力结束了。");
}

void main()
{
    object oMe = OBJECT_SELF, oT = GetSpellTargetObject();
    int nLevel = GetLevelByClass(CLASS_TYPE_RANGER, oMe);
    if (nLevel < 1) nLevel = 1;
    SetLocalInt(oMe, "OW_TALK_ANIMALS", 1);
    SetLocalInt(oMe, "OW_TALK_PLANTS", 1);
    DelayCommand(TurnsToSeconds(nLevel), ZhDone(oMe));
    if (!GetIsObjectValid(oT) || oT == oMe) { SendMessageToPC(oMe, "你现在能与动物和植物交谈。对着动物或植物再用一次可以询问。"); return; }
    int i;
    int bAny = FALSE;
    for (i = 1; i <= 5; i++)
    {
        string s = OW_NatureTalk(oMe, oT, i);
        if (s != "") { SendMessageToPC(oMe, GetName(oT) + "：" + s); bAny = TRUE; }
    }
    if (!bAny) SendMessageToPC(oMe, "它没法回答你。");
}
