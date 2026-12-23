#include "visual_inc"
// One trial at a time: reset the player to (20,20), click ONE point, then sample position/action for 6 s.
// TC_E (east, 6 m away): generic trigger with OnClick, cursor 3. TC_N (north): generic trigger with OnClick, cursor 0.
// TC_W (west): generic trigger, no script. Trial D is a ground click beyond TC_E (walking across it).
void Log(string s) { WriteTimestampedLogEntry("VISUAL|" + s); }
void Pos(string tag)
{
    object p = GetFirstPC(); vector v = GetPosition(p);
    WriteTimestampedLogEntry("VISUAL|note|" + tag + "|" + FloatToString(v.x, 0, 2) + "," + FloatToString(v.y, 0, 2) + "|act=" + IntToString(GetCurrentAction(p)));
}
void Sample(string tag, int i, int n)
{
    Pos(tag + "_" + IntToString(i));
    if (i < n) DelayCommand(0.25, Sample(tag, i + 1, n));
}
void Reset()
{
    object p = GetFirstPC();
    AssignCommand(p, ClearAllActions(TRUE));
    DelayCommand(0.1, VMovePC(p, 20.0, 20.0, 0.0, 90.0));
}
void Trial(float t, string xy, string tag)
{
    DelayCommand(t, Reset());
    DelayCommand(t + 0.6, Log("hover|" + xy));
    DelayCommand(t + 1.0, Pos(tag + "_pre"));
    DelayCommand(t + 1.2, Log("click|" + xy));
    DelayCommand(t + 1.4, Sample(tag, 0, 24));
}
void main()
{
    object oPC = GetEnteringObject();
    if (!GetIsPC(oPC)) return;
    SetPlotFlag(oPC, TRUE);
    DelayCommand(1.0, VCamera(oPC, 90.0, 18.0, 1.0));
    // A: click TC_E (east, 0.72,0.5). B: click TC_N (north, 0.5,0.2). C: click TC_W (west, 0.28,0.5).
    // D: ground click past TC_E (0.95,0.5): walk across its polygon without clicking it.
    Trial(3.0, "0.72,0.5", "A_east");
    Trial(12.0, "0.5,0.2", "B_north");
    Trial(21.0, "0.28,0.5", "C_west");
    Trial(30.0, "0.95,0.5", "D_cross");
    DelayCommand(40.0, VDone());
}
