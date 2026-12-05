// ow_prc_ttest: request 400. Run by the engine on a throwaway creature (OBJECT_SELF: the race, alignment and class chosen so
// far at classic character creation) to ask PRC8 whether a template can be taken: ApplyTemplateToObject(row, creature, FALSE).
// In: int local OW_PRC_TROW (templates.2da row). Out: int local OW_PRC_TOK (1 can, 0 can't); a script may also set the
// string local OW_PRC_TWHY (why not), which the creation screen shows. The creature is destroyed by the engine afterwards.
// Compile with PRC8's includes.
#include "prc_inc_template"

void main()
{
    object oSelf = OBJECT_SELF;
    SetLocalInt(oSelf, "OW_PRC_TOK", ApplyTemplateToObject(GetLocalInt(oSelf, "OW_PRC_TROW"), oSelf, FALSE) ? 1 : 0);
}
