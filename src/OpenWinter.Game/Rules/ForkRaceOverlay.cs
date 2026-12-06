using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A race laid over a character's own (a fork addition, tabletop rules): the dragonborn's rite of rebirth changes what
/// a character is without changing what it looks like. The creature local <see cref="Local"/> holds the
/// racialtypes.2da row plus one; it goes into the character's file with its other locals and, unlike them, crosses to
/// another module. Laid over: the race's feats (its own go, the row's come), the row's ability adjustments on top of
/// its own, the row's favoured classes and kin beside its own, the row's extra skill points per level instead of its
/// own, the row's automatic languages beside the ones it speaks, its subtypes beside its own, and every other racial
/// column (<see cref="TraitRace"/>: senses, breath, water and thirst, cold and heat, Final Utterance, race spells and
/// resistances in fork_magic, race class skills, a dwarf's armour not slowing it). Kept, as Races of the Dragon p.10
/// has it (B2, 2026-12-02): size and reach, looks, land speed and the swim and climb speeds, languages already known,
/// racial hit dice and level adjustment, type, favoured class (the row's is added).
/// </summary>
public static class ForkRaceOverlay
{
    public const string Local = "OW_RACE_OVERLAY", FeatDebtLocal = "OW_OVERLAY_FEAT_DEBT", SkillDebtLocal = "OW_OVERLAY_SKILL_DEBT";
    public const int Done = 1, NotApplicable = 2, NoSuchRow = -1;

    /// <summary>The row laid over the creature's race, or -1.</summary>
    public static int Of(Creature c) => c.Locals.Ints.GetValueOrDefault(Local) - 1;

    /// <summary>The racialtypes.2da row the creature's racial traits come from: the one laid over its race, else its race.</summary>
    public static int TraitRace(Creature c) => Of(c) is >= 0 and var over ? over : c.Race;

    /// <summary>Whether the row laid over the creature is the race asked for, or descends from it.</summary>
    public static bool Is(Creature c, int wanted) => Of(c) is >= 0 and var over && (over == wanted || c.KinOf?.Invoke(over) == wanted);

    /// <summary>The ability adjustment the row laid over the creature adds to its own race's.</summary>
    public static int Adjustment(World w, Creature c, int ability) =>
        Of(c) is >= 0 and var over && over != c.Race && ForkRaceGaps.Tabletop(w) ? ProgressionRules.RacialAdjustment(w, over, ability) : 0;

    /// <summary>
    /// Lays the row over the creature, once and for good. Its race's feats go and the row's come; unspent skill points
    /// pay back what its race's extra points per level gave, and what they can't pay is left in
    /// <see cref="SkillDebtLocal"/>; the race's extra feats at first level are left in <see cref="FeatDebtLocal"/>.
    /// Those two are for the script to settle (which ranks and which feat go is the player's to say).
    /// </summary>
    public static int Lay(World w, Creature c, int race)
    {
        if (!ForkRaceGaps.Tabletop(w) || Of(c) >= 0) return NotApplicable;
        var races = w.Resources.TwoDA("racialtypes");
        if (race < 0 || race >= races.RowCount || races.Get(race, "Label").Length == 0) return NoSuchRow;
        if (race == c.Race) return NotApplicable;

        var gone = ProgressionRules.RaceFeats(w, c.Race);
        var come = ProgressionRules.RaceFeats(w, race);
        c.Feats.RemoveAll(f => gone.Contains(f) && !come.Contains(f));
        foreach (int f in come) if (!c.Feats.Contains(f)) c.Feats.Add(f);

        int levels = c.TotalLevel;
        int perLevel = races.GetInt(c.Race, "ExtraSkillPointsPerLevel") - races.GetInt(race, "ExtraSkillPointsPerLevel");
        if (perLevel > 0 && levels > 0)
        {
            int owed = perLevel * (levels - 1 + races.GetInt(c.Race, "FirstLevelSkillPointsMultiplier", 4));
            int unspent = (int)c.Template.GetInt("SkillPoints"), paid = Math.Min(owed, unspent);
            c.Template.SetWord("SkillPoints", unspent - paid);
            if (owed > paid) c.Locals.Ints[SkillDebtLocal] = owed - paid;
        }
        int feats = races.GetInt(c.Race, "ExtraFeatsAtFirstLevel") - races.GetInt(race, "ExtraFeatsAtFirstLevel");
        if (feats > 0 && levels > 0) c.Locals.Ints[FeatDebtLocal] = feats;

        c.Locals.Ints[Local] = race + 1;
        foreach (int language in ForkLanguages.RaceAutoRows(w, race))       // keeps what it speaks and learns the row's (Draconic)
            ForkLanguages.Teach(c, language);
        CreatureRules.SyncHitPoints(w, c);                       // Constitution may have changed
        return Done;
    }

    /// <summary>What <see cref="Lay"/> would leave owing for a race: skill points (after the unspent ones pay) and first-level feats.</summary>
    public static (int SkillDebt, int FeatDebt) Preview(World w, Creature c, int race)
    {
        var races = w.Resources.TwoDA("racialtypes");
        int levels = c.TotalLevel, skills = 0, feats = 0;
        if (race < 0 || race >= races.RowCount || race == c.Race || levels <= 0) return (0, 0);
        int perLevel = races.GetInt(c.Race, "ExtraSkillPointsPerLevel") - races.GetInt(race, "ExtraSkillPointsPerLevel");
        if (perLevel > 0)
        {
            int owed = perLevel * (levels - 1 + races.GetInt(c.Race, "FirstLevelSkillPointsMultiplier", 4));
            skills = Math.Max(0, owed - (int)c.Template.GetInt("SkillPoints"));
        }
        int extra = races.GetInt(c.Race, "ExtraFeatsAtFirstLevel") - races.GetInt(race, "ExtraFeatsAtFirstLevel");
        if (extra > 0) feats = extra;
        return (skills, feats);
    }

    /// <summary>The one local of a character that goes with it to another module: a VarTable of it, or an empty one.</summary>
    public static List<GffStruct> Carried(Creature c)
    {
        var list = new List<GffStruct>();
        foreach (string name in new[] { Local, FeatDebtLocal, SkillDebtLocal, ForkDragonRite.AspectLocal })
            if (c.Locals.Ints.TryGetValue(name, out int v) && v != 0)
                list.Add(new GffStruct(0).SetString("Name", name).SetDWord("Type", 1).SetInt("Value", v));
        return list;
    }
}
