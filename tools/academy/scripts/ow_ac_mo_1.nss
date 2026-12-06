#include "ow_ac_new_inc"
// The motion desk: the client plays this motion set on the player (1 fly, 2 swim, 3 climb, 4 grappled; -1 none; 0 the engine's own choice).
void main() { SetLocalInt(GetPCSpeaker(), "OW_MOTION", 1); AcLog("motion 1"); }
