// The line after the pausing reply: the reading says whether the queued action ran before the line was reached.
void main()
{
    WriteTimestampedLogEntry("VISUAL|note|cp|path_b|done=" + IntToString(GetLocalInt(GetModule(), "cp_done_b")));
}
