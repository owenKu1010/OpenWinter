using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What a race changes under tabletop rules that the original has no place for (a fork addition; the module local
/// OW_RULES_CLASSIC turns it all off, and a module without the columns and tables is unaffected).
///
/// racialtypes.2da ForkClassSkills: skills ("5" or "5;14") that are class skills whatever class is levelled.
/// fork_race_uses.2da (Race, Feat, PerHD, Uses): Uses (optional) replaces the feat's own uses a day, and PerHD (which
/// may be **** then) adds one more for every PerHD hit dice.
/// fork_subtype.2da (Subtype, Appearance): the creatures of an elemental subtype. An elemental or outsider of any
/// appearance whose label holds the subtype's name has it too.
/// Effects versus a race tagged "ZH_RACE:Subtype" or "ZH_RACE:Subtype:Size" (CREATURE_SIZE_* at least) count against
/// creatures of the subtype instead; under classic rules they stay effects versus the race.
/// </summary>
public static class ForkRaceGaps
{
    public const string SubtypeTag = "ZH_RACE:";
    const int FirstAddedRace = 7, RaceElemental = 16, RaceOutsider = 20;

    public static bool Tabletop(World w) => w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) == 0;

    /// <summary>A class skill for everyone of the race.</summary>
    public static bool ClassSkill(World w, int race, int skill)
    {
        var skills = w.Resources.TwoDA("racialtypes").Get(race, "ForkClassSkills");
        return skills.Length > 0 && Tabletop(w) && skills.Split(';').Any(s => int.TryParse(s, out int own) && own == skill);
    }

    /// <summary>The uses a day of a limited feat, changed for the creature's race and hit dice.</summary>
    public static int DailyUses(World w, Creature c, int feat, int uses)
    {
        if (c.Race < FirstAddedRace || !Tabletop(w)) return uses;
        var t = w.Resources.TwoDA("fork_race_uses");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Race", -1) == c.Race && t.GetInt(r, "Feat", -1) == feat)
            {
                if (t.GetInt(r, "Uses", 0) is > 0 and var own) uses = own;
                return t.GetInt(r, "PerHD", 0) is > 0 and var per ? uses + c.TotalLevel / per : uses;
            }
        return uses;
    }

    /// <summary>The nearest thing the game has to a creature's subtypes: what it looks like.</summary>
    public static bool HasSubtype(World w, Creature c, string subtype)
    {
        var t = w.Resources.TwoDA("fork_subtype");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Appearance", -1) == c.AppearanceType && t.Get(r, "Subtype").Equals(subtype, StringComparison.OrdinalIgnoreCase))
                return true;
        return c.Race is RaceElemental or RaceOutsider
            && w.Resources.TwoDA("appearance").Get(c.AppearanceType, "LABEL").Contains(subtype, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>For Creature.FitsSubtype: whether an effect's tag fits the creature, or null when the tag doesn't narrow it.</summary>
    public static bool? Fits(World w, Creature c, string tag)
    {
        if (!tag.StartsWith(SubtypeTag, StringComparison.Ordinal) || !Tabletop(w)) return null;
        var parts = tag[SubtypeTag.Length..].Split(':');
        return HasSubtype(w, c, parts[0]) && (parts.Length < 2 || !int.TryParse(parts[1], out int size) || c.Size >= size);
    }

    /// <summary>What subtype effects add to a skill check a script makes on somebody (the script's own object).</summary>
    public static int SkillVersus(World w, Creature c, int skill, GameObject? versus)
    {
        if (versus is not Creature || versus == c || !Tabletop(w)) return 0;
        int total = 0;
        foreach (var e in CreatureRules.Effects(c))
            if (e.Type == NwRules.EffectSkillIncrease && e.Ints[0] == skill && e.Tag.StartsWith(SubtypeTag, StringComparison.Ordinal)
                && EffectQueries.AppliesVersus(e, versus)) total += e.Ints[1];
        return total;
    }
}
