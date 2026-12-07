#include "ow_ac_lg_inc"
void main()
{
    if (!AcLegendCheck("Climb", ABILITY_STRENGTH, 12)) { AcLegendSay("R_FAIL"); return; }
    AcLegendDone("champions_crown");
}
