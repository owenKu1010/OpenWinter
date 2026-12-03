// Whether LevelUpHenchman asks a creature that is not a player for experience, and what it does to its experience.
#include "parity_inc"

void Read(string sKey, object o)
{
    PLogI(sKey + ".hd", GetHitDice(o));
    PLogI(sKey + ".xp", GetXP(o));
}

object Make(string sTag, float fX)
{
    return CreateObject(OBJECT_TYPE_CREATURE, "nw_bandit001", PCentre(fX), FALSE, sTag);
}

void main()
{
    object oA = Make("a", 2.0);
    Read("a.start", oA);
    int i;
    for (i = 0; i < 4; i++)
    {
        PLogI("a.up" + IntToString(i), LevelUpHenchman(oA));
        Read("a.after" + IntToString(i), oA);
    }

    // A package class, no experience at all.
    object oB = Make("b", 4.0);
    PLogI("b.up", LevelUpHenchman(oB, CLASS_TYPE_ROGUE, FALSE, PACKAGE_ROGUE));
    Read("b.after", oB);

    // Experience below what the next level asks for.
    object oC = Make("c", 6.0);
    SetXP(oC, 10);
    PLogI("c.up", LevelUpHenchman(oC, CLASS_TYPE_ROGUE, FALSE, PACKAGE_ROGUE));
    PLogI("c.up2", LevelUpHenchman(oC, CLASS_TYPE_ROGUE, FALSE, PACKAGE_ROGUE));
    Read("c.after", oC);

    // How far it goes with no experience.
    object oD = Make("d", 8.0);
    int nLast = 0;
    for (i = 0; i < 45; i++)
    {
        int n = LevelUpHenchman(oD, CLASS_TYPE_FIGHTER, FALSE, PACKAGE_FIGHTER);
        if (n == 0) break;
        nLast = n;
    }
    PLogI("d.last", nLast);
    Read("d.after", oD);
    PDone();
}
