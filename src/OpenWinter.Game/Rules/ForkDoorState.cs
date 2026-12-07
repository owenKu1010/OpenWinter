using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 596 item 4 (door states beyond locked; tabletop rules only): a door or container's local int OW_DOOR_STATE, bits Stuck (1: jammed in its frame), Barred (2: bolted from the
/// far side) and Secret (4: not found yet). A door with any bit set cannot be opened (a door told to open itself still opens, as with a lock); <see cref="Clear"/> takes the bits
/// away (psionic knock, a search that finds the secret door, a force check). Classic rules: ignored.
/// </summary>
public static class ForkDoorState
{
    public const string Local = "OW_DOOR_STATE";
    public const int Stuck = 1, Barred = 2, Secret = 4, All = Stuck | Barred | Secret;

    public static int Of(GameObject o) => o.Locals.Ints.Count > 0 ? o.Locals.Ints.GetValueOrDefault(Local) & All : 0;

    /// <summary>Whether the state keeps the door shut under the current rules.</summary>
    public static bool Blocks(World w, GameObject o) => Of(o) != 0 && w.Pnp(PnpRule.Environment);

    /// <summary>Sets the state (0 clears it all).</summary>
    public static void Set(GameObject o, int bits)
    {
        bits &= All;
        if (bits == 0) o.Locals.Ints.Remove(Local); else o.Locals.Ints[Local] = bits;
        o.Locals.Touch(Local);
    }

    /// <summary>Takes the bits of mask away; the bits that were there and are gone now.</summary>
    public static int Clear(GameObject o, int mask)
    {
        int was = Of(o), gone = was & mask & All;
        if (gone != 0) Set(o, was & ~gone);
        return gone;
    }
}
