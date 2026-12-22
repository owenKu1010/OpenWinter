// StartingConditional: this answer is offered only once the queued action of the paused line ran.
int StartingConditional()
{
    return GetLocalInt(GetModule(), "convo_pause_order_done") == 1;
}
