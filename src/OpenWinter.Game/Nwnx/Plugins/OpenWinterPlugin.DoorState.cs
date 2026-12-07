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

    /// <summary>MoveBody (push the thing, the metres east, the metres north; pops how far it went in metres): request 597 item 20, <see cref="ForkTelekinesis"/>.</summary>
    [NwnxFunc("OpenWinter", "MoveBody")]
    static void MoveBody(NwnxCall n)
    {
        float dy = n.PopFloat(), dx = n.PopFloat();
        n.Push(n.PopObject<GameObject>() is { } o ? ForkTelekinesis.Move(n.World, o, dx, dy) : 0f);
    }

    /// <summary>SlowFall (push the creature, the rounds; pops 1 done, 0 not a creature or no rounds): request 597 item 11, <see cref="ForkTelekinesis.SlowFall"/>.</summary>
    [NwnxFunc("OpenWinter", "SlowFall")]
    static void SlowFall(NwnxCall n)
    {
        int rounds = n.PopInt();
        n.Push(n.PopObject<Creature>() is { } c && ForkTelekinesis.SlowFall(n.World, c, rounds) ? 1 : 0);
    }
}
