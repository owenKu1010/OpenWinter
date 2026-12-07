using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

public static partial class OpenWinterPlugin
{
    /// <summary>DoorState (push the door or container; pops its state bits: 1 stuck, 2 barred, 4 secret, 0 none or not one): request 596, <see cref="ForkDoorState"/>.</summary>
    [NwnxFunc("OpenWinter", "DoorState")]
    static void DoorState(NwnxCall n) => n.Push(n.PopObject<GameObject>() is { } o && o is Door or Placeable ? ForkDoorState.Of(o) : 0);

    /// <summary>PutDoorState (push the door, then the bits; pops 1 done, 0 not a door or container).</summary>
    [NwnxFunc("OpenWinter", "PutDoorState")]
    static void PutDoorState(NwnxCall n)
    {
        int bits = n.PopInt();
        if (n.PopObject<GameObject>() is { } o && o is Door or Placeable) { ForkDoorState.Set(o, bits); n.Push(1); } else n.Push(0);
    }

    /// <summary>ClearDoorState (push the door, then the mask of bits to take away; pops the bits that were taken, 0 none).</summary>
    [NwnxFunc("OpenWinter", "ClearDoorState")]
    static void ClearDoorState(NwnxCall n)
    {
        int mask = n.PopInt();
        n.Push(n.PopObject<GameObject>() is { } o && o is Door or Placeable ? ForkDoorState.Clear(o, mask) : 0);
    }

    /// <summary>CreatureWeight (push the creature; pops its weight in pounds, 0 not a creature): request 596, <see cref="ForkCreatureWeight"/>.</summary>
    [NwnxFunc("OpenWinter", "CreatureWeight")]
    static void CreatureWeight(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? ForkCreatureWeight.Pounds(n.World, c) : 0);

    /// <summary>GroundSlope (push the creature; pops the slope ahead of it in percent, positive up, 0 level or unknown): request 596 item 3, <see cref="ForkTerrain.Slope"/>.</summary>
    [NwnxFunc("OpenWinter", "GroundSlope")]
    static void GroundSlope(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? (int)Math.Round(ForkTerrain.Slope(n.World, c) * 100f) : 0);

    /// <summary>Leap (push the creature, the metres east, the metres north, the kind 0 leap or 1 wall run; pops the metres it went): request 613, <see cref="ForkLeap"/>.</summary>
    [NwnxFunc("OpenWinter", "Leap")]
    static void Leap(NwnxCall n)
    {
        int kind = n.PopInt();
        float dy = n.PopFloat(), dx = n.PopFloat();
        n.Push(n.PopObject<Creature>() is { } c ? ForkLeap.Leap(n.World, c, dx, dy, kind) : 0f);
    }

    /// <summary>DetectConeBegin (push the creature, the kind, the spell, the rounds, the range in metres, the cone in degrees, the flags 1 important only 2 merge 4 pass over hidden life; pops 1 begun): request 597 items 14-16, <see cref="ForkDetectCone"/>.</summary>
    [NwnxFunc("OpenWinter", "DetectConeBegin")]
    static void DetectConeBegin(NwnxCall n)
    {
        int flags = n.PopInt();
        float cone = n.PopFloat(), range = n.PopFloat();
        int rounds = n.PopInt(), spell = n.PopInt();
        string kind = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && n.World.System<ForkDetectCone>().Begin(c, kind, spell, rounds, range, cone, (flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0) ? 1 : 0);
    }

    /// <summary>DetectConeTurn (push the creature, the facing in degrees; pops 1 turned).</summary>
    [NwnxFunc("OpenWinter", "DetectConeTurn")]
    static void DetectConeTurn(NwnxCall n)
    {
        float facing = n.PopFloat();
        n.Push(n.PopObject<Creature>() is { } c && n.World.System<ForkDetectCone>().Turn(c, facing) ? 1 : 0);
    }

    /// <summary>DetectConeEnd (push the creature; pops 1).</summary>
    [NwnxFunc("OpenWinter", "DetectConeEnd")]
    static void DetectConeEnd(NwnxCall n)
    {
        if (n.PopObject<Creature>() is { } c) n.World.System<ForkDetectCone>().End(c);
        n.Push(1);
    }

    /// <summary>ResonanceJoin (push the leader, the member; pops 1 joined): request 597 item 10, <see cref="ForkResonance"/>.</summary>
    [NwnxFunc("OpenWinter", "ResonanceJoin")]
    static void ResonanceJoin(NwnxCall n)
    {
        var member = n.PopObject<Creature>();
        n.Push(n.PopObject<Creature>() is { } leader && member != null && ForkResonance.Join(n.World, leader, member) ? 1 : 0);
    }

    /// <summary>ResonanceLeave (push the creature; pops 1 if it left, or the group ended when it led).</summary>
    [NwnxFunc("OpenWinter", "ResonanceLeave")]
    static void ResonanceLeave(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkResonance.Leave(n.World, c) ? 1 : 0);

    /// <summary>ResonanceLeader (push the creature; pops its group's leader, invalid when in none).</summary>
    [NwnxFunc("OpenWinter", "ResonanceLeader")]
    static void ResonanceLeader(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkResonance.LeaderOf(n.World, c) is { } l ? l.Id : GameObject.InvalidId);

    /// <summary>ResonanceAssign (push the leader, from, to, the ability, the points; pops how many moved).</summary>
    [NwnxFunc("OpenWinter", "ResonanceAssign")]
    static void ResonanceAssign(NwnxCall n)
    {
        int points = n.PopInt(), ability = n.PopInt();
        var to = n.PopObject<Creature>(); var from = n.PopObject<Creature>();
        n.Push(n.PopObject<Creature>() is { } leader && from != null && to != null ? ForkResonance.Assign(n.World, leader, from, to, ability, points) : 0);
    }

    /// <summary>LavaTouch (push the creature, the level 1 contact 2 immersed; pops 1): request 597 item 12, <see cref="ForkLava"/>.</summary>
    [NwnxFunc("OpenWinter", "LavaTouch")]
    static void LavaTouch(NwnxCall n)
    {
        int level = n.PopInt();
        if (n.PopObject<Creature>() is { } c) ForkLava.Touch(c, level);
        n.Push(1);
    }

    /// <summary>SongBegin (push the creature, the song's label; pops 1 begun): request 610, <see cref="ForkSong"/>.</summary>
    [NwnxFunc("OpenWinter", "SongBegin")]
    static void SongBegin(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && n.World.System<ForkSong>().Begin(c, label) ? 1 : 0);
    }

    /// <summary>SongEnd (push the creature; pops 1 if it was performing).</summary>
    [NwnxFunc("OpenWinter", "SongEnd")]
    static void SongEnd(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && n.World.System<ForkSong>().End(c) ? 1 : 0);

    /// <summary>MountCall (push the master, the fork_mount row; pops the mount, invalid when none): request 603, <see cref="ForkFollowers"/>.</summary>
    [NwnxFunc("OpenWinter", "MountCall")]
    static void MountCall(NwnxCall n)
    {
        int row = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } m && ForkFollowers.CallMount(n.World, m, row) is { } mount ? mount.Id : GameObject.InvalidId);
    }

    /// <summary>CohortCall (push the master, the fork_cohort row; pops the cohort, invalid when none).</summary>
    [NwnxFunc("OpenWinter", "CohortCall")]
    static void CohortCall(NwnxCall n)
    {
        int row = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } m && ForkFollowers.CallCohort(n.World, m, row) is { } cohort ? cohort.Id : GameObject.InvalidId);
    }

    /// <summary>CohortLimit (push the master; pops the highest cohort level its Leadership allows).</summary>
    [NwnxFunc("OpenWinter", "CohortLimit")]
    static void CohortLimit(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } m ? ForkFollowers.CohortMax(n.World, m) : 0);

    /// <summary>SpiritKeep (push the companion, the spell level; pops 1 kept) and SpiritSpend (the same; pops 1 taken out).</summary>
    [NwnxFunc("OpenWinter", "SpiritKeep")]
    static void SpiritKeep(NwnxCall n)
    {
        int level = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkFollowers.Store(c, level) ? 1 : 0);
    }

    [NwnxFunc("OpenWinter", "SpiritSpend")]
    static void SpiritSpend(NwnxCall n)
    {
        int level = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkFollowers.Spend(c, level) ? 1 : 0);
    }

    /// <summary>BreathBlow (push the creature, the target; pops how many it hurt, -1 when it can't).</summary>
    [NwnxFunc("OpenWinter", "BreathBlow")]
    static void BreathBlow(NwnxCall n)
    {
        var target = n.PopObject<GameObject>();
        n.Push(n.PopObject<Creature>() is { } c && target != null ? ForkFollowers.Breathe(n.World, c, target.Position) : -1);
    }

    /// <summary>SlaMetaChoose (push the creature, the feat, the spell; pops 1 chosen): request 628, <see cref="ForkSlaMeta"/>.</summary>
    [NwnxFunc("OpenWinter", "SlaMetaChoose")]
    static void SlaMetaChoose(NwnxCall n)
    {
        int spell = n.PopInt(), feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkSlaMeta.Choose(n.World, c, feat, spell) ? 1 : 0);
    }

    /// <summary>SlaMetaCast (push the creature, the feat, the target, the caster level, the spell level; pops 1 cast).</summary>
    [NwnxFunc("OpenWinter", "SlaMetaCast")]
    static void SlaMetaCast(NwnxCall n)
    {
        int spellLevel = n.PopInt(), casterLevel = n.PopInt();
        var target = n.PopObject<GameObject>();
        int feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkSlaMeta.Cast(n.World, c, feat, target, target?.Location ?? c.Location, casterLevel, spellLevel) ? 1 : 0);
    }

    /// <summary>SlaMetaLeft (push the creature, the feat; pops the uses left today).</summary>
    [NwnxFunc("OpenWinter", "SlaMetaLeft")]
    static void SlaMetaLeft(NwnxCall n)
    {
        int feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkSlaMeta.Left(n.World, c, feat) : 0);
    }

    /// <summary>WardOff (push the presenter, the creature, "holy", "garlic" or "mirror"; pops 1 it recoils): request 672.</summary>
    [NwnxFunc("OpenWinter", "WardOff")]
    static void WardOff(NwnxCall n)
    {
        string kind = n.PopString();
        var target = n.PopObject<Creature>();
        n.Push(n.PopObject<Creature>() is { } presenter && target != null && ForkTemplateVampire.WardOff(n.World, presenter, target, kind) ? 1 : 0);
    }

    /// <summary>TempEssentia (push the creature, the points, the seconds): request 677, temporary essentia that stacks and runs out.</summary>
    [NwnxFunc("OpenWinter", "TempEssentia")]
    static void TempEssentia(NwnxCall n)
    {
        float seconds = n.PopFloat();
        int amount = n.PopInt();
        if (n.PopObject<Creature>() is { } c) ForkIncarnum.AddTemp(n.World, c, amount, seconds);
    }

    /// <summary>Command (push the giver, the creature, the sentence, "suggestion", "lessergeas" or "geas", the game hours, the toll; pops 1 laid): request 677 F.</summary>
    [NwnxFunc("OpenWinter", "Command")]
    static void Command(NwnxCall n)
    {
        int toll = n.PopInt(), hours = n.PopInt();
        string kind = n.PopString(), text = n.PopString();
        var target = n.PopObject<Creature>();
        var by = n.PopObject<Creature>();
        n.Push(target != null && ForkCommands.Give(n.World, by, target, text, kind, hours, toll) ? 1 : 0);
    }

    /// <summary>CommandEnd (push the creature, a kind or ""; pops 1 ended).</summary>
    [NwnxFunc("OpenWinter", "CommandEnd")]
    static void CommandEnd(NwnxCall n)
    {
        string kind = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && ForkCommands.End(n.World, c, kind) ? 1 : 0);
    }

    /// <summary>CommandDefied (push the creature; pops 1 noted).</summary>
    [NwnxFunc("OpenWinter", "CommandDefied")]
    static void CommandDefied(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkCommands.Defy(n.World, c) ? 1 : 0);

    /// <summary>SunMoonAsk (push the creature; pops 1 asked): request 604, the sun-and-moon slot windows.</summary>
    [NwnxFunc("OpenWinter", "SunMoonAsk")]
    static void SunMoonAsk(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkSunMoon.Ask(n.World, c) ? 1 : 0);

    /// <summary>SunMoonSet (push the creature, the class, the spell level, the slot, the sun spell, the moon spell; pops 1 set).</summary>
    [NwnxFunc("OpenWinter", "SunMoonSet")]
    static void SunMoonSet(NwnxCall n)
    {
        int moon = n.PopInt(), sun = n.PopInt(), slot = n.PopInt(), level = n.PopInt(), cls = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkSunMoon.Set(n.World, c, cls, level, slot, sun, moon) ? 1 : 0);
    }

    /// <summary>TransmuteMemoryAsk (push the creature; pops 1 asked): request 604, the transmutable memory windows.</summary>
    [NwnxFunc("OpenWinter", "TransmuteMemoryAsk")]
    static void TransmuteMemoryAsk(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c && ForkTransmuteMemory.Ask(n.World, c) ? 1 : 0);

    /// <summary>SlaMetaSlots (push the creature, the feat; pops its slots): request 634.</summary>
    [NwnxFunc("OpenWinter", "SlaMetaSlots")]
    static void SlaMetaSlots(NwnxCall n)
    {
        int feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkSlaMeta.Slots(n.World, c, feat) : 0);
    }

    /// <summary>SlaMetaChooseSlot (push the creature, the feat, the slot, the spell; pops 1 chosen).</summary>
    [NwnxFunc("OpenWinter", "SlaMetaChooseSlot")]
    static void SlaMetaChooseSlot(NwnxCall n)
    {
        int spell = n.PopInt(), slot = n.PopInt(), feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && slot >= 1 && ForkSlaMeta.Choose(n.World, c, feat, spell, slot) ? 1 : 0);
    }

    /// <summary>SlaMetaChosen (push the creature, the feat, the slot; pops the spell or -1).</summary>
    [NwnxFunc("OpenWinter", "SlaMetaChosen")]
    static void SlaMetaChosen(NwnxCall n)
    {
        int slot = n.PopInt(), feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkSlaMeta.Chosen(c, feat, slot) : -1);
    }

    /// <summary>SlaMetaCastSlot (push the creature, the feat, the slot, the target, the caster level, the spell level; pops 1 cast).</summary>
    [NwnxFunc("OpenWinter", "SlaMetaCastSlot")]
    static void SlaMetaCastSlot(NwnxCall n)
    {
        int spellLevel = n.PopInt(), casterLevel = n.PopInt();
        var target = n.PopObject<GameObject>();
        int slot = n.PopInt(), feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkSlaMeta.Cast(n.World, c, feat, target, target?.Location ?? c.Location, casterLevel, spellLevel, slot) ? 1 : 0);
    }

    /// <summary>SlaMetaLeftSlot (push the creature, the feat, the slot; pops the uses left today).</summary>
    [NwnxFunc("OpenWinter", "SlaMetaLeftSlot")]
    static void SlaMetaLeftSlot(NwnxCall n)
    {
        int slot = n.PopInt(), feat = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c ? ForkSlaMeta.Left(n.World, c, feat, slot) : 0);
    }

    /// <summary>MoveBody (push the thing, the metres east, the metres north; pops how far it went in metres): request 597 item 20, <see cref="ForkTelekinesis"/>.</summary>
    [NwnxFunc("OpenWinter", "MoveBody")]
    static void MoveBody(NwnxCall n)
    {
        float dy = n.PopFloat(), dx = n.PopFloat();
        n.Push(n.PopObject<GameObject>() is { } o ? ForkTelekinesis.Move(n.World, o, dx, dy) : 0f);
    }

    /// <summary>MoveBodyUp (push the thing, the metres east, north and up; pops how far it went): request 706-7.</summary>
    [NwnxFunc("OpenWinter", "MoveBodyUp")]
    static void MoveBodyUp(NwnxCall n)
    {
        float up = n.PopFloat(), dy = n.PopFloat(), dx = n.PopFloat();
        n.Push(n.PopObject<GameObject>() is { } o ? ForkTelekinesis.Move(n.World, o, dx, dy, up) : 0f);
    }

    /// <summary>SlowFall (push the creature, the rounds; pops 1 done, 0 not a creature or no rounds): request 597 item 11, <see cref="ForkTelekinesis.SlowFall"/>.</summary>
    [NwnxFunc("OpenWinter", "SlowFall")]
    static void SlowFall(NwnxCall n)
    {
        int rounds = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkTelekinesis.SlowFall(n.World, c, rounds) ? 1 : 0);
    }
}
