// Does a master's failed attempt to open a locked object reach its associates as an associate shout
// (ASSOCIATE_COMMAND_MASTERFAILEDLOCKPICK, -6, measured through the associate's OnConversation)?
// Rows (each master has its own henchman standing beside it and its own locked target):
//   a  ActionOpenDoor on a locked door (DC 50)
//   b  ActionInteractObject on a locked chest (DC 50)
//   c  ActionUseSkill(SKILL_OPEN_LOCK) on a locked chest (DC 50; master Open Lock 10 -> fails)
//   d  ActionUseSkill(SKILL_OPEN_LOCK) on an easy locked chest (DC 2; master Open Lock 10 -> opens)
//   e  ActionOpenDoor on an unlocked door (control)
#include "parity_inc"

void State(string k, object m, object t);

object Area() { return GetObjectByTag("PARITY_AREA"); }
location L(float x, float y) { return Location(Area(), Vector(x, y, 0.0), 0.0); }

object Spawn(string res, string tag, float x, float y)
{
    object o = CreateObject(OBJECT_TYPE_CREATURE, res, L(x, y), FALSE, tag);
    SetAILevel(o, AI_LEVEL_NORMAL);
    return o;
}

void Act(string k, object m, object t, int mode)
{
    if (mode == 0) AssignCommand(m, ActionOpenDoor(t));
    else if (mode == 1) AssignCommand(m, ActionInteractObject(t));
    else AssignCommand(m, ActionUseSkill(SKILL_OPEN_LOCK, t));
    DelayCommand(2.0, State(k, m, t));
}

void State(string k, object m, object t)
{
    PLogI("state." + k + ".open", GetIsOpen(t));
    PLogI("state." + k + ".locked", GetLocked(t));
    PLogI("state." + k + ".master.action", GetCurrentAction(m));
    PLogI("state." + k + ".hen.action", GetCurrentAction(GetMaster(GetObjectByTag(k + "_HEN"))));
}

void main()
{
    string tags = "abcde";
    int i;
    for (i = 0; i < 5; i++)
    {
        string k = GetSubString(tags, i, 1);
        float y = 6.0 + 4.0 * i;
        object t;
        if (k == "a") t = GetObjectByTag("A_DOOR");
        else if (k == "b") t = GetObjectByTag("B_CHEST");
        else if (k == "c") t = GetObjectByTag("C_CHEST");
        else if (k == "d") t = GetObjectByTag("D_CHEST");
        else t = GetObjectByTag("E_DOOR");
        object m = Spawn("alk_master", k + "_MAS", 8.0, y);
        object h = Spawn("alk_hen", k + "_HEN", 6.0, y);
        AddHenchman(m, h);
        SetAssociateListenPatterns(h);
        PLogI("rank." + k, GetSkillRank(SKILL_OPEN_LOCK, m));
        int mode = k == "c" || k == "d" ? 2 : (k == "b" ? 1 : 0);
        DelayCommand(2.0, Act(k, m, t, mode));
    }
    DelayCommand(8.0, PDone());
}
