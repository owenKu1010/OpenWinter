using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Nondetection (PHB p257; a fork addition, tabletop rules: the module local OW_RULES_CLASSIC turns it off). A creature
/// that has it is hard to reach with divinations: the caster rolls d20 + caster level against 11 + the level of the
/// nondetection (15 + when the creature gave it to itself), and failing, the divination does nothing to that creature.
///
/// Who has it: fork_nondetect.2da (Feat, Level, Self): a creature with the feat; Level is the level of the nondetection
/// (**** or 0: the creature's hit dice, as a deep gnome's), Self 1 the harder 15. The creature locals OW_NONDETECT (the
/// level) and OW_NONDETECT_SELF (1) are for a spell script. The best difficulty counts.
///
/// Items (接口 309, sequester), doors and placeables (接口 325; both rule sets): one with the same locals has the same
/// difficulty, against a Divination spell cast at it and OW_CanDivine. Only the locals, no feats or table.
///
/// What it stops: a spell of the Divination school cast at the creature (through spell resistance, as an immunity), and
/// See Invisibility and True Seeing on an observer: checked once for each such effect and creature, and failing, that
/// effect doesn't show the observer this creature (invisible, hiding).
/// </summary>
public static class ForkNondetection
{
    public const string LevelLocal = "OW_NONDETECT", SelfLocal = "OW_NONDETECT_SELF";
    public const int BaseDc = 11, SelfDc = 15;

    /// <summary>The d20 (1-20). Tests set it.</summary>
    public static Func<int>? Dice;

    static readonly ConditionalWeakTable<Effect, Dictionary<uint, bool>> _checked = new();

    /// <summary>The difficulty of reaching the creature with a divination: 0 when it has no nondetection.</summary>
    public static int Difficulty(World w, Creature c)
    {
        if (!ForkRaceGaps.Tabletop(w)) return 0;
        int best = 0;
        if (c.Locals.Ints.GetValueOrDefault(LevelLocal) is > 0 and var level)
            best = (c.Locals.Ints.GetValueOrDefault(SelfLocal) != 0 ? SelfDc : BaseDc) + level;
        if (LegacyAbilities.NondetectionLevel(c) is > 0 and var legacy) best = Math.Max(best, BaseDc + legacy);   // request 718
        var t = w.Resources.TwoDA("fork_nondetect");
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Feat", -1) is not (>= 0 and var feat) || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            int by = t.GetInt(r, "Level", 0) is > 0 and var fixedLevel ? fixedLevel : c.TotalLevel;
            best = Math.Max(best, (t.GetInt(r, "Self", 0) != 0 ? SelfDc : BaseDc) + by);
        }
        return best;
    }

    /// <summary>The same for an item (接口 309), door or placeable (接口 325): its own locals, under both rule sets.</summary>
    public static int Difficulty(GameObject thing) => thing is Item or Door or Placeable
        && thing.Locals.Ints.GetValueOrDefault(LevelLocal) is > 0 and var level
            ? (thing.Locals.Ints.GetValueOrDefault(SelfLocal) != 0 ? SelfDc : BaseDc) + level : 0;

    static int Roll() => Dice?.Invoke() ?? Random.Shared.Next(1, 21);

    /// <summary>The caster level check of one divination against the creature: true when the divination gets through.</summary>
    public static bool GetsThrough(World w, Creature target, int casterLevel) =>
        Difficulty(w, target) is not (> 0 and var dc) || Roll() + casterLevel >= dc;

    /// <summary>A Divination spell cast at a creature or item whose nondetection it fails to beat: it does nothing to it.</summary>
    public static bool StopsSpell(World w, GameObject target, GameObject? caster, int school, int casterLevel)
    {
        if (school != Spells.SpellTable.SchoolDivination) return false;
        if (ForkDivinationWard.IsWarded(w, target) && (caster is AreaOfEffect cloud ? w.Get(cloud.Creator) : caster) != target) return true;   // request 432
        if (ForkTemplateWards.Hidden(w, target, caster is AreaOfEffect seeking ? w.Get(seeking.Creator) : caster)) return true;   // request 719
        int dc = target is Creature c ? Math.Max(Difficulty(w, c), ForkTemplateWards.MindLock(w, c)) : Difficulty(target);
        if (dc == 0) return false;
        var by = caster is AreaOfEffect aoe ? w.Get(aoe.Creator) : caster;
        if (by == target) return false;                         // its own divinations
        if (casterLevel <= 0) casterLevel = by?.LastSpell?.CasterLevel ?? 0;
        if (casterLevel <= 0) casterLevel = (by as Creature)?.TotalLevel ?? 0;
        return Roll() + casterLevel < dc;
    }

    /// <summary>
    /// Whether the observer has an effect of the type (See Invisibility, True Seeing) that works on this target: any at all
    /// for a target without nondetection, else one that beat it (rolled once for each effect and target).
    /// </summary>
    public static bool Sees(World w, GameObject observer, Creature target, int effectType)
    {
        if (observer != target && ForkDivinationWard.Own(w, target)) return false;     // request 432
        int dc = -1;
        foreach (var e in observer.Effects)
        {
            if (e.Type != effectType) continue;
            if (dc < 0) dc = observer == target ? 0 : Difficulty(w, target);
            if (dc == 0) { if (BeatsSubtleInvisibility(w, e, observer, target)) return true; continue; }
            var done = _checked.GetOrCreateValue(e);
            if (!done.TryGetValue(target.Id, out bool through))
            {
                var caster = w.Get(e.Creator);
                int level = caster?.LastSpell?.CasterLevel ?? 0;
                if (level <= 0) level = (caster as Creature ?? observer as Creature)?.TotalLevel ?? 0;
                done[target.Id] = through = Roll() + level >= dc;
            }
            if (through && BeatsSubtleInvisibility(w, e, observer, target)) return true;
        }
        return false;
    }

    static readonly ConditionalWeakTable<Effect, Dictionary<uint, bool>> _subtle = new();

    /// <summary>
    /// 接口 104: See Invisibility and True Seeing are divinations. When every invisibility on the target is a spell of a
    /// caster with subtle magic (PnP), the seeing must beat 15 + that caster's level with d20 + its own caster level
    /// (rolled once for each effect and target) or the target stays invisible to it. Other invisibility is seen as before.
    /// </summary>
    static bool BeatsSubtleInvisibility(World w, Effect seeing, GameObject observer, Creature target)
    {
        if (seeing.Type is not (Combat.CombatK.EffectSeeInvisible or Combat.CombatK.EffectTrueSeeing) || observer == target) return true;
        int dc = 0; bool any = false;
        foreach (var inv in target.Effects)
        {
            if (inv.Type is not (Combat.CombatK.EffectInvisibility or Combat.CombatK.EffectImprovedInvisibility)) continue;
            any = true;
            int d = inv.SpellId >= 0 && inv.Creator != observer.Id ? ForkDivination.SpellDifficulty(w, w.Get(inv.Creator), inv.CasterLevel) : 0;
            if (d <= 0) return true;
            dc = Math.Max(dc, d);
        }
        if (!any || !ForkRaceGaps.Tabletop(w)) return true;
        var done = _subtle.GetOrCreateValue(seeing);
        if (!done.TryGetValue(target.Id, out bool through))
        {
            var caster = w.Get(seeing.Creator);
            int level = caster?.LastSpell?.CasterLevel ?? 0;
            if (level <= 0) level = (caster as Creature ?? observer as Creature)?.TotalLevel ?? 0;
            done[target.Id] = through = Roll() + level >= dc;
        }
        return through;
    }
}
