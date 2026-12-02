// OnClick (trigger or door): what the event getters answer. Every later click is ignored.
#include "parity_inc"
void main()
{
    object o=OBJECT_SELF;string k=GetTag(o);
    if(GetLocalInt(o,"DONE"))return;
    SetLocalInt(o,"DONE",1);
    PLog(k+".clicking",GetTag(GetClickingObject()));
    PLog(k+".used",GetTag(GetLastUsedBy()));
    PLog(k+".plcclicked",GetTag(GetPlaceableLastClickedBy()));
    PLog(k+".opened",GetTag(GetLastOpenedBy()));
}
