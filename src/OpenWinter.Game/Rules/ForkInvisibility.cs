using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Invisibility and Improved Invisibility in the engine, by the ruleset, instead of PRC8's script (which read the
/// PRC_BIOWARE_INVISIBILITY switch). Classic rules, or the tabletop sub-rule <see cref="PnpRule.Invisibility"/> left
/// out: the original NWN spells — Invisibility is ordinary invisibility (an attack or a hostile spell ends it, no
/// concealment), Improved Invisibility is ordinary invisibility too with a separate 50% concealment and the shimmer,
/// so an attack ends the invisibility but leaves the concealment and the shimmer; both last one turn a level.
/// Tabletop rules with the sub-rule on: the book — Invisibility adds 50% concealment, linked to the invisibility so
/// both go together; Improved Invisibility keeps its invisibility through an attack (INVISIBILITY_TYPE_IMPROVED),
/// 50% concealment, and lasts one round a level. Extend Spell doubles the duration.
/// The spells whose spells.2da ImpactScript is NW_S0_Invisib (90, 346, 483, 607) or NW_S0_ImprInvis (88, 608) share it.
/// </summary>
public static class ForkInvisibility
{
    public const int Invisibility = 90, ImprovedInvisibility = 88;
    static readonly int[] InvisibilitySpells = [90, 346, 483, 607];
    static readonly int[] ImprovedInvisibilitySpells = [88, 608];
    const float SecondsPerTurn = 60f, SecondsPerRound = 6f;

    /// <summary>Spell numbers this handles (the ImpactScripts NW_S0_Invisib and NW_S0_ImprInvis).</summary>
    public static bool Handles(int spell) => InvisibilitySpells.Contains(spell) || ImprovedInvisibilitySpells.Contains(spell);

    /// <summary>Runs the spell instead of the impact script; false for any other spell.</summary>
    public static bool Handle(World w, GameObject caster, SpellCastInfo info, int meta, EventContext? ctx = null)
    {
        bool improved = ImprovedInvisibilitySpells.Contains(info.SpellId);
        if (!improved && !InvisibilitySpells.Contains(info.SpellId)) return false;
        if (!ForkNativeSpells.PreCast(w, caster, info, ctx)) return true;   // the module's spell hook stopped the cast
        if (w.Get(info.Target) is not { } target) return true;

        var k = EffectConstants.Of(w);
        var fx = w.System<EffectSystem>();
        bool book = w.Pnp(PnpRule.Invisibility);
        // PRC8's book version keeps improved invisibility through an attack; NWN's own spell is ordinary invisibility
        // with a separate concealment (NW_S0_ImprInvis applied EffectInvisibility(INVISIBILITY_TYPE_NORMAL)).
        int kind = improved && book ? CombatK.InvisibilityImproved : CombatK.InvisibilityNormal;
        float seconds = Math.Max(1, info.CasterLevel) * (improved && book ? SecondsPerRound : SecondsPerTurn)
            * ((meta & NwRules.MetaExtend) != 0 && !ForkMetaMagic.EngineExtends(meta) ? 2f : 1f);
        int signaled = improved ? ImprovedInvisibility : Invisibility;

        // SignalEvent(oTarget, EventSpellCastAt(OBJECT_SELF, SPELL_..., FALSE)) first, as both spells' scripts do.
        Scripting.Functions.CommandFunctions.SpellCastAt(w, target, caster.Id, signaled, false);

        if (improved) fx.Apply(Make(k, caster, info, k.VisualEffect, k["VFX_IMP_HEAD_MIND"]), k.Instant, target, 0);
        var cessate = Make(k, caster, info, k.VisualEffect, k["VFX_DUR_CESSATE_POSITIVE"]);

        if (!improved)
        {
            // Invisibility: NWN links invisibility with the "spell active" icon; the book adds 50% concealment to it.
            var link = book
                ? Link(Make(k, caster, info, CombatK.EffectInvisibility, kind), Make(k, caster, info, CombatK.EffectConcealment, 50), cessate)
                : Link(Make(k, caster, info, CombatK.EffectInvisibility, kind), cessate);
            fx.Apply(link, k.Temporary, target, seconds);
            return true;
        }

        // Improved Invisibility: the concealment, icon and shimmer go in one link, the invisibility alone in another
        // (so a classic-rules attack ends only the invisibility and leaves the 50% concealment, as in the original).
        var retainer = Link(cessate, Make(k, caster, info, CombatK.EffectConcealment, 50), Make(k, caster, info, k.VisualEffect, k["VFX_DUR_INVISIBILITY"]));
        fx.Apply(retainer, k.Temporary, target, seconds);
        fx.Apply(Make(k, caster, info, CombatK.EffectInvisibility, kind), k.Temporary, target, seconds);
        return true;
    }

    /// <summary>EffectLinkEffects: one linked effect applied as all of <paramref name="leaves"/> (the first is the link's own).</summary>
    static Effect Link(params Effect[] leaves)
    {
        var link = leaves[0].Copy(false);
        foreach (var leaf in leaves) link.Linked.Add(leaf.Copy(false));
        return link;
    }

    static Effect Make(EffectConstants k, GameObject caster, SpellCastInfo info, int type, int int0)
    {
        var e = new Effect { Type = type, SubType = k.Magical, Creator = caster.Id, SpellId = info.SpellId, CasterLevel = info.CasterLevel };
        e.Ints[0] = int0;
        return e;
    }
}
