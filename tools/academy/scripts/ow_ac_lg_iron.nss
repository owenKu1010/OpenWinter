#include "ow_ac_lg_inc"
void main()
{
    if (!AcLegendCheck("OpenLock", ABILITY_DEXTERITY, 15)) { AcLegendSay("R_FAIL"); return; }
    AcLegendDone("iron_wyrm");
}
