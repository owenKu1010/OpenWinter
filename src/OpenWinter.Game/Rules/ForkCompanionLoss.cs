using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Whether a master lost its animal companion (request 172; PHB p.35-36: a companion that died or was released is
/// replaced only after a ceremony of 24 hours of prayer). Under the tabletop rules the engine keeps the mark, and what
/// it costs to call the next one is the data's (fork_casttime with OW_ON_LONG_CAST). A companion the game takes away
/// by itself (a rest, calling it again while it lives) is not lost. Classic rules: no mark.
/// </summary>
public static class ForkCompanionLoss
{
    /// <summary>Creature local int on the master: 1 since its animal companion died or was sent away; gone once the next one has come.</summary>
    public const string Local = "OW_COMPANION_LOST";

    public static bool Lost(Creature master) => master.Locals.Ints.GetValueOrDefault(Local) != 0;

    /// <summary>The associate died or was sent away by its master: marks the master when it is its animal companion.</summary>
    public static void Mark(World w, Creature master, Creature associate)
    {
        if (associate.AssociateType != AssociateService.AnimalCompanion || associate.Master != master.Id || !ForkRaceGaps.Tabletop(w)) return;
        master.Locals.Ints[Local] = 1;
    }

    /// <summary>A new animal companion has come.</summary>
    public static void Clear(Creature master) => master.Locals.Ints.Remove(Local);
}
