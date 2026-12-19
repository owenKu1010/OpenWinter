// StartingConditional of the paused line's first answer: offered only when the queued action ran.
// The reading says what the local held when the engine evaluated the answer.
int StartingConditional()
{
    int done = GetLocalInt(GetModule(), "cp_done_a");
    WriteTimestampedLogEntry("VISUAL|note|cp|cond_a|done=" + IntToString(done));
    return done == 1;
}
