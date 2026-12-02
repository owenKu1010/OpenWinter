// EffectKnockdown applied as instant (PRC's failed jump does this), temporary 3 s and permanent: how long is the
// creature down, is the effect still listed, and when can it walk again? Each creature is told to walk 10 m at the
// moment the effect lands; its position is logged every second.
#include "parity_inc"
#include "parity_time"
object A(){return GetObjectByTag("IK_A");}
object W(string tag,float y)
{
    object o=CreateObject(OBJECT_TYPE_CREATURE,"nw_bandit001",Location(A(),Vector(20.0,y,0.0),0.0),FALSE,tag);
    int e;for(e=5000;e<=5012;e++)SetEventScript(o,e,"");
    ChangeToStandardFaction(o,STANDARD_FACTION_MERCHANT);SetAILevel(o,AI_LEVEL_NORMAL);
    return o;
}
void Log(string tag,string k)
{
    object o=GetObjectByTag(tag);int n=0;int kd=0;
    effect e=GetFirstEffect(o);
    while(GetIsEffectValid(e)){n++;if(GetEffectType(e)==EFFECT_TYPE_KNOCKDOWN)kd++;e=GetNextEffect(o);}
    vector p=GetPosition(o);
    PLog(tag+"."+k,"x="+IntToString(FloatToInt(p.x*2.0))+" effects="+IntToString(n)+" kd="+IntToString(kd)+" cmd="+IntToString(GetCommandable(o))+" act="+IntToString(GetCurrentAction(o)));
}
void Hit(string tag,int dur,float f=3.0)
{
    object o=GetObjectByTag(tag);
    ApplyEffectToObject(dur,EffectKnockdown(),o,f);
    AssignCommand(o,ActionMoveToLocation(Location(A(),Vector(30.0,GetPosition(o).y,0.0),0.0)));
}
void Series(string tag)
{
    int i;for(i=0;i<=18;i++)DelayCommand(5.5+IntToFloat(i)*0.5,Log(tag,(i<10?"0":"")+IntToString(i)));
    DelayCommand(30.0,Log(tag,"late"));
}
void Setup(){W("INST0",26.0);W("INST6",30.0);W("TEMP6",34.0);W("INST",10.0);W("TEMP",14.0);W("PERM",18.0);W("FREE",22.0);}
void main()
{
    PStart();
    DelayCommand(1.0,Setup());
    DelayCommand(5.0,Hit("INST",DURATION_TYPE_INSTANT));
    DelayCommand(5.0,Hit("TEMP",DURATION_TYPE_TEMPORARY));
    DelayCommand(5.0,Hit("PERM",DURATION_TYPE_PERMANENT));
    DelayCommand(5.0,AssignCommand(GetObjectByTag("FREE"),ActionMoveToLocation(Location(A(),Vector(30.0,22.0,0.0),0.0))));
    DelayCommand(5.0,Hit("INST0",DURATION_TYPE_INSTANT,0.0));DelayCommand(5.0,Hit("INST6",DURATION_TYPE_INSTANT,6.0));DelayCommand(5.0,Hit("TEMP6",DURATION_TYPE_TEMPORARY,6.0));
    Series("INST0");Series("INST6");Series("TEMP6");Series("INST");Series("TEMP");Series("PERM");Series("FREE");
    DelayCommand(36.0,PDone());
}
