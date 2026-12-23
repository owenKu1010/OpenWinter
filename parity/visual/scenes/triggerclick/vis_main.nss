#include "visual_inc"
// Generic (non-transition) triggers: one with OnClick, cursor 3 and a 7 m highlight height (west), one with OnClick
// and cursor 0 (north), one plain (south). Hover and click each (the pc stands 6 m away: does the original run
// OnClick at once or walk up first?), then hold the highlight key. Seen from above.
void Log(string s) { WriteTimestampedLogEntry("VISUAL|" + s); }
void Note(string s, string tag)
{
    object p = GetFirstPC(); vector v = GetPosition(p);
    WriteTimestampedLogEntry("VISUAL|note|" + s + "|" + tag + "|" + FloatToString(v.x, 0, 2) + "," + FloatToString(v.y, 0, 2) + "|act=" + IntToString(GetCurrentAction(p)));
}
void Probe(float t, string sPoint, string sShot)
{
    DelayCommand(t, Log("hover|" + sPoint));
    DelayCommand(t, Log("wall|1.5|shot|" + sShot));
}
void ClickProbe(float t, string sPoint, string sTag, string sShot)
{
    DelayCommand(t, Log("hover|" + sPoint));
    DelayCommand(t, Note("before", sTag));
    DelayCommand(t + 0.5, Log("click|" + sPoint));
    DelayCommand(t + 0.7, Note("after02", sTag));
    DelayCommand(t + 1.2, Note("after07", sTag));
    DelayCommand(t + 2.0, Note("after15", sTag));
    DelayCommand(t + 2.6, Log("wall|1.0|shot|" + sShot));
}
void main()
{
    object oPC = GetEnteringObject();
    if (!GetIsPC(oPC)) return;
    SetPlotFlag(oPC, TRUE);
    DelayCommand(1.0, VCamera(oPC, 90.0, 18.0, 1.0));
    Probe(3.0, "0.03,0.5", "none");
    Probe(6.0, "0.28,0.5", "west_hover");
    ClickProbe(9.5, "0.28,0.5", "west", "west_click");
    Probe(14.0, "0.5,0.2", "north_hover");
    ClickProbe(17.5, "0.5,0.2", "north", "north_click");
    Probe(22.0, "0.5,0.8", "south_hover");
    ClickProbe(25.5, "0.5,0.8", "south", "south_click");
    DelayCommand(31.0, Log("hover|0.03,0.5"));
    DelayCommand(31.0, Log("key|9|down"));
    DelayCommand(31.0, Log("wall|1.5|shot|tab"));
    DelayCommand(34.0, Log("key|9|up"));
    DelayCommand(35.0, VDone());
}
