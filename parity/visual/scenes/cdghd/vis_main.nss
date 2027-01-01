#include "visual_inc"
// Boundary comparison: the same NPC at 4 and 5 HD, asleep and held.
object Spawn(float x, float y, string tag, int faction)
{
    object pc=GetFirstPC();
    vector v=GetPosition(pc);
    object o=CreateObject(OBJECT_TYPE_CREATURE,"nw_bandit001",Location(GetArea(pc),Vector(v.x+x,v.y+y,v.z),270.0),FALSE,tag);
    int i;
    for(i=5000;i<=5012;i++) SetEventScript(o,i,"");
    SetAILevel(o,AI_LEVEL_NORMAL);
    ChangeToStandardFaction(o,faction);
    return o;
}
void Report(object o,string phase)
{
    int held=FALSE;
    int asleep=FALSE;
    effect e=GetFirstEffect(o);
    while(GetIsEffectValid(e)) {
        if(GetEffectType(e)==EFFECT_TYPE_PARALYZE) held=TRUE;
        if(GetEffectType(e)==EFFECT_TYPE_SLEEP) asleep=TRUE;
        e=GetNextEffect(o);
    }
    WriteTimestampedLogEntry("VISUAL|note|"+GetTag(o)+"|"+phase+"|hd="+IntToString(GetHitDice(o))+"|held="+IntToString(held)+"|sleep="+IntToString(asleep)+"|hp="+IntToString(GetCurrentHitPoints(o))+"|dead="+IntToString(GetIsDead(o)));
}
void Trial(int hd,int sleep,float x)
{
    string tag="hd"+IntToString(hd)+"sleep"+IntToString(sleep);
    object v=Spawn(x,5.0,tag,STANDARD_FACTION_COMMONER);
    object a=Spawn(x,6.5,"attacker"+tag,STANDARD_FACTION_HOSTILE);
    int i;
    for(i=0;i<hd-1;i++) LevelUpHenchman(v,CLASS_TYPE_FIGHTER,TRUE);
    ApplyEffectToObject(DURATION_TYPE_PERMANENT,EffectTemporaryHitpoints(100),v);
    if(sleep) AssignCommand(a,ApplyEffectToObject(DURATION_TYPE_PERMANENT,EffectSleep(),v));
    else AssignCommand(a,ApplyEffectToObject(DURATION_TYPE_PERMANENT,EffectParalyze(),v));
    DelayCommand(1.0,Report(v,"before"));
    DelayCommand(1.2,AssignCommand(a,ActionAttack(v)));
    DelayCommand(4.5,Report(v,"after"));
    DelayCommand(4.6,DestroyObject(a));
}
void main()
{
    if(!GetIsPC(GetEnteringObject())) return;
    DelayCommand(1.0,Trial(4,FALSE,-6.0));
    DelayCommand(1.0,Trial(5,FALSE,-2.0));
    DelayCommand(1.0,Trial(4,TRUE,2.0));
    DelayCommand(1.0,Trial(5,TRUE,6.0));
    DelayCommand(7.0,VShot("result"));
    DelayCommand(8.0,VDone());
}
