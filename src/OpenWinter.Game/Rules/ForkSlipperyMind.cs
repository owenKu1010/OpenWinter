using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 675 item 2, PHB p.51 slippery mind: a creature with the "SlipperyMind" bonus that fails its save against an enchantment spell or effect
/// tries again one round later at the same DC; a success ends what that spell, from that caster, put on it. Only this one extra try. Tabletop rules.
/// </summary>
public static class ForkSlipperyMind
{
    const float RoundSeconds = 6f;

    /// <summary>A spell's save has just been failed.</summary>
    public static void Failed(World w, Creature c, int save, int dc, int saveType, GameObject? versus, int spell)
    {
        if (spell < 0 || !ForkBonuses.SlipperyMind(w, c) || !w.Resources.TwoDA("spells").Get(spell, "School").Equals("E", StringComparison.OrdinalIgnoreCase)) return;
        uint caster = CreatureRules.CasterOf(w, versus)?.Id ?? versus?.Id ?? GameObject.InvalidId;
        w.After(RoundSeconds, () => Again(w, c, save, dc, saveType, versus, spell, caster), persist: false);
    }

    static void Again(World w, Creature c, int save, int dc, int saveType, GameObject? versus, int spell, uint caster)
    {
        bool Of(Effect e) => e.SpellId == spell && (caster == GameObject.InvalidId || e.Creator == caster);
        if (c.IsDead || c.IsDestroyed || !c.Effects.Any(Of)) return;
        int extra = CreatureRules.SpellSaveBonus(w, c, spell, versus, save, saveType);
        if (CreatureRules.RollSave(w, c, save, dc, saveType, versus, extra: extra, reason: "Slippery Mind") == CreatureRules.SaveFailed) return;
        w.System<EffectSystem>().RemoveWhere(c, Of);
    }
}
