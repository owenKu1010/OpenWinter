using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>Spell save DCs, damage bookkeeping and creature size.</summary>
public static partial class CreatureRules
{
    /// <summary>Spell school letter (spells.2da School) to Spell Focus, Greater and Epic Spell Focus feats.</summary>
    static readonly Dictionary<string, (int Focus, int Greater, int Epic)> SchoolFocus = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A"] = (35, 393, 610),
        ["C"] = (166, 394, 611),
        ["D"] = (167, 395, 612),
        ["E"] = (168, 396, 613),
        ["V"] = (169, 397, 614),
        ["I"] = (170, 398, 615),
        ["N"] = (171, 399, 616),
        ["T"] = (172, 400, 617),
    };

    /// <summary>Spell Focus bonus to a spell's save DC for a caster (best of focus / greater / epic): +1, +2 and +3
    /// by the 3.5 rules, whatever the module's ruleset.2da says; with the classic rules or the 3.0 ones, ruleset.2da's +2, +4 and +6.</summary>
    public static int SpellFocusBonus(World w, Creature c, int spell) =>
        SchoolFocus.TryGetValue(Spells.SpellTable.SchoolLetter(w, spell, c), out var f) ? FocusBonus(w, c, f) : 0;

    /// <summary>What inc_epicspells GetDCSchoolFocusAdjustment adds to an epic spell's save DC (2, 4 or 6 in any ruleset).</summary>
    public static int EpicFocusAdded(World w, Creature c, int spell) =>
        !SchoolFocus.TryGetValue(Spells.SpellTable.SchoolLetter(w, spell, c), out var f) ? 0
        : HasFeat(w, c, f.Epic, ignoreUses: true) ? 6 : HasFeat(w, c, f.Greater, ignoreUses: true) ? 4
        : HasFeat(w, c, f.Focus, ignoreUses: true) ? 2 : 0;

    static int FocusBonus(World w, Creature c, (int Focus, int Greater, int Epic) f)
    {
        bool v35 = Combat.ForkClassRules.Pnp(w) && !ForkEdition.Is30(w);
        if (HasFeat(w, c, f.Epic, ignoreUses: true)) return v35 ? 3 : Ruleset.Int(w, "FEAT_EPIC_SPELL_FOCUS_BONUS", 6);
        if (HasFeat(w, c, f.Greater, ignoreUses: true)) return v35 ? 2 : Ruleset.Int(w, "FEAT_GREATER_SPELL_FOCUS_BONUS", 4);
        if (HasFeat(w, c, f.Focus, ignoreUses: true)) return v35 ? 1 : Ruleset.Int(w, "FEAT_SPELL_FOCUS_BONUS", 2);
        return 0;
    }

    /// <summary>
    /// 这个施法者**每个学派**的专攻 DC 加成（Focus / Greater / Epic 取最高一档；0 的不返回）。
    /// 界面拿它把 DC 公式写全：法术专攻只影响对应学派，没法在「职业」这一层写成一个数。
    /// </summary>
    public static List<(int School, int Bonus)> SpellFocusBySchool(World w, Creature c)
    {
        var list = new List<(int, int)>();
        foreach (var (letter, f) in SchoolFocus)
        {
            int bonus = FocusBonus(w, c, f);
            if (bonus != 0) list.Add((Spells.SpellTable.SchoolOfLetter(letter), bonus));
        }
        return list;
    }

    /// <summary>
    /// GetSpellSaveDC: 10 + spell level (for the casting class, else innate) + casting ability modifier
    /// + spell focus, for the spell the object is casting (<see cref="GameObject.LastSpell"/>).
    /// Items and areas of effect carry an explicit DC.
    /// </summary>
    public static int SpellSaveDC(World w, GameObject caster)
    {
        var info = caster.LastSpell;
        if (info == null) return 10;
        if (info.SaveDC >= 0) return info.SaveDC;
        if (info.SpellLike && caster.Locals.Ints.GetValueOrDefault(ForkSpellLikeAbility.FixedDcLocal) is > 0 and var fixedDc && ForkRaceGaps.Tabletop(w)) return fixedDc;   // request 440: a web golem's web, DC 13
        var spells = w.Resources.TwoDA("spells");
        int innate = spells.GetInt(info.SpellId, "Innate");
        if (caster is not Creature c) return 10 + innate;
        var manifest = info.ClassType != NwRules.ClassInvalid ? ForkPsionics.BookOf(w, info.ClassType) : null;
        int level = info.DomainLevel > 0 ? info.DomainLevel
            : manifest != null || info.Copied && info.SpellLevel >= 0 ? info.SpellLevel
            : info.ClassType != NwRules.ClassInvalid ? SpellLevelFor(w, c, info.ClassType, info.SpellId) : -1;
        if (level < 0) level = innate;
        bool half = info.SpellLike && info.ClassType == NwRules.ClassInvalid && ForkSpellLikeAbility.HalfLevelDc(w, c);   // request 438
        if (half) level /= 2;
        int ability = manifest is { } book ? book.Ability
            : info.ClassType != NwRules.ClassInvalid
            ? PrcCastingAbility.DC(w, c, info.ClassType)
            : info.SpellLike && info.SlaDcAbility >= 0 ? info.SlaDcAbility
            : info.SpellLike && ForkSpellLikeAbility.DcAbility(w, c) is >= 0 and var slaAbility ? slaAbility
            : NwRules.AbilityCha;
        // request 719: an ability's DC (not a class's spell) may go by Intelligence
        int mod = ability >= 0 && !half ? info.SpellLike || info.ClassType == NwRules.ClassInvalid ? ForkTemplateWards.DcModifier(w, c, ability) : AbilityModifier(w, c, ability) : 0;
        return 10 + level + mod + ForkTemplateWards.DcBonus(w, c, info) + SpellFocusBonus(w, c, info.SpellId) + (manifest != null ? ForkPsionics.DcBonus(c) : ForkRaceWords.SaveDC(w, c, info, level, info.MetaMagicCast))
            + Nwnx.Plugins.RulesModifiers.SpellSaveDCBonus(w, c, info.SpellId) + ForkMagicBonus(w, c, MagicDc, info.SpellId)
            + ForkBonuses.ToSpellDc(w, c, ForkDescriptorResistance.Descriptors(w, c, info.SpellId))   // request 421
            + (manifest != null || info.SpellLike ? 0 : ForkRuneCircleCasting.SaveDc(w, c, info.SpellId))   // request 534: gnome-song circle
            + (info.ClassType != NwRules.ClassInvalid ? Spells.ForkElementCaster.SaveDc(w, c, info.ClassType, info.SpellId) : 0);   // request 716
    }

    /// <summary>
    /// Records a hit for GetLastDamager / GetDamageDealtByType / GetTotalDamageDealt. Damage code
    /// (effects, combat) calls this before running the OnDamaged event.
    /// </summary>
    public static void RecordDamage(GameObject target, GameObject? damager, IReadOnlyDictionary<int, int> damageByType)
    {
        target.LastDamager = damager?.Id ?? GameObject.InvalidId;
        if (target is Creature hurt && damageByType.Values.Any(v => v > 0)) hurt.DetectAlertPending = true;
        target.LastDamageByType.Clear();
        foreach (var (type, amount) in damageByType) target.LastDamageByType[type] = amount;
    }

    /// <summary>GetCreatureSize: the creature's size, from its appearance when the template doesn't say.</summary>
    public static int CreatureSize(World w, Creature c)
    {
        EnsureInit(w, c);
        return c.Size;
    }

    /// <summary>Size category of an appearance (appearance.2da SIZECATEGORY).</summary>
    public static int AppearanceSize(World w, int appearance) =>
        w.Resources.TwoDA("appearance").GetInt(appearance, "SIZECATEGORY", 3);
}
