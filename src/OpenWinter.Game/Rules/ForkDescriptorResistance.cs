using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 288: spell resistance that stands only against spells and powers of some descriptors (XPH Thought Shield and
/// Tower of Iron Will: against what affects the mind). OW_EffectSpellResistanceAgainst(value, descriptors) makes a
/// spell resistance effect with the descriptor bits of prc_spells.2da (mind-affecting 0x10000) in its fourth string.
/// It counts in the resistance check against such a spell, judged as the check is made (a script naming its own
/// descriptors in PRC_Descriptor is believed), and in GetSpellResistance asked by that spell's script or area. Anywhere
/// else, the character sheet included, it is not there. Both rule sets. Saved with the effect.
/// </summary>
public static class ForkDescriptorResistance
{
    public const string Mark = "OW_SR_VERSUS|";

    public static Effect Make(World w, int value, int descriptors)
    {
        var e = new Effect { Type = NwRules.EffectSpellResistanceIncrease, SubType = EffectConstants.Of(w).Magical };
        e.Ints[0] = value;
        e.Strings[3] = Mark + descriptors.ToString(CultureInfo.InvariantCulture);
        return e;
    }

    /// <summary>The descriptors the effect is limited to; 0: it counts against everything.</summary>
    public static int Limit(Effect e) =>
        e.Strings.Length >= 4 && e.Strings[3] is { } s && s.StartsWith(Mark, StringComparison.Ordinal)
        && int.TryParse(s.AsSpan(Mark.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int bits) ? bits : 0;

    /// <summary>The descriptor bits of the spell as this caster casts it; 0 without a spell.</summary>
    public static int Descriptors(World w, GameObject? caster, int spell)
    {
        if (spell < 0) return 0;
        int has = caster?.Locals.Ints.GetValueOrDefault("PRC_Descriptor") ?? 0;
        var t = w.Resources.TwoDA("prc_spells");
        if (has == 0 && spell < t.RowCount) has = CreatureRules.Hex(t.Get(spell, "Descriptor"));
        return ForkMetaMagic.WithExaltedDescriptor(w, ForkMetaMagic.SubstituteDescriptor(has, w.System<SpellSystem>().EnergyInForce));
    }

    /// <summary>The descriptors of the cast a running spell or area script belongs to (for GetSpellResistance); 0 outside one.</summary>
    public static int Running(World w, GameObject? self, EventContext? ev)
    {
        var casts = w.System<ForkCasts>();
        return casts.Find(casts.Current(self, ev)) is { } cast ? Descriptors(w, w.Get(cast.Caster), cast.Spell) : 0;
    }

    /// <summary>EffectSpellResistanceAgainst (push the value, then the descriptor bits; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectSpellResistanceAgainst")]
    static void EffectCall(Nwnx.NwnxCall n)
    {
        int descriptors = n.PopInt(), value = n.PopInt();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Make(n.World, value, descriptors)));
        n.Push(1);
    }
}
