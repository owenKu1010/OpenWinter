using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Typed reads of spells.2da: range, school, components, timing, visuals and the impact script.
/// </summary>
public static class SpellTable
{
    // SPELL_SCHOOL_*
    public const int SchoolGeneral = 0, SchoolAbjuration = 1, SchoolConjuration = 2, SchoolDivination = 3, SchoolEnchantment = 4,
        SchoolEvocation = 5, SchoolIllusion = 6, SchoolNecromancy = 7, SchoolTransmutation = 8;

    /// <summary>Touch range in metres (melee reach).</summary>
    public const float TouchRange = 2.25f;

    public static TwoDA Table(World w) => w.Resources.TwoDA("spells");

    public static string Get(World w, int spell, string column) => Table(w).Get(spell, column);

    public static bool Exists(World w, int spell) =>
        spell >= 0 && spell < Table(w).RowCount && Table(w).Get(spell, "Label").Length > 0;

    /// <summary>Casting range in metres from the Range column (P personal, T touch, S short, M medium, L long, I infinite).</summary>
    public static float Range(World w, int spell) => RangeOfCode(w, Get(w, spell, "Range"));

    /// <summary>fork_spellrange.2da: a spell's own range in feet (Spell, Base, PerLevel, Div, Class), PnP only.</summary>
    public const string RangeTable = "fork_spellrange";
    const float MetresPerFoot = 0.3048f;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TwoDA, Dictionary<int, List<int>>> RangeRows = new();

    /// <summary>
    /// The range of a spell this caster casts, in metres. Under the tabletop rules (<see cref="PnpRule.SpellRange"/>)
    /// a fork_spellrange row (an optional Feat column: only for casters with that feat, and it wins) gives Base + PerLevel × (level / Div) feet, the level being the caster's level in Class
    /// (empty: the caster level); else close is 25 feet + 5 per two caster levels, medium 100 + 10 per level and long
    /// 400 + 40 per level (PHB p.148). Otherwise, or with no caster level, ranges.2da as ever.
    /// </summary>
    public const string TouchReachLocal = "OW_TOUCH_REACH";

    public static float Range(World w, int spell, GameObject? caster, int casterLevel)
    {
        float range = RangeUnmodified(w, spell, caster, casterLevel);
        // Request 696: OW_TOUCH_REACH (feet), a caster that delivers touch spells from farther than 5 feet (a chameleon creature's tongue).
        if (caster is Creature reaching && reaching.Locals.Ints.GetValueOrDefault(TouchReachLocal) is > 5 and var feet && Get(w, spell, "Range").Equals("T", StringComparison.OrdinalIgnoreCase))
            range += (feet - 5) * 0.3048f;
        // Request 611: fork_magic Kind RANGE, a percent added to the range of the spells a creature with the feat casts (Bonus 50: half again as far).
        if (caster is Creature mage && range > 0 && w.Pnp(PnpRule.SpellRange) && CreatureRules.ForkMagicBonus(w, mage, CreatureRules.MagicRange, spell) is not 0 and var percent)
            range *= Math.Max(0f, 1f + percent / 100f);
        return range;
    }

    static float RangeUnmodified(World w, int spell, GameObject? caster, int casterLevel)
    {
        if (caster is not Creature c || !w.Pnp(PnpRule.SpellRange)) return Range(w, spell);
        var table = w.Resources.TwoDA(RangeTable);
        var rows = RangeRows.GetValue(table, t =>
        {
            var map = new Dictionary<int, List<int>>();
            for (int r = 0; r < t.RowCount; r++)
                if (t.GetInt(r, "Spell", -1) is int s and >= 0)
                {
                    if (!map.TryGetValue(s, out var list)) map[s] = list = new List<int>();
                    list.Add(r);
                }
            return map;
        });
        // A row with a Feat only counts for a caster who has that feat and then wins over the plain row (E84).
        int row = -1;
        if (rows.TryGetValue(spell, out var candidates))
            foreach (int r in candidates)
            {
                int feat = table.GetInt(r, "Feat", -1);
                if (feat < 0) { if (row < 0) row = r; }
                else if (CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) { row = r; break; }
            }
        if (row >= 0)
        {
            int cls = table.GetInt(row, "Class", -1);
            int level = cls >= 0 ? c.Classes.FirstOrDefault(k => k.Class == cls)?.Level ?? 0 : casterLevel;
            int div = Math.Max(1, table.GetInt(row, "Div", 1));
            float feet = table.GetFloat(row, "Base", 0) + table.GetFloat(row, "PerLevel", 0) * (Math.Max(0, level) / div);
            return Math.Max(0, feet) * MetresPerFoot;
        }
        if (casterLevel <= 0) return Range(w, spell);
        return Get(w, spell, "Range").ToUpperInvariant() switch
        {
            "S" => (25 + 5 * (casterLevel / 2)) * MetresPerFoot,
            "M" => (100 + 10 * casterLevel) * MetresPerFoot,
            "L" => (400 + 40 * casterLevel) * MetresPerFoot,
            _ => Range(w, spell),
        };
    }

    /// <summary>Module-resolved ranges.2da spell rows; infinite/unknown codes retain their existing fallback.</summary>
    public static float RangeOfCode(World world, string code)
    {
        int row = code.ToUpperInvariant() switch { "P" => 0, "T" => 1, "S" => 2, "M" => 3, "L" => 4, _ => -1 };
        float fallback = RangeOfCode(code);
        if (row < 0) return fallback;
        float value = world.Resources.TwoDA("ranges").GetFloat(row, "PrimaryRange", fallback);
        return float.IsFinite(value) && value >= 0 ? value : fallback;
    }

    public static float RangeOfCode(string code) => code.ToUpperInvariant() switch
    {
        "P" => 0f,
        "T" => TouchRange,
        "S" => 8f,
        "M" => 20f,
        "L" => 40f,
        "I" => 1000f,
        _ => 8f,
    };

    public static bool IsPersonal(World w, int spell) => Get(w, spell, "Range").Equals("P", StringComparison.OrdinalIgnoreCase);

    /// <summary>SPELL_SCHOOL_* of a spell (School column letter).</summary>
    public static int School(World w, int spell) => SchoolOfLetter(Get(w, spell, "School"));

    /// <summary>fork_spellschool.2da (E67): Spell, School (the letter), Feat (optional): the spell counts as that school, for a caster with the feat, or for everyone without a Feat.</summary>
    public const string SchoolTable = "fork_spellschool";

    /// <summary>The school letter of a spell as this caster casts it: spells.2da's, or a fork_spellschool row's (the first the caster qualifies for).</summary>
    public static string SchoolLetter(World w, int spell, GameObject? caster)
    {
        string letter = Get(w, spell, "School");
        if (spell < 0 || w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) return letter;
        if (caster != null && ChosenSchool(caster, spell) is { } chosen) return chosen;
        var t = w.Resources.TwoDA(SchoolTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Spell", -1) != spell || t.Get(r, "School").Trim() is not { Length: > 0 } to || to == "****") continue;
            int feat = t.GetInt(r, "Feat", -1);
            if (feat >= 0 && !(caster is Creature c && CreatureRules.HasFeat(w, c, feat, ignoreUses: true))) continue;
            return to;
        }
        return letter;
    }

    /// <summary>The creature string that keeps the spells a character chose to count as a school (request 456, 11): "spell:letter;spell:letter".</summary>
    public const string ChosenSchoolLocal = "OW_SPELLSCHOOL";

    /// <summary>The school letter the character made of this spell, or null.</summary>
    public static string? ChosenSchool(GameObject who, int spell)
    {
        if (!who.Locals.Strings.TryGetValue(ChosenSchoolLocal, out var text) || text.Length == 0) return null;
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
            if (part.Split(':') is [var s, var l] && int.TryParse(s, out int n) && n == spell && l.Length > 0) return l;
        return null;
    }

    /// <summary>Makes the spell count as the school for the character for good (replacing an earlier choice for it).</summary>
    public static void SetSchool(GameObject who, int spell, string letter)
    {
        var kept = who.Locals.Strings.GetValueOrDefault(ChosenSchoolLocal, "").Split(';', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith(spell + ":")).ToList();
        kept.Add(spell + ":" + letter);
        who.Locals.Strings[ChosenSchoolLocal] = string.Join(";", kept);
        who.Locals.Touch(ChosenSchoolLocal);
    }

    /// <summary>Takes back what <see cref="SetSchool"/> chose for the spell: it counts as its own school again.</summary>
    public static void ClearSchool(GameObject who, int spell)
    {
        var kept = who.Locals.Strings.GetValueOrDefault(ChosenSchoolLocal, "").Split(';', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith(spell + ":")).ToList();
        if (kept.Count > 0) who.Locals.Strings[ChosenSchoolLocal] = string.Join(";", kept); else who.Locals.Strings.Remove(ChosenSchoolLocal);
        who.Locals.Touch(ChosenSchoolLocal);
    }

    /// <summary>SPELL_SCHOOL_* of a spell as this caster casts it (<see cref="SchoolLetter"/>).</summary>
    public static int School(World w, int spell, GameObject? caster) => SchoolOfLetter(SchoolLetter(w, spell, caster));

    public static int SchoolOfLetter(string letter) => letter.ToUpperInvariant() switch
    {
        "A" => SchoolAbjuration,
        "C" => SchoolConjuration,
        "D" => SchoolDivination,
        "E" => SchoolEnchantment,
        "V" => SchoolEvocation,
        "I" => SchoolIllusion,
        "N" => SchoolNecromancy,
        "T" => SchoolTransmutation,
        _ => SchoolGeneral,
    };

    public static int Innate(World w, int spell) => Table(w).GetInt(spell, "Innate", 0);

    /// <summary>fork_spellcomp (Spell, Gold, XP): a spell's costly material component and XP component (PHB 3.5).</summary>
    public const string ComponentTable = "fork_spellcomp";

    /// <summary>The gold value of the spell's costly material component (fork_spellcomp Gold); 0 for none. A focus is not counted.</summary>
    public static int ComponentGold(World w, int spell) => Component(w, spell, "Gold");

    /// <summary>The spell's XP component (fork_spellcomp XP); 0 for none.</summary>
    public static int ComponentXp(World w, int spell) => Component(w, spell, "XP");

    /// <summary>A cost that grows (fork_spellcomp Per, PerGold, PerXP, MinXP; see <see cref="Rules.ForkPreCast.Cost"/>).</summary>
    public static (int Per, int PerGold, int PerXp, int MinXp) ComponentScale(World w, int spell) =>
        Row(w, spell) is int r && w.Resources.TwoDA(ComponentTable) is var t
            ? (t.GetInt(r, "Per", 0), Math.Max(0, t.GetInt(r, "PerGold", 0)), Math.Max(0, t.GetInt(r, "PerXP", 0)), Math.Max(0, t.GetInt(r, "MinXP", 0)))
            : (0, 0, 0, 0);

    /// <summary>The spell's focus (fork_spellcomp Focus: an item's tag or blueprint, held, not spent); "" for none.</summary>
    public static string ComponentFocus(World w, int spell) =>
        Row(w, spell) is int r && w.Resources.TwoDA(ComponentTable).Get(r, "Focus") is { } f && f != "****" ? f.Trim() : "";

    /// <summary>Unpriced components (fork_spellcomp M: 1 materials or focus from a pouch; DF: 1 and a divine focus, 2 "M/DF").</summary>
    public static (int M, int DF) ComponentPouch(World w, int spell) =>
        Row(w, spell) is int r && w.Resources.TwoDA(ComponentTable) is var t ? (t.GetInt(r, "M", 0), t.GetInt(r, "DF", 0)) : (0, 0);

    static int Component(World w, int spell, string column) =>
        Row(w, spell) is int r ? Math.Max(0, w.Resources.TwoDA(ComponentTable).GetInt(r, column, 0)) : 0;

    static int? Row(World w, int spell)
    {
        var t = w.Resources.TwoDA(ComponentTable);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell) return r;
        return null;
    }
    public static bool Hostile(World w, int spell) => Table(w).GetInt(spell, "HostileSetting", 0) == 1;
    public static bool Verbal(World w, int spell) => Get(w, spell, "VS").Contains('v', StringComparison.OrdinalIgnoreCase);
    public static bool Somatic(World w, int spell) => Get(w, spell, "VS").Contains('s', StringComparison.OrdinalIgnoreCase);
    public static string ImpactScript(World w, int spell) => Get(w, spell, "ImpactScript");
    /// <summary>UserType: 1 spell, 2 special ability, 3 feat, 4 item power.</summary>
    public static int UserType(World w, int spell) => Table(w).GetInt(spell, "UserType", 1);
    /// <summary>Bit mask of METAMAGIC_* the spell accepts.</summary>
    public static int MetaMagicMask(World w, int spell)
    {
        int mask = Table(w).GetInt(spell, "MetaMagic", 0);
        // Persistent Spell is for spells with a personal range; a module's table lists every lasting spell.
        return (mask & Rules.ForkMetaMagic.Persistent) != 0 && (!IsPersonal(w, spell) || IsTimeStop(w, spell)) ? mask & ~Rules.ForkMetaMagic.Persistent : mask;
    }

    /// <summary>
    /// Time Stop, or its row in a class's own spellbook (Sorcerer_Time_Stop). It can't be made persistent for now: a provisional
    /// ruling. The 3.5 text doesn't rule it out (personal range, 1d4+1 rounds); the only ground is a 3.0 FAQ answer known
    /// second hand. With PRC's local time stop a persistent one would stop everyone near the caster for a day.
    /// </summary>
    static bool IsTimeStop(World w, int spell)
    {
        var label = Get(w, spell, "Label");
        return label.Equals("Time_Stop", StringComparison.OrdinalIgnoreCase) || label.EndsWith("_Time_Stop", StringComparison.OrdinalIgnoreCase);
    }
    public static bool SpontaneouslyCast(World w, int spell) => Table(w).GetInt(spell, "SpontaneouslyCast", 0) != 0;
    public static int Counter1(World w, int spell) => Table(w).GetInt(spell, "Counter1", -1);
    public static int Counter2(World w, int spell) => Table(w).GetInt(spell, "Counter2", -1);
    public static bool UsesConcentration(World w, int spell) => Table(w).GetInt(spell, "UseConcentration", 1) != 0;

    /// <summary>Conjuring time in seconds (ConjTime, milliseconds).</summary>
    public static float ConjureSeconds(World w, int spell) => Math.Max(0, Table(w).GetInt(spell, "ConjTime", 0)) / 1000f;
    /// <summary>Recovery after release, in seconds (CastTime, milliseconds). Release itself takes 0.5 seconds.</summary>
    public static float CastSeconds(World w, int spell) => Math.Max(0, Table(w).GetInt(spell, "CastTime", 0)) / 1000f;

    /// <summary>Whether the spell fires a projectile (Proj column).</summary>
    public static bool HasProjectile(World w, int spell) => Table(w).GetInt(spell, "Proj", 0) != 0 && Get(w, spell, "ProjModel").Length > 0;

    /// <summary>ANIMATION_LOOPING_CONJURE1/2 for the ConjAnim column ("hand" / "head"), or -1.</summary>
    public static int ConjureAnimation(string conjAnim) => conjAnim.ToLowerInvariant() switch
    {
        "hand" => 18,
        "head" => 19,
        _ => -1,
    };

    /// <summary>The cast clip for the CastAnim column ("castout", "castself", ...); "" for none.</summary>
    public static string CastClip(string castAnim) => castAnim.ToLowerInvariant() switch
    {
        "out" => "castout",
        "touch" or "point" => "castpoint",
        "up" => "castup",
        "self" => "castself",
        "area" => "castarea",
        _ => "",
    };

    /// <summary>ANIMATION_LOOPING_CAST* for the CastAnim column, or -1.</summary>
    public static int CastAnimation(string castAnim) => castAnim.ToLowerInvariant() switch
    {
        "out" => 23,
        "touch" or "point" => 24,
        "up" => 25,
        "self" => 26,
        "area" => 27,
        _ => -1,
    };

    /// <summary>
    /// PROJECTILE_PATH_TYPE_* name for a ProjType value (homing, ballistic, ...), honouring a script override (1-4).
    /// An empty ProjType is "default": it flies at the plain logarithmic speed, like ballistic (projectile_paths).
    /// </summary>
    public static string ProjectilePath(string projType, int overridePath) => overridePath switch
    {
        1 => "homing",
        2 => "ballistic",
        3 => "highballistic",
        4 => "accelerating",
        _ => projType.Length > 0 && projType != "****" ? projType.ToLowerInvariant() : "default",
    };

    /// <summary>Script path types the cast actions accept: 0 (spells.2da) to 4 (accelerating); above that the
    /// cast command does nothing (projectile_paths path5).</summary>
    public const int MaxScriptProjectilePath = 4;

    /// <summary>
    /// Seconds from a spell's release to its impact (measured by parity suites projectile_paths,
    /// projectile_near_boundary, projectile_clock and projectile_spiral_short):
    /// distance d (3-D, measured once at release) over a speed of 3 ln(d) + 2 m/s, doubled for homing, x1.5 for
    /// accelerating and x0.8 for bounce, in single precision and truncated to whole milliseconds. High ballistic and
    /// linked take a flat 2 s; spiral adds 2.5 s. A speed of zero or less (d &lt;= e^(-2/3), about 0.513 m) gives 1 ms,
    /// spiral included. There is no upper bound: at 0.5145 m the original took 81 s.
    /// Script-generated MIRVs have their own timing.
    /// </summary>
    public static float ProjectileFlightTime(float distance, string path)
    {
        const float immediate = 0.001f;
        if (path == "highballistic") return 2f;
        if (!float.IsFinite(distance) || distance <= 0) return immediate;
        // Linked flies at half the distance per second.
        if (path == "linked") return 2f;
        float speed = (3f * MathF.Log(distance) + 2f) * path switch
        {
            "homing" => 2f,
            "accelerating" => 1.5f,
            "bounce" => 0.8f,
            _ => 1f,
        };
        if (!(speed > 0)) return immediate;
        float ms = MathF.Floor(distance / speed * 1000f);
        if (!float.IsFinite(ms)) return immediate;
        float seconds = ms / 1000f;
        return path == "spiral" ? seconds + 2.5f : seconds;
    }

    /// <summary>Existing script/MIRV logarithmic timing, separate from spell path factors.</summary>
    public static float ProjectileFlightTime(float distance)
    {
        if (distance <= 1f) return 0.1f;
        return Math.Max(0.1f, distance / (3f * MathF.Log(distance) + 2f));
    }
}
