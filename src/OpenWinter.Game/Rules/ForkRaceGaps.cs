using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What a race changes under tabletop rules that the original has no place for (a fork addition; the module local
/// OW_RULES_CLASSIC turns it all off, and a module without the columns and tables is unaffected).
///
/// racialtypes.2da ForkClassSkills: skills ("5" or "5;14") that are class skills whatever class is levelled.
/// fork_race_uses.2da (Race, Feat, PerHD, Uses, Ability, MinScore): Uses (optional) replaces the feat's own uses a day, and PerHD (which
/// may be **** then) adds one more for every PerHD hit dice. Ability (0-5) and MinScore (both optional): with that ability score
/// below MinScore the feat has no uses at all (a gnome's spell-like abilities need Charisma 10).
/// fork_subtype.2da (Subtype, Appearance): the creatures of an elemental subtype. An elemental or outsider of any
/// appearance whose label holds the subtype's name has it too, and so does a creature whose local string OW_SUBTYPE
/// ("Fire" or "Fire;Cold") or whose race's racialtypes.2da column ForkSubtype names it.
/// Effects versus a race tagged "ZH_RACE:Subtype" or "ZH_RACE:Subtype:Size" (CREATURE_SIZE_* at least) count against
/// creatures of the subtype instead; under classic rules they stay effects versus the race.
/// "ZH_RACE:Extraplanar" (request 210, OW_VersusExtraplanarEffect: versus outsiders plus the tag) counts against
/// creatures away from their home plane (<see cref="IPlaneRules.IsExtraplanar"/>) whatever their race; under classic
/// rules it stays versus outsiders, as PRC8 has it.
/// </summary>
public static class ForkRaceGaps
{
    public const string SubtypeTag = "ZH_RACE:";
    /// <summary>The tag of an effect versus creatures away from their home plane.</summary>
    public const string ExtraplanarTag = SubtypeTag + "Extraplanar";
    /// <summary>A creature's own subtypes, as a local string ("Fire;Cold").</summary>
    public const string SubtypeLocal = "OW_SUBTYPE";
    /// <summary>A local int on the creature: 1 it has no head, -1 it has one whatever its kind.</summary>
    public const string NoHeadLocal = "OW_NO_HEAD";

    /// <summary>
    /// Whether the creature has a head to cut off (Dungeon Master's Guide p.225, vorpal: oozes and many aberrations have
    /// none). Its own OW_NO_HEAD, else a 1 in its appearance.2da row's or its race's racialtypes.2da ForkNoHead, else
    /// every ooze has none. Both rule sets read it; what uses it decides when.
    /// </summary>
    public static bool HasHead(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(NoHeadLocal) is not 0 and var own) return own < 0;
        if (w.Resources.TwoDA("appearance").GetInt(c.AppearanceType, "ForkNoHead", 0) == 1) return false;
        if (w.Resources.TwoDA("racialtypes").GetInt(ForkRaceOverlay.TraitRace(c), "ForkNoHead", 0) == 1) return false;
        return CreatureRules.CreatureType(w, c) != "Ooze";
    }

    static bool Names(string list, string subtype) =>
        list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(s => s.Equals(subtype, StringComparison.OrdinalIgnoreCase));
    const int RaceElemental = 16, RaceOutsider = 20;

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
        if (!Tabletop(w)) return uses;
        var t = w.Resources.TwoDA("fork_race_uses");
        int race = ForkRaceOverlay.TraitRace(c);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Race", -1) == race && t.GetInt(r, "Feat", -1) == feat)
            {
                // "only with Charisma 10 or more": below MinScore in Ability (0-5, the score as it is now) there are none
                if (t.GetInt(r, "MinScore", 0) is > 0 and var least && t.GetInt(r, "Ability", -1) is >= 0 and <= 5 and var ability
                    && CreatureRules.AbilityScore(w, c, ability) < least) return 0;
                if (t.GetInt(r, "Uses", 0) is > 0 and var own) uses = own;
                return t.GetInt(r, "PerHD", 0) is > 0 and var per ? uses + c.TotalLevel / per : uses;
            }
        return uses;
    }

    /// <summary>The nearest thing the game has to a creature's subtypes: what it looks like.</summary>
    public static bool HasSubtype(World w, Creature c, string subtype)
    {
        if (subtype.Length == 0) return false;
        if (c.Locals.Strings.GetValueOrDefault(SubtypeLocal) is { Length: > 0 } own && Names(own, subtype)) return true;
        if (ForkTemplates.AddsSubtype(w, c, subtype)) return true;   // request 649
        var races = w.Resources.TwoDA("racialtypes");
        // a race laid over keeps its own subtypes and adds the row's (the dragonborn's Dragonblood)
        if (Names(races.Get(c.Race, "ForkSubtype"), subtype) || ForkRaceOverlay.Of(c) is >= 0 and var over && Names(races.Get(over, "ForkSubtype"), subtype)) return true;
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
        if (tag.Equals(ExtraplanarTag, StringComparison.OrdinalIgnoreCase)) return ForkPlaneRules.Of(w).IsExtraplanar(c);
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
