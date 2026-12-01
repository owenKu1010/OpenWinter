// Spells LevelUpHenchman prepares for the classes that memorize. Each creature starts at level 1 with nothing
// prepared and is levelled to 12 with its own package; after every level each spell level's prepared spells are logged
// by id with how many, then how many are ready. "noready" levels a cleric with bReadyAllSpells FALSE. "kept" replaces
// its whole first-level list with two spells of its own before level 4; they stay.
// Not matched (left out): the order of the slots; which of its spells a wizard repeats (the original picks at random,
// so only which spells it has are logged); the slots an ability point taken at that very level adds (level 8), which
// the original fills a level later.
#include "parity_inc"

void Up(string sKey, object o, int nClass, int bReady)
{
    int r = LevelUpHenchman(o, nClass, bReady, nClass);
    int l;
    for (l = 0; l < 10; l++)
    {
        int n = GetMemorizedSpellCountByLevel(o, nClass, l);
        if (n == 0 || r == 8) continue;
        string s = "";
        int nReady = 0;
        int nSpell;
        int i;
        for (i = 0; i < n; i++) if (GetMemorizedSpellReady(o, nClass, l, i) == 1) nReady++;
        for (nSpell = 0; nSpell < 560; nSpell++)
        {
            int k = 0;
            for (i = 0; i < n; i++) if (GetMemorizedSpellId(o, nClass, l, i) == nSpell) k++;
            if (k > 0) s += " " + IntToString(nSpell) + (nClass == CLASS_TYPE_WIZARD ? "" : "x" + IntToString(k));
        }
        PLog(sKey + "." + IntToString(r) + ".mem" + IntToString(l), s);
        PLogI(sKey + "." + IntToString(r) + ".ready" + IntToString(l), nReady);
    }
    if (sKey == "kept" && r == 3)
    {
        for (l = 0; l < GetMemorizedSpellCountByLevel(o, nClass, 1); l++)
            SetMemorizedSpell(o, nClass, 1, l, l == 0 ? SPELL_DOOM : SPELL_SANCTUARY, TRUE);
    }
}

void Run(string sKey, string sRes, int nClass, int bReady, float fX)
{
    object o = CreateObject(OBJECT_TYPE_CREATURE, sRes, PCentre(fX, 0.0));
    int i;
    for (i = 5000; i <= 5012; i++) SetEventScript(o, i, "");
    if (nClass == CLASS_TYPE_PALADIN)
    {
        AdjustAlignment(o, ALIGNMENT_LAWFUL, 100, FALSE);
        AdjustAlignment(o, ALIGNMENT_GOOD, 100, FALSE);
    }
    else
    {
        AdjustAlignment(o, ALIGNMENT_LAWFUL, 50 - GetLawChaosValue(o), FALSE);
        AdjustAlignment(o, ALIGNMENT_GOOD, 50 - GetGoodEvilValue(o), FALSE);
    }
    SetXP(o, 1000000);
    for (i = 2; i <= 12; i++) DelayCommand(0.1 * IntToFloat(i), Up(sKey, o, nClass, bReady));
}

void main()
{
    DelayCommand(0.5, Run("cler", "pm_cler", CLASS_TYPE_CLERIC, TRUE, -5.0));
    DelayCommand(0.5, Run("drui", "pm_drui", CLASS_TYPE_DRUID, TRUE, -3.0));
    DelayCommand(0.5, Run("pala", "pm_pala", CLASS_TYPE_PALADIN, TRUE, -1.0));
    DelayCommand(0.5, Run("rang", "pm_rang", CLASS_TYPE_RANGER, TRUE, 1.0));
    DelayCommand(0.5, Run("wiz", "pm_wiz", CLASS_TYPE_WIZARD, TRUE, 3.0));
    DelayCommand(0.5, Run("noready", "pm_cler", CLASS_TYPE_CLERIC, FALSE, 5.0));
    DelayCommand(0.5, Run("kept", "pm_cler", CLASS_TYPE_CLERIC, TRUE, 0.0));
    DelayCommand(5.0, PDone());
}
