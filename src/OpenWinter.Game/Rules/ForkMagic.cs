using System.Globalization;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Caster level and saving throw modifiers by spell descriptor, subschool or school (a fork addition), from the
/// module's fork_magic.2da; descriptors and subschools are the ones the module lists in prc_spells.2da (PRC8).
/// A module without the table is unaffected, and the module local <c>OW_RULES_CLASSIC</c> switches it off.
///
/// Columns: Race (RACIAL_TYPE_*), Feat, Local (a creature local that must be set), Kind (CL, SAVE, RESONANCE, DC or DURATION: DC adds to the save DC of the spells the creature casts, e.g. illusions and so the difficulty of seeing through them; RANGE is a percent added to the range of the spells it casts (PnP spell range); IGNORERESIST is how many points of energy resistance the damage of those spells passes (Evoker Overcome Resistance); DURATION is a percent added to the duration of the spells it casts, read by scripts with OW_SpellDurationPercent),
/// Descriptor and Subschool (hex bit masks), School (spells.2da letter), Caster (saves only: the elemental
/// subtype the caster must have, e.g. Water; see <see cref="ForkRaceGaps"/>), CapToLevel (1: a caster level bonus never takes
/// the caster level past the character's hit dice), CasterRace (saves only: RACIAL_TYPE_* the caster must have), Save (saves only:
/// 1 Fortitude, 2 Reflex, 3 Will: the one saving throw the row is for; a drow's +2 is on Will saves against spells), Bonus (0 with a Local: the local's value), PerLevels (the bonus grows by one for every so many character levels). **** means "any"; a row must name who
/// it is for (Race, Feat or Local) and may narrow the spells (School, else Descriptor, else Subschool). Matching rows
/// add up.
/// </summary>
public static partial class CreatureRules
{
    /// <summary>The local PRC8's PRCGetCasterLevel adds to every caster level it works out.</summary>
    public const string CasterLevelAdjustment = "PRC_CASTERLEVEL_ADJUSTMENT";

    public const string MagicCasterLevel = "CL", MagicSave = "SAVE", MagicResonance = "RESONANCE", MagicDc = "DC", MagicDuration = "DURATION", MagicRange = "RANGE", MagicIgnoreResist = "IGNORERESIST";

    /// <param name="versus">For saves, who cast the spell.</param>
    /// <param name="casterLevel">For caster levels, the level before the bonus, or 0 when unknown.</param>
    /// <param name="save">For saves, which one is rolled (1-3), or 0 when unknown: rows for one save then don't count.</param>
    public static int ForkMagicBonus(World w, Creature c, string kind, int spell, GameObject? versus = null, int casterLevel = 0, int save = 0)
    {
        int total = 0;
        foreach (var (t, r) in ForkMagicRows(w, c, kind, spell))
        {
            if (t.Get(r, "Caster") is { Length: > 0 } needed && !CasterLooksLike(w, versus, needed)) continue;
            if (t.GetInt(r, "CasterRace", -1) is >= 0 and var casterRace && CasterOf(w, versus)?.Race != casterRace) continue;
            if (t.GetInt(r, "Save", 0) is > 0 and var only && only != save) continue;
            if (!SpellMatches(w, kind is MagicCasterLevel or MagicDc or MagicDuration ? c : null, t, r, spell)) continue;
            int bonus = t.GetInt(r, "Bonus", 0);
            if (bonus == 0 && t.Get(r, "Local") is { Length: > 0 } local) bonus = c.Locals.Ints.GetValueOrDefault(local);
            // PerLevels: one more for every so many levels of the character (an elemental-blooded race's +1 per five)
            if (bonus != 0 && t.GetInt(r, "PerLevels", 0) is > 0 and var per) bonus += Math.Sign(bonus) * (c.TotalLevel / per);
            if (t.GetInt(r, "CapToLevel", 0) != 0 && casterLevel > 0) bonus = Math.Min(bonus, Math.Max(0, c.TotalLevel - casterLevel));
            total += bonus;
        }
        if (kind == MagicCasterLevel) total -= ForkRacePact.CasterPenalty(w, c) + ForkLegacyCost.CasterLevel(c);   // 697: a legacy's personal cost
        return total;
    }

    /// <summary>Creature local int: percent chance its spells fail (E42, an anti-magic style hindrance a script puts on the caster); added to the arcane and effect failure.</summary>
    public const string SpellFailLocal = "OW_SPELL_FAIL";

    /// <summary>Request 765: percent chance a spell with a verbal component, not silenced by metamagic, fails.</summary>
    public const string SpellFailVerbalLocal = "OW_SPELL_FAIL_VERBAL";

    public static int ForkVerbalFailure(World w, Creature c) =>
        w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0 ? 0 : Math.Clamp(c.Locals.Ints.GetValueOrDefault(SpellFailVerbalLocal), 0, 100);

    /// <summary>The percent OW_SPELL_FAIL adds to this creature's spell failure (0 to 100; none under the classic rules).</summary>
    public static int ForkSpellFailure(World w, Creature c) =>
        w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0 ? 0 : Math.Clamp(c.Locals.Ints.GetValueOrDefault(SpellFailLocal), 0, 100);

    /// <summary>
    /// fork_spellac.2da (E58): Feat, Bonus. The AC a creature with the feat adds only against touch attacks spells and
    /// rays make (the scripted TouchAttack), not against weapons. Adds up; none under the classic rules. Optional (request 456, 6): Class with Start and Every (the bonus is Bonus times 1 plus a step each Every levels of that class from Start), Dodge 1 (not counted when the target has lost its Dex bonus).
    /// </summary>
    public static int ForkSpellAc(World w, GameObject target, bool deniedDex = false)
    {
        if (target is not Creature c || w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) return 0;
        var t = w.Resources.TwoDA("fork_spellac");
        int total = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Feat", -1) is not (>= 0 and var feat) || !HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (deniedDex && t.GetInt(r, "Dodge", 0) != 0) continue;     // request 456, 6: a dodge bonus is lost with the Dex bonus
            int bonus = t.GetInt(r, "Bonus", 0);
            if (t.GetInt(r, "Class", -1) is >= 0 and var cls)             // grows with the class: Bonus at Start (default 1), one more each Every (default 3) levels after
            {
                int level = ClassLevel(c, cls), start = Math.Max(1, t.GetInt(r, "Start", 1)), every = Math.Max(1, t.GetInt(r, "Every", 3));
                bonus = level < start ? 0 : bonus * (1 + (level - start) / every);
            }
            total += bonus;
        }
        return total;
    }

    public const string MagicPossession = "POSSESSION";

    /// <summary>
    /// What a creature adds to its saves against being possessed (request 98; ForkPossession): fork_magic.2da and
    /// fork_class_magic.2da rows of Kind POSSESSION for it (Bonus, or the Local's value when Bonus is 0), whatever the
    /// spell, and its own local int OW_POSSESSION_SAVE. Classic rules: 0.
    /// </summary>
    public static int ForkPossessionBonus(World w, Creature c)
    {
        int total = c.Locals.Ints.GetValueOrDefault(PossessionSaveLocal);
        foreach (var (t, r) in ForkMagicRows(w, c, MagicPossession, 0))
        {
            int bonus = t.GetInt(r, "Bonus", 0);
            if (bonus == 0 && t.Get(r, "Local") is { Length: > 0 } local) bonus = c.Locals.Ints.GetValueOrDefault(local);
            total += bonus;
        }
        return w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0 ? 0 : total;
    }

    /// <summary>Creature local int: a bonus to its saves against possession (request 98).</summary>
    public const string PossessionSaveLocal = "OW_POSSESSION_SAVE";

    /// <summary>The table rows of a kind that apply to this creature.</summary>
    static IEnumerable<(Aurora.Formats.TwoDA Table, int Row)> ForkMagicRows(World w, Creature c, string kind, int spell)
    {
        if (spell < 0 || w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) yield break;
        // fork_magic.2da comes with the races; fork_class_magic.2da (same columns) with the restored classes.
        foreach (var t in new[] { w.Resources.TwoDA("fork_magic"), w.Resources.TwoDA("fork_class_magic") })
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!t.Get(r, "Kind").Equals(kind, StringComparison.OrdinalIgnoreCase)) continue;
            int race = t.GetInt(r, "Race", -1), feat = t.GetInt(r, "Feat", -1);
            string local = t.Get(r, "Local");
            if (race < 0 && feat < 0 && local.Length == 0) continue;
            if (race >= 0 && ForkRaceOverlay.TraitRace(c) != race) continue;
            if (feat == FeatLucidBuffer) continue;                                 // in RollSave, under both rules
            if (feat >= 0 && !HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (local.Length > 0 && c.Locals.Ints.GetValueOrDefault(local) == 0) continue;
            yield return (t, r);
        }
    }

    static bool CasterLooksLike(World w, GameObject? versus, string needed) =>
        CasterOf(w, versus) is { } by && ForkRaceGaps.HasSubtype(w, by, needed);

    internal static Creature? CasterOf(World w, GameObject? versus) =>
        (versus is AreaOfEffect area ? w.Get(area.Creator) : versus) as Creature;

    static readonly string[] RuneWords = { "glyph", "rune", "sigil", "symbol" };

    /// <summary>
    /// Glyphic Resonance (RESONANCE rows): against spells with glyph, rune, sigil or symbol in their name a creature
    /// whose hit dice reach the caster level is immune; below it, it saves at the row's penalty. Returns null when the
    /// spell isn't such a spell for this creature, else (immune, penalty).
    /// </summary>
    public static (bool Immune, int Penalty)? Resonance(World w, Creature c, int spell, GameObject? versus)
    {
        foreach (var (t, r) in ForkMagicRows(w, c, MagicResonance, spell))
        {
            string name = w.Resources.TwoDA("spells").Get(spell, "Label");
            if (!RuneWords.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase))) return null;
            int casterLevel = versus?.LastSpell?.CasterLevel ?? 0;
            if (casterLevel <= 0) casterLevel = CasterOf(w, versus)?.TotalLevel ?? 0;
            if (casterLevel <= 0) return null;
            return c.TotalLevel >= casterLevel ? (true, 0) : (false, t.GetInt(r, "Bonus", -4));
        }
        return null;
    }

    internal static bool SpellMatchesRow(World w, Creature? caster, Aurora.Formats.TwoDA t, int row, int spell) => SpellMatches(w, caster, t, row, spell);

    static bool SpellMatches(World w, Creature? caster, Aurora.Formats.TwoDA t, int row, int spell)
    {
        string school = t.Get(row, "School");
        if (school.Length > 0) return Spells.SpellTable.SchoolLetter(w, spell, caster).Equals(school, StringComparison.OrdinalIgnoreCase);
        var spells = w.Resources.TwoDA("prc_spells");
        int descriptor = Hex(t.Get(row, "Descriptor"));
        if (descriptor != 0)
        {
            // A script may name the descriptors of what it is casting itself (PRC8's SetDescriptor).
            int has = caster?.Locals.Ints.GetValueOrDefault("PRC_Descriptor") ?? 0;
            if (has == 0 && spell < spells.RowCount) has = Hex(spells.Get(spell, "Descriptor"));
            has = ForkMetaMagic.WithExaltedDescriptor(w, ForkMetaMagic.SubstituteDescriptor(has, w.System<Spells.SpellSystem>().EnergyInForce));
            return (has & descriptor) != 0;
        }
        int subschool = Hex(t.Get(row, "Subschool"));
        if (subschool != 0) return spell < spells.RowCount && (Hex(spells.Get(spell, "Subschool")) & subschool) != 0;
        return true; // no spell column filled in: every spell
    }

    internal static int Hex(string value)
    {
        var s = value.AsSpan().Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int n) ? n : 0;
    }
}
