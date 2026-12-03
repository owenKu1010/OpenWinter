#include "ow_inc"
#include "ow_ac_inc"
void main()
{
    AcXP(200000);
    AcGold(100000);
    // The spell is in the spell table once the hak carries its row; the crystal ball is part of the material pack.
    string sRow = Get2DAString("spells", "Label", 20218);
    if (sRow == "") sRow = "none";
    AcSay("genesis spell row 20218 " + sRow);
}
