using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Society;

/// <summary>
/// LevelUpHenchman: gives a creature one more level, chosen from its package. A player character needs the experience
/// for it (Hordes of the Underdark's "Automatic" level-up levels the PC this way). Any other creature needs none up to
/// level 40 and keeps the experience it has (original, parity suite henchman_xp: scripts level a companion with no
/// experience until it reaches a level); past 40 it needs the experience as well.
/// </summary>
public static class HenchmanLevels
{
    public const int ClassInvalid = 255;

    /// <summary>Returns the creature's new total level, or 0 on failure.</summary>
    public static int LevelUp(World world, Creature c, int cls, bool readyAllSpells, int package)
    {
        if (c.IsDestroyed || Rules.ForkSimulacrum.Is(c) || Rules.ForkLeadership.NoLevels(world, c)) return 0;   // request 708: a simulacrum never grows   // a follower gains no levels (request 434)
        // NWNX_ON_LEVEL_UP_AUTOMATIC around the attempt, whether or not a level is gained (nwnx_events_creature).
        var ev = Nwnx.NwnxEvent.Begin(world, "NWNX_ON_LEVEL_UP_AUTOMATIC", c);
        ev?.Before();
        int result = LevelUpNow(world, c, cls, readyAllSpells, package);
        ev?.After();
        return result;
    }

    static int LevelUpNow(World world, Creature c, int cls, bool readyAllSpells, int package)
    {
        int level = c.TotalLevel;
        if (Progression.HenchmanChoice.Answer(world, c) is { } answer) return answer;
        if (level >= Rules.CreatureRules.MaxLevel) return 0;
        // A table without the level's row asks for nothing.
        if ((c.IsPC || level >= Rules.CreatureRules.StandardMaxLevel)
            && (level >= Rules.CreatureRules.LastTableLevel || world.Resources.TwoDA("exptable").RowCount > level)
            && c.Experience < Rules.CreatureRules.XPForLevel(world, level + 1)) return 0;
        if (cls != ClassInvalid && cls >= 0 && c.Classes.All(k => k.Class != cls) && Rules.ForkRaceCast.Count(c) >= Progression.ProgressionRules.MaxClasses(world)) return 0;
        // Feats, skills, spells and hit points follow the class package (Progression rules).
        int before = c.TotalLevel;
        int after = Progression.PackageBuilder.LevelUpNpc(world, c, cls, package, readyAllSpells);
        if (after <= before) return 0;
        Progression.ForkNpcLevelUp.Done(world, c);
        if (c.IsPC)
        {
            world.Output?.Notify("xp-changed", c, new
            {
                xp = c.Experience,
                level = after,
                nextLevelXp = after < Rules.CreatureRules.MaxLevel ? Rules.CreatureRules.XPForLevel(world, after + 1) : -1,
                canLevelUp = Rules.CreatureRules.CanLevelUp(world, c),
                levelLost = false,
            }, c);
            world.MarkChanged(c);
        }
        return after;
    }
}
