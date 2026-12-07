using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Request 404 (tabletop rules): a spell took effect on a creature, so the module's script <see cref="Script"/> runs with
/// OBJECT_SELF = the target, its int locals <see cref="IdLocal"/> (the spell row) and <see cref="LevelLocal"/> (the caster's
/// level) and its object local <see cref="ByLocal"/> (the caster). A spell counts once per target per cast, the first time one
/// of its effects (a visual too) is applied to the creature, unless the cast's resistance or immunity check (ResistSpell,
/// SpellResistanceCheck) was resisted for it. No such script in the module: nothing is called. The classic rules never call it.
/// </summary>
public static class ForkSpellHit
{
    public const string Script = "ow_spellhit", IdLocal = "OW_SPELLHIT_ID", LevelLocal = "OW_SPELLHIT_CL", ByLocal = "OW_SPELLHIT_BY";

    sealed class Cast { public readonly HashSet<uint> Blocked = new(), Done = new(); }
    static readonly ConditionalWeakTable<SpellCastInfo, Cast> Casts = new();

    /// <summary>The target resisted or was immune to the cast (spell resistance, immunity, absorption).</summary>
    public static void Resisted(SpellCastInfo? info, GameObject target)
    {
        if (info != null) Casts.GetOrCreateValue(info).Blocked.Add(target.Id);
    }

    /// <summary>An effect of a spell was applied to the target: once per cast, runs the module's script after the impact script has finished.</summary>
    public static void Applied(World w, Effect effect, GameObject target)
    {
        if (target is Creature soaked) Rules.ForkTemplateCond.SpellLanded(w, soaked, effect);   // request 731 item 9
        if (effect.SpellId < 0 || effect.SpellCast is not { } info || target is not Creature creature || w.ClassicRules || w.Scripts == null) return;
        if (!w.Scripts.Exists(Script)) return;
        var cast = Casts.GetOrCreateValue(info);
        if (!cast.Done.Add(target.Id)) return;
        uint by = effect.Creator;
        w.After(0, () =>
        {
            if (creature.IsDestroyed || cast.Blocked.Contains(creature.Id)) return;
            creature.Locals.Ints[IdLocal] = info.SpellId;
            creature.Locals.Ints[LevelLocal] = info.CasterLevel;
            creature.Locals.Objects[ByLocal] = by;
            w.Scripts.Run(Script, creature.Id);
        });
    }
}
