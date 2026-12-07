using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What divinations see (fork addition, 接口 104; tabletop rules only, the module local OW_RULES_CLASSIC turns it off).
/// <list type="bullet">
/// <item>A shown alignment: the creature locals OW_SHOWN_LC (ALIGNMENT_LAWFUL, _NEUTRAL, _CHAOTIC) and OW_SHOWN_GE
/// (ALIGNMENT_GOOD, _NEUTRAL, _EVIL) are what alignment detection sees (Master of Masks' persona masks, Complete Scoundrel
/// p52; undetectable alignment, misdirection). Everything else (smite, protection from evil) still goes by the true
/// alignment. 0 or unset: the true one.</item>
/// <item>Subtle magic (Complete Scoundrel p118, Fortune's Friend): a divination aimed at the spells of a creature with a
/// feat of fork_subtlemagic.2da (Feat, Base) or the int local OW_SUBTLE_MAGIC (the Base, 1 meaning 15) makes its caster
/// roll d20 + caster level against Base (15) + the caster level of that spell. Only the creature's own spells: not the
/// creature itself, not its items.</item>
/// <item>A divination at the creature itself goes through <see cref="CreatureDifficulty"/> (nondetection, 接口 70).</item>
/// </list>
/// Each check is rolled once for each divination cast, target and spell caster.
/// </summary>
public static class ForkDivination
{
    public const string ShownLawChaosLocal = "OW_SHOWN_LC", ShownGoodEvilLocal = "OW_SHOWN_GE", SubtleLocal = "OW_SUBTLE_MAGIC";
    public const int SubtleDc = 15;

    /// <summary>The d20 (1-20). Tests set it.</summary>
    public static Func<int>? Dice;

    /// <summary>
    /// The difficulty of reaching a creature itself with a divination (0: none). Nondetection (接口 70, ForkNondetection)
    /// plugs in here; left empty it is ForkNondetection.Difficulty.
    /// </summary>
    public static Func<World, Creature, int>? CreatureDifficulty;

    static readonly ConditionalWeakTable<SpellCastInfo, Dictionary<(uint, uint), bool>> Rolled = new();

    static bool Tabletop(World w) => ForkRaceGaps.Tabletop(w);
    static int Roll() => Dice?.Invoke() ?? Random.Shared.Next(1, 21);

    // ------------------------------------------------------------------ shown alignment

    /// <summary>The alignment alignment detection sees on one axis (0 law/chaos, 1 good/evil): ALIGNMENT_* constant.</summary>
    public static int ShownAlignment(World w, GameObject? viewer, Creature target, int axis)
    {
        int real = axis == 0 ? CreatureRules.LawChaos(target.LawfulChaotic) : CreatureRules.GoodEvil(target.GoodEvil);
        if (!Tabletop(w)) return real;
        int shown = target.Locals.Ints.GetValueOrDefault(axis == 0 ? ShownLawChaosLocal : ShownGoodEvilLocal);
        bool ok = axis == 0
            ? shown is NwRules.AlignNeutral or NwRules.AlignLawful or NwRules.AlignChaotic
            : shown is NwRules.AlignNeutral or NwRules.AlignGood or NwRules.AlignEvil;
        return ok ? shown : real;
    }

    // ------------------------------------------------------------------ subtle magic

    /// <summary>The Base of a creature's subtle magic (15 + caster level of the spell), or 0 when it has none.</summary>
    public static int SubtleBase(World w, Creature c)
    {
        if (!Tabletop(w)) return 0;
        int best = c.Locals.Ints.GetValueOrDefault(SubtleLocal) switch { 1 => SubtleDc, > 1 and var n => n, _ => 0 };
        var t = w.Resources.TwoDA("fork_subtlemagic");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Feat", -1) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true))
                best = Math.Max(best, t.GetInt(r, "Base", SubtleDc));
        return best;
    }

    /// <summary>The difficulty of divining a spell of <paramref name="caster"/> cast at <paramref name="casterLevel"/> (0: none).</summary>
    public static int SpellDifficulty(World w, GameObject? caster, int casterLevel)
    {
        if (caster is not Creature c || SubtleBase(w, c) is not (> 0 and var b)) return 0;
        if (casterLevel <= 0) casterLevel = c.LastSpell?.CasterLevel ?? 0;
        if (casterLevel <= 0) casterLevel = c.Classes.Max(k => (int?)CreatureRules.CasterLevel(w, c, k.Class)) ?? 0;
        return b + Math.Max(0, casterLevel);
    }

    /// <summary>The difficulty of divining what is on (or is) <paramref name="target"/>, and which spell caster it is for.</summary>
    static (int Dc, uint By) Difficulty(World w, GameObject target, GameObject? spellCaster)
    {
        if (target is AreaOfEffect aoe)
        {
            if (aoe.LastSpell?.CastItem is { } item && item != GameObject.InvalidId) return (0, aoe.Creator);
            return (SpellDifficulty(w, w.Get(aoe.Creator), aoe.CasterLevel), aoe.Creator);
        }
        if (spellCaster != null && spellCaster != target)
        {
            int cl = 0;
            foreach (var e in target.Effects)
                if (e.Creator == spellCaster.Id && e.SpellId >= 0) cl = Math.Max(cl, e.CasterLevel);
            return (SpellDifficulty(w, spellCaster, cl), spellCaster.Id);
        }
        if (spellCaster == target) return (SpellDifficulty(w, spellCaster, 0), spellCaster.Id);
        if (target is Item or Door or Placeable) return (ForkNondetection.Difficulty(target), GameObject.InvalidId);   // 接口 309、325
        return (target is Creature c && Tabletop(w) ? Math.Max((CreatureDifficulty ?? ForkNondetection.Difficulty)(w, c), ForkTemplateWards.MindLock(w, c)) : 0, GameObject.InvalidId);
    }

    /// <summary>
    /// Whether a divination by <paramref name="diviner"/> at caster level <paramref name="casterLevel"/> works on
    /// <paramref name="target"/>: an area of effect (its creator's spell), the spells <paramref name="spellCaster"/> put
    /// on the target, or (no spell caster) the target creature itself.
    /// </summary>
    public static bool CanDivine(World w, GameObject? diviner, GameObject target, int casterLevel, GameObject? spellCaster = null)
    {
        if (diviner != target && ForkDivinationWard.IsWarded(w, target)) return false;      // request 432: Mind Blank, Sequester, Private Sanctum
        if (ForkTemplateWards.Hidden(w, target, diviner)) return false;                     // request 719
        var (dc, by) = Difficulty(w, target, spellCaster);
        if (dc <= 0 || (diviner != null && by == diviner.Id)) return true;
        if (casterLevel <= 0) casterLevel = diviner?.LastSpell?.CasterLevel ?? 0;
        var cast = diviner?.LastSpell;
        if (cast == null) return Roll() + casterLevel >= dc;
        var done = Rolled.GetOrCreateValue(cast);
        if (!done.TryGetValue((target.Id, by), out bool through))
            done[(target.Id, by)] = through = Roll() + casterLevel >= dc;
        return through;
    }

    /// <summary>Whether a divination sees an effect: false when the effect's caster has subtle magic the divination fails to beat.</summary>
    public static bool SeesEffect(World w, GameObject? diviner, GameObject holder, Effect e, int casterLevel)
    {
        if (e.SpellId < 0 || e.Creator == GameObject.InvalidId) return true;
        return CanDivine(w, diviner, holder, casterLevel, w.Get(e.Creator));
    }
}
