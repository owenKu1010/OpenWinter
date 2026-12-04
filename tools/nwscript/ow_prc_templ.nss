// ow_prc_templ: request 400. Run by the engine for a player (OBJECT_SELF) under the classic rules, once PRC8's OnEnter
// is over, when the character was made with PRC templates (creature local string OW_PRC_TEMPLATE: templates.2da rows, ",").
// The engine clears the local after this script ran. Compile with PRC8's includes.
#include "prc_inc_template"

void main()
{
    object oPC = OBJECT_SELF;
    string sList = GetLocalString(oPC, "OW_PRC_TEMPLATE");
    while (sList != "")
    {
        int nComma = FindSubString(sList, ",");
        string sRow = nComma < 0 ? sList : GetStringLeft(sList, nComma);
        sList = nComma < 0 ? "" : GetStringRight(sList, GetStringLength(sList) - nComma - 1);
        if (sRow != "") ApplyTemplateToObject(StringToInt(sRow), oPC);
    }
    DeleteLocalString(oPC, "OW_PRC_TEMPLATE");
}
