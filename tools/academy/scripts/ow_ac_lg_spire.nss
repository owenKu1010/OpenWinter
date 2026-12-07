#include "ow_ac_lg_inc"
void main()
{
    if (!AcLegendCheck("Climb", ABILITY_STRENGTH, 15) || !AcLegendCheck("Climb", ABILITY_STRENGTH, 25)) { AcLegendSay("R_FAIL"); return; }
    AcLegendDone("highest_spire");
}
