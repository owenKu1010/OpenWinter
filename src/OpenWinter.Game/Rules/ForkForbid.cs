using System.Globalization;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 597 item 8 (CPsi 心灵骚乱: no spell-like or psi-like abilities, no command-word, spell-trigger or spell-completion items, no metamagic or metapsionic feats): an effect that
/// forbids kinds of action. Both rule sets. OW_EffectForbidActions(mask) makes it (an effect that shows nothing; apply it temporary or permanent); the mask is a sum of
/// <see cref="SpellLike"/> 1 (spell-like abilities: abilities that are not powers), <see cref="PsiLike"/> 2 (psi-like abilities: a power cast as an ability),
/// <see cref="Items"/> 4 (items that cast: wands, scrolls and every command-word or use-activated property; potions are drunk all the same),
/// <see cref="Metamagic"/> 8 (a spell cast with metamagic: including what a feat adds by itself) and <see cref="Metapsionic"/> 16 (a power cast with metapsionic feats; a power's metas are its slot's).
/// The cast is refused where it starts (CastSpellAction), with the line "你现在不能这样做。". The effect's fourth string: <see cref="Mark"/>mask. The masks of all such effects on a creature add up.
/// </summary>
public static class ForkForbid
{
    public const string Mark = "OW_FORBID|", Refusal = "你现在不能这样做。";
    public const int SpellLike = 1, PsiLike = 2, Items = 4, Metamagic = 8, Metapsionic = 16;

    public static Effect Make(World w, int mask)
    {
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = k.Icon, SubType = k.Magical };
        e.Ints[0] = 0;
        e.Strings[3] = Mark + mask.ToString(CultureInfo.InvariantCulture);
        return e;
    }

    static int MaskOf(Effect e) =>
        e.Strings.Length > 3 && e.Strings[3] is { } s && s.StartsWith(Mark, StringComparison.Ordinal)
        && int.TryParse(s.AsSpan(Mark.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int m) ? m : 0;

    /// <summary>Everything the creature is forbidden.</summary>
    public static int Of(Creature c)
    {
        int mask = 0;
        foreach (var e in CreatureRules.Effects(c)) mask |= MaskOf(e);
        return mask;
    }

    /// <summary>Whether a cast of this kind is forbidden to the creature (<paramref name="metaMagic"/>: what the cast carries, 0 for none).</summary>
    public static bool Refuses(Creature c, bool item, bool potion, bool power, bool ability, int metaMagic)
    {
        int mask = Of(c);
        if (mask == 0) return false;
        if (item) return !potion && (mask & Items) != 0;
        if (ability && (mask & (power ? PsiLike : SpellLike)) != 0) return true;
        return metaMagic > 0 && (mask & (power ? Metapsionic : Metamagic)) != 0;
    }

    /// <summary>EffectForbidActions (push the mask; pops OW_YES, then the effect).</summary>
    [NwnxFunc("OpenWinter", "EffectForbidActions")]
    static void EffectCall(NwnxCall n)
    {
        int mask = n.PopInt();
        n.Push(new NwnxValue(NwnxType.Effect, Make(n.World, mask)));
        n.Push(1);
    }

    /// <summary>ForbiddenActions (push the creature; pops the mask in force).</summary>
    [NwnxFunc("OpenWinter", "ForbiddenActions")]
    static void QueryCall(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Of(c) : 0);
}
