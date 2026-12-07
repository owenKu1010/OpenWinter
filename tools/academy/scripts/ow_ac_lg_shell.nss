#include "ow_ac_lg_inc"
// The shell: a 1 on a d6 and it is gone before it is touched (the book's rule; a script location rolls it itself).
void main()
{
    if (d6() == 1) { AcLog("legend olidammara_shell gone"); AcLegendSay("R_GONE"); return; }
    AcLegendDone("olidammara_shell");
}
