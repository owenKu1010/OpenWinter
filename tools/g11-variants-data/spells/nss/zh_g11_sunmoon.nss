// Sun and Moon wizard (Sandstorm, feat 29044): sets up the sun-and-moon spell slot.
#include "ow_inc"
void main()
{
    if (!OW_SunMoonAsk(OBJECT_SELF)) SendMessageToPC(OBJECT_SELF, "现在没有可以设置的日月法术位。");
}
