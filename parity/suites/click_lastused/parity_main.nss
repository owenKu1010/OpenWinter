// GetLastUsedBy in an OnClick script (PRC's mansion exit asks it there). A walker W_* goes through an open door (with
// and without a destination) that another creature, OPENER_*, opened; and into a transition trigger.
#include "parity_inc"
#include "parity_time"
object A(){return GetObjectByTag("CL_A");}
object W(string tag,float x,float y)
{
    object o=CreateObject(OBJECT_TYPE_CREATURE,"nw_bandit001",Location(A(),Vector(x,y,0.0),90.0),FALSE,tag);
    int e;for(e=5000;e<=5012;e++)SetEventScript(o,e,"");
    ChangeToStandardFaction(o,STANDARD_FACTION_MERCHANT);SetAILevel(o,AI_LEVEL_NORMAL);SetPlotFlag(o,TRUE);
    return o;
}
void Setup()
{
    W("W_TR",60.0,26.0);W("W_DR_LINK",30.0,49.0);W("W_DR_FREE",50.0,49.0);
    AssignCommand(W("OPENER_LINK",30.0,52.0),ActionOpenDoor(GetObjectByTag("DR_LINK")));
    AssignCommand(W("OPENER_FREE",50.0,52.0),ActionOpenDoor(GetObjectByTag("DR_FREE")));
}
void Away(string t){object o=GetObjectByTag(t);AssignCommand(o,ClearAllActions());AssignCommand(o,ActionMoveToLocation(Location(A(),Vector(10.0,20.0,0.0),0.0)));}
void Go(string k){AssignCommand(GetObjectByTag("W_"+k),ActionMoveToObject(GetObjectByTag(k),FALSE,0.1));}
void Read(string k)
{
    PLogI(k+".done",GetLocalInt(GetObjectByTag(k),"DONE"));
    PLogI(k+".open",GetIsOpen(GetObjectByTag(k)));
}
void main()
{
    PStart();
    DelayCommand(1.0,Setup());
    DelayCommand(7.0,Away("OPENER_LINK"));DelayCommand(7.0,Away("OPENER_FREE"));
    DelayCommand(12.0,Go("TR"));DelayCommand(12.0,Go("DR_LINK"));DelayCommand(12.0,Go("DR_FREE"));
    DelayCommand(28.0,Read("TR"));DelayCommand(28.0,Read("DR_LINK"));DelayCommand(28.0,Read("DR_FREE"));
    DelayCommand(29.0,PDone());
}
