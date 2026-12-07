using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What PRC8's character resources window shows (prc_nui_res_view), counted the way the spellbook counts it, for the
/// spellbook's and class panel's resources button: power points and psionic focus, each spontaneous caster's slots left of
/// each spell level, and the epic spell slots left. Null when the character has none of them (the button is not shown).
/// Only reads.
/// </summary>
public static class ClassResources
{
    /// <summary>PRC8's Epic Spellcasting feat (prc_feat_const FEAT_EPIC_SPELLCASTING) and the local its slots left are kept in (inc_epicspells).</summary>
    public const int FeatEpicSpellcasting = 4073;
    public const string EpicSlotsLocal = "nEpicSpellSlots";

    public static object? Summary(World w, Creature c)
    {
        object? points = null;
        int ppMax = 0, ppLeft = 0;
        foreach (var cl in c.Classes)
        {
            if (ForkPsionics.BookOf(w, cl.Class) != null) { ppMax = ForkPsionics.MaxPoints(w, c); ppLeft = ForkPsionics.PointsLeft(w, c); break; }
            if (PrcPsionics.Active(w, cl.Class)) { ppMax = PrcPsionics.MaxPoints(w, c); ppLeft = PrcPsionics.Points(c); break; }
        }
        if (ppMax > 0) points = new { left = ppLeft, max = ppMax, focused = ForkClassRules.PsionicallyFocused(c) };

        var classes = new List<object>();
        var classTable = w.Resources.TwoDA("classes");
        for (int ci = 0; ci < c.Classes.Count; ci++)
        {
            int cls = c.Classes[ci].Class;
            if (ForkPsionics.BookOf(w, cls) != null || PrcPsionics.Active(w, cls) || PrcKnownLearning.Handles(w, cls)) continue;
            if (!CreatureRules.IsSpellCaster(w, cls) || CreatureRules.MemorizesSpells(w, cls)) continue;
            var levels = new List<object>();
            for (int level = 0; level < 10; level++)
            {
                int max = CreatureRules.SpellSlots(w, c, cls, level);
                if (max <= 0) continue;
                levels.Add(new { level, left = level == 0 && w.UnlimitedCantrips ? max : CreatureRules.SlotsLeft(w, c, ci, level), max });
            }
            if (levels.Count == 0) continue;
            int name = classTable.GetInt(cls, "Name", -1);
            classes.Add(new { cls, arcane = Progression.ForkVariantEffects.IsArcane(w, c, cls), name = name >= 0 ? w.Resources.TlkString(unchecked((uint)name)) : classTable.Get(cls, "Label"), levels });
        }

        object? epic = CreatureRules.HasFeat(w, c, FeatEpicSpellcasting, ignoreUses: true)
            ? new { left = c.Locals.Ints.GetValueOrDefault(EpicSlotsLocal), max = EpicSlotLimit(w, c) }
            : null;

        return points == null && classes.Count == 0 && epic == null ? null : new { points, classes, epic };
    }

    /// <summary>
    /// inc_epicspells GetEpicSpellSlotLimit: Lore / 10, plus nSpellSlotBonus, minus nSpellSlotPenalty. Under the switch
    /// PRC_EPIC_PRIMARY_ABILITY_MODIFIER_RULE the casting ability takes Intelligence's place, which needs PRC8's epic caster
    /// tests (GetIsEpicSorcerer and the rest); then 0 is returned and only the slots left are shown.
    /// </summary>
    public static int EpicSlotLimit(World w, Creature c)
    {
        if (w.Module.Locals.Ints.GetValueOrDefault("PRC_EPIC_PRIMARY_ABILITY_MODIFIER_RULE") != 0) return 0;
        const int lore = 7;
        return CreatureRules.SkillRank(w, c, lore) / 10 + c.Locals.Ints.GetValueOrDefault("nSpellSlotBonus") - c.Locals.Ints.GetValueOrDefault("nSpellSlotPenalty");
    }

    /// <summary>PRC8's class windows this character can open through <c>prc-window</c> (request 618), the checks PRC8's own
    /// openers make: runescar scribing (Runescarred Berserker with Scribe Runescar), binder pacts (Binder or Bind Vestige).</summary>
    public static string[] Windows(World w, Creature c)
    {
        var list = new List<string>();
        if (CreatureRules.ClassLevel(c, 134) > 0 && CreatureRules.HasFeat(w, c, 2361, ignoreUses: true)) list.Add("runescar");
        if (CreatureRules.ClassLevel(c, 43) > 0 || CreatureRules.HasFeat(w, c, 9131, ignoreUses: true)) list.Add("binder");
        return [.. list];
    }
}
