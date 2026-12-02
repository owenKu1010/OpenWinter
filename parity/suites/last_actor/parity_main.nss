// GetLastUsedBy, GetLastOpenedBy, GetLastClosedBy, GetLastLocked, GetLastUnlocked, GetPlaceableLastClickedBy and
// GetLastDisturbed read outside any event of the object (AssignCommand): do they keep the last actor, and which actions
// count as a use? A door is opened by A, closed by B, locked by C, unlocked by D. A useable placeable is used by A, a
// chest is opened by A (ActionInteractObject / ActionOpenDoor as a chest) and by B.
#include "parity_inc"
#include "parity_time"
object A(){return GetObjectByTag("LA_A");}
object W(string tag,float x,float y)
{
    object o=CreateObject(OBJECT_TYPE_CREATURE,"nw_bandit001",Location(A(),Vector(x,y,0.0),90.0),FALSE,tag);
    int e;for(e=5000;e<=5012;e++)SetEventScript(o,e,"");
    ChangeToStandardFaction(o,STANDARD_FACTION_MERCHANT);SetAILevel(o,AI_LEVEL_NORMAL);SetPlotFlag(o,TRUE);
    return o;
}
void Log(string k)
{
    string s="used="+GetTag(GetLastUsedBy())+" opened="+GetTag(GetLastOpenedBy())+" closed="+GetTag(GetLastClosedBy())
        +" locked="+GetTag(GetLastLocked())+" unlocked="+GetTag(GetLastUnlocked())+" plc="+GetTag(GetPlaceableLastClickedBy())
        +" disturbed="+GetTag(GetLastDisturbed());
    PLog(GetTag(OBJECT_SELF)+"."+k,s+" | open="+IntToString(GetIsOpen(OBJECT_SELF))+" lock="+IntToString(GetLocked(OBJECT_SELF)));
}
void At(float t,string tag,string k){DelayCommand(t,AssignCommand(GetObjectByTag(tag),Log(k)));}
void Open(string w,string t){AssignCommand(GetObjectByTag(w),ActionOpenDoor(GetObjectByTag(t)));}
void Close(string w,string t){AssignCommand(GetObjectByTag(w),ActionCloseDoor(GetObjectByTag(t)));}
void Use(string w,string t){AssignCommand(GetObjectByTag(w),ActionInteractObject(GetObjectByTag(t)));}
void Lock(string w,string t){AssignCommand(GetObjectByTag(w),ActionLockObject(GetObjectByTag(t)));}
void Unlock(string w,string t){AssignCommand(GetObjectByTag(w),ActionUnlockObject(GetObjectByTag(t)));}
object P(string resref,string tag,float x){object o=CreateObject(OBJECT_TYPE_PLACEABLE,resref,Location(A(),Vector(x,20.0,0.0),270.0),FALSE,tag);return o;}
void Setup()
{
    W("A",30.0,52.0);W("B",31.0,52.0);W("C",29.0,52.0);W("D",28.0,52.0);
    W("PA",20.0,18.0);W("PB",21.0,18.0);W("CA",40.0,18.0);W("CB",41.0,18.0);
    SetUseableFlag(P("plc_lever","LEVER",20.0),TRUE);P("plc_chest1","CHEST",40.0);
}
void main()
{
    PStart();
    DelayCommand(1.0,Setup());
    At(4.0,"DR","0start");At(4.0,"LEVER","0start");At(4.0,"CHEST","0start");
    DelayCommand(5.0,Open("A","DR"));At(11.0,"DR","1open");
    DelayCommand(12.0,Close("B","DR"));At(18.0,"DR","2close");
    DelayCommand(19.0,Lock("C","DR"));At(27.0,"DR","3lock");
    DelayCommand(28.0,Unlock("D","DR"));At(36.0,"DR","4unlock");
    DelayCommand(37.0,Use("B","DR"));At(43.0,"DR","5interact");
    DelayCommand(5.0,Use("PA","LEVER"));At(11.0,"LEVER","1use");
    DelayCommand(12.0,Use("PB","LEVER"));At(18.0,"LEVER","2use");
    DelayCommand(5.0,Use("CA","CHEST"));At(11.0,"CHEST","1use");
    DelayCommand(12.0,Use("CB","CHEST"));At(18.0,"CHEST","2use");
    DelayCommand(19.0,Open("CA","CHEST"));At(25.0,"CHEST","3open");
    DelayCommand(26.0,Close("CB","CHEST"));At(32.0,"CHEST","4close");
    DelayCommand(46.0,PDone());
}
