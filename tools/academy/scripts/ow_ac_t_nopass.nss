int StartingConditional() { return !GetLocalInt(GetPCSpeaker(), "AC_T_PASS_" + IntToString(GetLocalInt(OBJECT_SELF, "STATION"))); }
