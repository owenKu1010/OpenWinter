// A text in a strange tongue (decipher, check 15) and a document that can be forged.
#include "ow_ac_inc"
void main()
{
    object oPC = GetPCSpeaker();
    object oText = CreateItemOnObject("nw_it_book001", oPC, 1);
    object oDoc = CreateItemOnObject("nw_it_book002", oPC, 1);
    if (!GetIsObjectValid(oText) || !GetIsObjectValid(oDoc)) { AcSay("no books"); return; }
    SetLocalInt(oText, "OW_FOREIGN_DC", 15);
    SetLocalInt(oDoc, "OW_DOC", 1);
    AcSay("docs given");
}
