using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 222: undead traits as an effect, for a creature that isn't undead (Stygian Veil and the like). Both rule sets.
/// OW_EffectUndeadTraits(parts) makes an effect that shows nothing; the parts not covered by EffectImmunity:
/// <list type="bullet">
/// <item><see cref="Fortitude"/>: immune to whatever asks for a Fortitude save (the save comes back as immune).</item>
/// <item><see cref="Fatigue"/>: can't be fatigued or exhausted.</item>
/// <item><see cref="NonlethalDamage"/>: takes no nonlethal damage.</item>
/// <item><see cref="NoConstitution"/>: no Constitution bonus (or penalty) to hit points (3.5 undead: no Constitution score).</item>
/// <item><see cref="Inversion"/>: a spell's healing hurts it (as positive damage) and negative damage heals it. Left to the
/// scripts for a creature that is undead by race, as they do that already.</item>
/// <item><see cref="NoBreath"/>: doesn't breathe (doesn't drown or choke).</item>
/// <item><see cref="PhysicalAbility"/> (request 565 item 6, Stygian Veil; not in "all"): takes no ability damage to Strength, Dexterity or Constitution.</item>
/// </list>
/// Mind, poison, sleep, paralysis, stun, disease, death, critical hits, sneak attacks, ability decrease and negative levels
/// are EffectImmunity's, link them beside it. OW_HasUndeadTraits(o, part) tells whether a creature has a part, by race
/// (undead) or by such an effect. Kept in the effect's fourth string: <see cref="Mark"/>parts.
/// </summary>
public static class ForkUndeadTraits
{
    public const string Mark = "OW_UNDEAD_TRAITS|";
    public const int Fortitude = 1, Fatigue = 2, NonlethalDamage = 4, NoConstitution = 8, Inversion = 16, NoBreath = 32, All = 63, PhysicalAbility = 64;
    const int Negative = 512, Positive = 1024;

    public static Effect Make(World w, int parts)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical };
        e.Ints[0] = 0;   // no icon
        e.Strings[3] = Mark + (parts <= 0 ? All : parts & (All | PhysicalAbility)).ToString(CultureInfo.InvariantCulture);
        return e;
    }

    /// <summary>Whether an effect on the creature gives it the part (one that ran out is taken off at the next step).</summary>
    public static bool Has(GameObject? c, int part)
    {
        if (c == null || c.Effects.Count == 0) return false;
        foreach (var e in c.Effects)
            if (e.Strings.Length >= 4 && e.Strings[3] is { } s && s.StartsWith(Mark, StringComparison.Ordinal)
                && int.TryParse(s.AsSpan(Mark.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parts) && (parts & part) != 0)
                return true;
        return false;
    }

    /// <summary>EffectSystem, as an instant effect lands: a spell's healing turned to positive damage, negative damage to healing.</summary>
    public static Effect Invert(World w, Effect e, GameObject target)
    {
        if (target is not Creature c || c.Race == Combat.CombatK.RaceUndead || !Has(c, Inversion)) return e;
        var k = EffectConstants.Of(w);
        if (e.Type == k.Heal && e.SpellId >= 0 && e.Ints[0] > 0)
        {
            var hurt = new Effect { Type = k.Damage, SpellId = e.SpellId, Creator = e.Creator, CasterLevel = e.CasterLevel };
            hurt.Ints[0] = e.Ints[0];
            hurt.Ints[1] = Positive;
            return hurt;
        }
        if (e.Type == k.Damage && e.Ints[1] == Negative && e.Ints[0] > 0)
        {
            var heal = new Effect { Type = k.Heal, SpellId = e.SpellId, Creator = e.Creator, CasterLevel = e.CasterLevel };
            heal.Ints[0] = e.Ints[0];
            return heal;
        }
        return e;
    }

    /// <summary>EffectUndeadTraits (push the parts, 0 for all; pops OW_YES, then the effect).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "EffectUndeadTraits")]
    static void EffectCall(Nwnx.NwnxCall n)
    {
        int parts = n.PopInt();
        n.Push(new Nwnx.NwnxValue(Nwnx.NwnxType.Effect, Make(n.World, parts)));
        n.Push(1);
    }

    /// <summary>UndeadTraits (push the creature, the part; pops OW_YES, then 1 or 0).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "UndeadTraits")]
    static void HasCall(Nwnx.NwnxCall n)
    {
        int part = n.PopInt();
        var o = n.PopObject();
        bool has = o is Creature c && (c.Race == Combat.CombatK.RaceUndead || Has(c, part <= 0 ? All : part));
        n.Push(has ? 1 : 0);
        n.Push(1);
    }
}
