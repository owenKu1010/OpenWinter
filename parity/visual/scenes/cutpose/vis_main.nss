#include "visual_inc"
// What the original does when a creature held in a script-set pose is attacked: a creature laid down with
// ANIMATION_LOOPING_DEAD_BACK for 9999 s (the prologue's Drogan) is attacked by a hostile creature (forced
// hits), with its AI scripts cleared and uncommandable like Drogan. Every reaction clip a defender might
// play (damages, dodges, dodgelr, and the creature-set cdamages/cdodges/cdodgelr) is replaced on it with the
// marker castuplp (arms straight up, a big unmistakable change in the frame), so if the original plays one
// the lying creature suddenly throws its arms up; otherwise it stays lying. A control phase attacks the same
// creature with no pose, showing whether the original plays those reaction clips at all (the weaponstance
// measurement never saw them).
object Holder() { return GetObjectByTag("probe_holder"); }
object Foe() { return GetObjectByTag("probe_foe"); }
void Note(string s) { WriteTimestampedLogEntry("VISUAL|note|cutpose|" + s); }
void Strip(object o) { object r = GetItemInSlot(INVENTORY_SLOT_RIGHTHAND, o); if (GetIsObjectValid(r)) DestroyObject(r); }
void Quiet(object o) { int i; for (i = 5000; i <= 5012; i++) SetEventScript(o, i, ""); SetCommandable(FALSE, o); }

void State() {
    object h = Holder(); object f = Foe();
    Note("state|" + GetLocalString(GetModule(), "phase")
        + "|holder=" + IntToString(GetIsObjectValid(h)) + "/" + IntToString(GetCurrentHitPoints(h))
        + "|action=" + IntToString(GetCurrentAction(h))
        + "|foeAction=" + IntToString(GetCurrentAction(f)));
    DelayCommand(1.0, State());
}

void Mark(object h) {
    string clips = "damages,dodges,dodgelr,cdamages,cdodges,cdodgelr,damagel,damager,damageb,cdamagel,cdamager,cdamages";
    while (clips != "") {
        int c = FindSubString(clips, ",");
        string clip = c < 0 ? clips : GetSubString(clips, 0, c);
        clips = c < 0 ? "" : GetSubString(clips, c + 1, GetStringLength(clips));
        ReplaceObjectAnimation(h, clip, "castuplp");
    }
    Note("marked|" + GetLocalString(GetModule(), "phase"));
}

void Spawn(string phase, int holdPose, int quiet) {
    object pc = GetFirstPC();
    vector p = GetPosition(pc);
    object h = CreateObject(OBJECT_TYPE_CREATURE, "nw_bandit001", Location(GetArea(pc), p + Vector(2.2, 0.0, 0.0), 270.0), FALSE, "probe_holder");
    object f = CreateObject(OBJECT_TYPE_CREATURE, "nw_bandit001", Location(GetArea(pc), p + Vector(4.0, 0.0, 0.0), 270.0), FALSE, "probe_foe");
    ChangeToStandardFaction(h, STANDARD_FACTION_COMMONER);
    ChangeToStandardFaction(f, STANDARD_FACTION_HOSTILE);
    SetImmortal(h, TRUE); SetPlotFlag(h, FALSE); Strip(h);
    SetImmortal(f, TRUE); SetPlotFlag(f, FALSE); Strip(f);
    SetLocalString(GetModule(), "phase", phase);
    ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectAttackIncrease(20), f);
    ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectACDecrease(20), h);
    DelayCommand(0.05, Mark(h));
    if (holdPose) {
        Note("pose|applied|" + phase);
        AssignCommand(h, PlayAnimation(ANIMATION_LOOPING_DEAD_BACK, 1.0, 9999.0));
    }
    // Uncommandable only after the pose is queued (an uncommandable creature runs no ActionPlayAnimation).
    if (quiet) DelayCommand(holdPose ? 0.5 : 0.05, Quiet(h));
    DelayCommand(1.0, State());
}

void Fight() {
    AssignCommand(Foe(), ActionAttack(Holder()));
    Note("fight|started");
}

void End() {
    object h = Holder(); object f = Foe();
    if (GetIsObjectValid(f)) { AssignCommand(f, ClearAllActions(TRUE)); SetImmortal(f, FALSE); SetPlotFlag(f, FALSE); DestroyObject(f); }
    if (GetIsObjectValid(h)) { AssignCommand(h, ClearAllActions(TRUE)); SetImmortal(h, FALSE); SetPlotFlag(h, FALSE); DestroyObject(h); }
    Note("ended");
}

void main() {
    object pc = GetEnteringObject();
    if (!GetIsPC(pc)) return;
    VBegin(pc); VHidePC(pc);
    SetImmortal(pc, TRUE);
    DelayCommand(1.0, VCamera(pc, 90.0, 8.0, 62.0));
    // Phase 1: held pose on a quiet creature (Drogan's situation), then attacked.
    DelayCommand(2.0, Spawn("held", TRUE, TRUE));
    DelayCommand(4.0, VShot("held_before_fight"));
    DelayCommand(4.5, Fight());
    DelayCommand(5.5, VShot("held_055"));
    DelayCommand(6.0, VShot("held_060"));
    DelayCommand(6.5, VShot("held_065"));
    DelayCommand(7.0, VShot("held_070"));
    DelayCommand(7.5, VShot("held_075"));
    DelayCommand(8.0, VShot("held_080"));
    DelayCommand(9.0, VShot("held_090"));
    DelayCommand(10.0, VShot("held_100"));
    DelayCommand(12.0, VShot("held_120"));
    DelayCommand(14.0, VShot("held_140"));
    DelayCommand(15.0, End());
    // Phase 2: control, no pose, quiet, attacked (does the original play a reaction clip at all?).
    DelayCommand(16.0, Spawn("plain", FALSE, TRUE));
    DelayCommand(17.5, VShot("plain_before_fight"));
    DelayCommand(18.0, Fight());
    DelayCommand(19.0, VShot("plain_190"));
    DelayCommand(19.5, VShot("plain_195"));
    DelayCommand(20.0, VShot("plain_200"));
    DelayCommand(20.5, VShot("plain_205"));
    DelayCommand(21.0, VShot("plain_210"));
    DelayCommand(21.5, VShot("plain_215"));
    DelayCommand(22.0, VShot("plain_220"));
    DelayCommand(23.0, VShot("plain_230"));
    DelayCommand(25.0, VShot("plain_250"));
    DelayCommand(27.0, End());
    DelayCommand(28.0, VDone());
}
