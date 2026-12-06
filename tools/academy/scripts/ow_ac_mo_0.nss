#include "ow_ac_new_inc"
// The motion desk: hand the motion back to the engine (it picks grappled, climbing, flying, swimming by itself).
void main() { DeleteLocalInt(GetPCSpeaker(), "OW_MOTION"); AcLog("motion 0"); }
