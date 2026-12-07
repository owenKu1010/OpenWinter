using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Schools of magic a caster gives up (a fork addition, tabletop rules from the 3.5 Player's Handbook; under the
/// classic switch a specialist keeps the original's one fixed opposed school and nothing here applies to it).
/// <para>A specialist wizard chooses two schools to give up, a diviner one; divination itself can't be given up. It
/// can't learn, prepare or cast their spells, nor use scrolls or wands of them unless another of its classes has the
/// spell. It gets one more slot at each spell level it can cast, which takes only a spell of its specialty.</para>
/// <para>A prestige class can prohibit a school too (fork_banschool.2da: Feat, School = SPELL_SCHOOL_*, NoCast). That
/// only stops learning new arcane spells of it; what the creature already knows it can still prepare and cast, unless
/// the class's own rules forbid that too (NoCast = 1, and always under the classic switch).</para>
/// </summary>
public static class ForkSchools
{
    static bool Pnp(World w) => Combat.ForkClassRules.Pnp(w);

    /// <summary>The wizard-style classes that pick a school (classes.2da PickSchool).</summary>
    static bool PicksSchool(World w, int cls) => w.Resources.TwoDA("classes").GetInt(cls, "PickSchool") == 1;

    static bool Specialty(int school) => school is >= SpellTable.SchoolAbjuration and <= SpellTable.SchoolTransmutation;

    // ------------------------------------------------------------------ the specialist's choice

    /// <summary>How many schools a specialist of this school gives up (0 for a generalist or under the classic rules).</summary>
    public static int BarredNeeded(World w, int school) =>
        !Pnp(w) || !Specialty(school) ? 0 : school == SpellTable.SchoolDivination ? 1 : 2;

    /// <summary>Why these can't be the schools a specialist gives up, or null when they can.</summary>
    public static string? BarredError(World w, int school, IReadOnlyList<int> barred)
    {
        int needed = BarredNeeded(w, school);
        if (barred.Count != needed || barred.Distinct().Count() != needed) return $"Choose {needed} school{(needed == 1 ? "" : "s")} to give up.";
        if (barred.Any(b => !Specialty(b))) return "Choose schools of magic to give up.";
        if (barred.Contains(school)) return "You can't give up your own specialty.";
        if (barred.Contains(SpellTable.SchoolDivination)) return "Divination can't be given up.";
        return null;
    }

    /// <summary>For a character levelled by its package: the school's fixed opposite first, then others.</summary>
    public static List<int> DefaultBarred(World w, int school)
    {
        int needed = BarredNeeded(w, school);
        int opposed = needed == 0 ? -1 : w.Resources.TwoDA("spellschools").GetInt(school, "Opposition", -1);
        return new[] { opposed, SpellTable.SchoolEnchantment, SpellTable.SchoolIllusion, SpellTable.SchoolEvocation, SpellTable.SchoolNecromancy }
            .Where(b => Specialty(b) && b != school && b != SpellTable.SchoolDivination).Distinct().Take(needed).ToList();
    }

    /// <summary>Whether the class's own barred schools, rather than the school's fixed opposite, decide what it learns.</summary>
    public static bool ChoseBarred(World w, CreatureClass cc) => Pnp(w) && cc.Barred.Count > 0;

    /// <summary>PRC8's specialist-school window (prc_inc_function runs it under PRC_PNP_SPELL_SCHOOLS for a wizard without its school feats).</summary>
    public const string PrcSchoolWindow = "prc_pnp_shcc_s";

    /// <summary>
    /// Whether PRC8's school window is not to open: under the tabletop rules the school and the schools given up were
    /// chosen at character creation or level-up (ours), so PRC8 asking again would make a second, different choice.
    /// Under the classic rules PRC8's switch is the old version a host may pick, and its window opens as before.
    /// </summary>
    public static bool SkipsPrcWindow(World w, GameObject? target, string script) =>
        script.Equals(PrcSchoolWindow, StringComparison.OrdinalIgnoreCase) && Pnp(w)
        && target is Creature c && c.Classes.Any(cc => PicksSchool(w, cc.Class) && cc.School >= 0);

    // ------------------------------------------------------------------ learning and casting

    static bool Banned(World w, Creature c, int cls, int spell, bool casting)
    {
        if (cls < 0) return false;
        int school = SpellTable.School(w, spell, c);
        if (school <= 0) return false;
        if (Pnp(w) && c.Classes.FirstOrDefault(x => x.Class == cls)?.Barred.Contains(school) == true) return true;
        var table = w.Resources.TwoDA("fork_banschool");
        if (table.RowCount == 0 || w.Resources.TwoDA("classes").GetInt(cls, "Arcane") == 0) return false;
        for (int i = 0; i < table.RowCount; i++)
        {
            if (table.GetInt(i, "School", -1) != school) continue;
            if (casting && table.GetInt(i, "NoCast", 0) != 1 && Pnp(w)) continue;
            if (table.GetInt(i, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return true;
        }
        return false;
    }

    /// <summary>Whether the creature may add the spell to what its class knows.</summary>
    public static bool MayLearn(World w, Creature c, int cls, int spell) => !Banned(w, c, cls, spell, casting: false) && ForkBooks.SpellOpen(w, spell) && !ForkElementCaster.Barred(w, c, cls, spell);

    /// <summary>Whether the creature may cast a spell it already knows from that class.</summary>
    public static bool MayCast(World w, Creature c, int cls, int spell) => !Banned(w, c, cls, spell, casting: true);

    // ------------------------------------------------------------------ the extra slot

    /// <summary>The specialist's extra slot at each spell level it can cast: 1 or 0.</summary>
    public static int SpecialistSlots(World w, Creature c, int cls) =>
        Pnp(w) && PicksSchool(w, cls) && c.Classes.FirstOrDefault(x => x.Class == cls) is { } cc && Specialty(cc.School) ? 1 : 0;

    /// <summary>Whether preparing the spell in that slot still leaves one slot of the level to the specialty school.</summary>
    public static bool FitsSpecialistSlots(World w, Creature c, int classIndex, int level, int slot, int spell)
    {
        var cc = c.Classes[classIndex];
        if (SpecialistSlots(w, c, cc.Class) == 0 || SpellTable.School(w, spell, c) == cc.School) return true;
        int others = 0;
        var list = cc.Memorized[level];
        for (int i = 0; i < list.Count; i++)
            if (i != slot && list[i].Item1 >= 0 && !c.DomainSlots.Contains((classIndex, level, i)) && SpellTable.School(w, list[i].Item1, c) != cc.School)
                others++;
        return others < CreatureRules.SpellSlots(w, c, cc.Class, level) - 1;
    }

    // ------------------------------------------------------------------ scrolls and wands

    // BASE_ITEM_MAGICWAND, SCROLL, SPELLSCROLL, ENCHANTED_SCROLL, ENCHANTED_WAND.
    static readonly HashSet<int> ScrollsAndWands = [46, 54, 75, 105, 106];

    /// <summary>
    /// A scroll or wand holding a spell of a school the creature gave up as a specialist, unless another of its
    /// classes has the spell on its list.
    /// </summary>
    public static bool ItemBarred(World w, Creature c, Item item)
    {
        if (!Pnp(w) || !ScrollsAndWands.Contains(item.BaseItem) || !c.Classes.Any(x => x.Barred.Count > 0)) return false;
        foreach (var p in item.Properties)
        {
            if (!p.Valid || p.Type != Inventory.ItemRules.PropCastSpell) continue;
            int spell = w.Resources.TwoDA("iprp_spells").GetInt(p.SubType, "SpellIndex", -1);
            if (spell < 0) continue;
            int school = SpellTable.School(w, spell);
            if (!c.Classes.Any(x => x.Barred.Contains(school))) continue;
            bool another = c.Classes.Any(x => !x.Barred.Contains(school) && !PicksSchool(w, x.Class)
                && CreatureRules.SpellColumn(w, x.Class).Length > 0 && CreatureRules.SpellLevelForClass(w, x.Class, spell) >= 0);
            if (!another) return true;
        }
        return false;
    }
}
