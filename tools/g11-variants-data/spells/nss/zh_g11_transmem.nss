// Transmutable Memory (UA, transmuter, feat 28540): swaps prepared spells, once a day.
#include "ow_inc"
void main()
{
    if (!OW_TransmuteMemory(OBJECT_SELF)) SendMessageToPC(OBJECT_SELF, "现在没有可以转换的已准备法术。");
}
