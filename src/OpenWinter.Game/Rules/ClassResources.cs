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
            ? new { left = EpicSlotsLeft(w, c), max = EpicSlotLimit(w, c) }
            : null;

        return points == null && classes.Count == 0 && epic == null ? null : new { points, classes, epic };
    }

    /// <summary>The slots left as shown. PRC8's rest script counts the whole Lore skill, so under the engine's epic spells
    /// the count is held to the book's limit (the next cast writes it back).</summary>
    public static int EpicSlotsLeft(World w, Creature c)
    {
        int left = c.Locals.Ints.GetValueOrDefault(EpicSlotsLocal);
        bool held = ForkEpicSpells.Enabled(w) && w.Module.Locals.Ints.GetValueOrDefault("PRC_EPIC_PRIMARY_ABILITY_MODIFIER_RULE") == 0;
        // A Safe Time still waiting keeps the slot it was cast with.
        return held ? Math.Min(left, Math.Max(0, EpicSlotLimit(w, c) - (ForkEpicShields.HoldsSlot(w, c) ? 1 : 0))) : left;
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
        // The engine's epic spells go by the book: ranks in Knowledge (Lore here), not the skill's total.
        return (ForkEpicSpells.Enabled(w) ? CreatureRules.SkillRankBase(c, lore) : CreatureRules.SkillRank(w, c, lore)) / 10 + c.Locals.Ints.GetValueOrDefault("nSpellSlotBonus") - c.Locals.Ints.GetValueOrDefault("nSpellSlotPenalty");
    }

    /// <summary>PRC8's class windows this character can open through <c>prc-window</c> (request 618), the checks PRC8's own
    /// openers make: runescar scribing (Runescarred Berserker with Scribe Runescar), binder pacts (Binder or Bind Vestige).</summary>
    public static string[] Windows(World w, Creature c)
    {
        var list = new List<string>();
        if (CreatureRules.EffectiveClassLevel(c, 134) > 0 && CreatureRules.HasFeat(w, c, 2361, ignoreUses: true)) list.Add("runescar");
        if (CreatureRules.EffectiveClassLevel(c, 43) > 0 || CreatureRules.HasFeat(w, c, 9131, ignoreUses: true)) list.Add("binder");
        // Incarnum: the engine's soulmeld window (ForkIncarnumPanel) when the game plays it, else PRC8's incarnum, whose only
        // window is the incarnum page of PRC8's spellbook (the client then lets that spellbook through).
        if (ForkIncarnum.Enabled(w)) { if (ForkIncarnum.ClassesOf(w, c).Any() || ForkIncarnum.SoulMost(c) > 0) list.Add("incarnum"); }
        else if (HasIncarnumClass(w, c)) list.Add("prc-incarnum");
        return [.. list];
    }

    /// <summary>A class of fork_incarnum.2da (the meldshapers, numbered or by Label), whichever incarnum the game plays.</summary>
    static bool HasIncarnumClass(World w, Creature c)
    {
        var t = w.Resources.TwoDA(ForkIncarnum.Table);
        var classes = w.Resources.TwoDA("classes");
        for (int row = 0; row < t.RowCount; row++)
        {
            int cls = t.GetInt(row, "Class", -1);
            if (cls < 0 && t.Get(row, "Label") is { Length: > 0 } label and not "****") cls = classes.Find("Label", label);
            if (cls >= 0 && CreatureRules.EffectiveClassLevel(c, cls) > 0) return true;
        }
        return false;
    }
}
