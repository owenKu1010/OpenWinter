// Breathstealer (DrM, rogue, feat 29122): how many sneak attack dice to give up against a dragon to delay its breath. Each use: 0, 2, 4, 6, 0.
#include "ow_inc"
void main()
{
    object oMe = OBJECT_SELF;
    int nDice = OW_BreathStealDice(oMe) + 2;
    if (nDice > 6) nDice = 0;
    OW_BreathStealDice(oMe, nDice);
    SendMessageToPC(oMe, nDice == 0 ? "喷吐小偷：关闭。" : "喷吐小偷：偷袭龙时牺牲" + IntToString(nDice) + "个偷袭骰。");
}
