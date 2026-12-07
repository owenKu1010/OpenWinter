using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A size category changed for a while (enlarge, reduce; OpenWinter.SizeChange). The creature holds two tagged magical
/// effects (Strength and Dexterity, +2 and -2 one way or the other) and its size is one step off for as long as they
/// last: dispelled, rested away or run out, the size goes back. What it wields changes size with it, so it is held
/// as before and rolls the dice of the new size. The saved character keeps its own size. The model is drawn twice as
/// large a step up (enlarge person: height doubled; the user's choice by B2, 2026-12-02), half a step down. The effects
/// carry the caster and its caster level, so dispel magic checks against the real caster's level (B2: a pixie's
/// change size is a spell-like ability at its hit dice; the script passes them).
/// </summary>
public static class ForkSizeChange
{
    public const string LargerTag = "OW_SIZE_LARGER", SmallerTag = "OW_SIZE_SMALLER";
    public const int Done = 1, NotApplicable = 2, Countered = 3;
    public const int Smallest = 1, Largest = 5, Large = 4;
    /// <summary>How much larger the model is drawn a step up; a step down is its inverse.</summary>
    public const float ScaleStep = 2f;
    /// <summary>Request 685: creature local ints: the size categories it has for good over its own (a template's), and how large they draw it (permille).</summary>
    public const string OwnShiftLocal = "OW_SIZE_OWN", OwnScaleLocal = "OW_SIZE_OWNSCALE";

    /// <summary>Request 742: creature local int: the size categories the form it is in (fork_form SizeStep) adds.</summary>
    public const string FormShiftLocal = "OW_SIZE_FORM";
    public const int Colossal = 7;

    /// <summary>
    /// Request 742: the size a form takes the creature to, that many categories from its own, or back (0). Over a polymorph
    /// too: the size counts from the creature's own, not the shape's. Its weapons, natural ones also, roll the new size's dice.
    /// </summary>
    public static void SetFormStep(World w, Creature c, int step)
    {
        if (step == 0 && !c.Locals.Ints.ContainsKey(FormShiftLocal)) return;
        int always = c.Locals.Ints.GetValueOrDefault(OwnShiftLocal);
        if (step != 0)
        {
            CreatureRules.EnsureInit(w, c);
            int size = c.PolymorphForm?.OldSize ?? c.Size - c.SizeShift + always;
            step = Math.Clamp(size + step, Smallest, Colossal) - size;
        }
        if (step == 0) c.Locals.Ints.Remove(FormShiftLocal); else c.Locals.Ints[FormShiftLocal] = step;
        c.Locals.Touch(FormShiftLocal);
        if (c.PolymorphForm is { } p) { c.Size = p.OldSize + step; c.SizeShift = always + step; }
        else Sync(w, c);
        w.MarkChanged(c);
    }

    /// <summary>The polymorph has ended and put the creature's size back: a form's step goes with the shape.</summary>
    public static void Unshaped(Creature c)
    {
        if (!c.Locals.Ints.Remove(FormShiftLocal)) return;
        c.Locals.Touch(FormShiftLocal);
        c.SizeShift = c.Locals.Ints.GetValueOrDefault(OwnShiftLocal);
    }

    static bool Ours(Effect e) => e.Tag is LargerTag or SmallerTag;

    /// <summary>The size categories and the drawn scale the creature's effects ask for, leaving one of them out (the one being removed). An effect that carries neither (older ones) is one step, drawn twice as large or half.</summary>
    static (int Steps, float Scale) Wanted(Creature c, Effect? without = null)
    {
        foreach (var e in c.Effects)
        {
            if (e == without || !Ours(e)) continue;
            int sign = e.Tag == LargerTag ? 1 : -1;
            return (e.Ints[2] != 0 ? sign * e.Ints[2] : sign, e.Ints[3] > 0 ? e.Ints[3] / 1000f : MathF.Pow(ScaleStep, sign));
        }
        return (0, 1f);
    }

    /// <summary>
    /// Changes the size by steps (+1, -1; a rod of wonder's shrink takes four) for the seconds. The categories stop at the smallest and the largest, and the model is drawn
    /// <paramref name="scale"/> times its size (0: twice as large a step up, half a step down, for as many steps as asked). 1 done; 2 can't be (polymorphed, no such size,
    /// nothing to change); 3 the opposite change was on and both ended.
    /// </summary>
    public static int Change(World w, Creature c, int step, float seconds, uint creator = GameObject.InvalidId, int casterLevel = 0, float scale = 0f)
    {
        if (step == 0 || Math.Abs(step) > 8 || seconds <= 0 || c.PolymorphForm != null) return NotApplicable;
        CreatureRules.EnsureInit(w, c);
        Sync(w, c);
        var effects = w.System<EffectSystem>();
        string opposite = step > 0 ? SmallerTag : LargerTag;
        if (c.Effects.Any(e => e.Tag == opposite))
        {
            End(w, c);
            return Countered;
        }
        int own = c.Size - c.SizeShift + c.Locals.Ints.GetValueOrDefault(OwnShiftLocal);
        int steps = Math.Clamp(own + step, Smallest, Colossal) - own;                 // the categories stop at the ends (6 gargantuan, 7 colossal: request 748)
        if (steps == 0 && scale <= 0f) return NotApplicable;
        if (scale <= 0f) scale = MathF.Pow(ScaleStep, step);
        End(w, c);                                                       // the same way again: the new one replaces it
        var k = EffectConstants.Of(w);
        string tag = step > 0 ? LargerTag : SmallerTag;
        foreach (var (type, ability) in new[] { (NwRules.EffectAbilityIncrease, step > 0 ? NwRules.AbilityStr : NwRules.AbilityDex),
                                                (NwRules.EffectAbilityDecrease, step > 0 ? NwRules.AbilityDex : NwRules.AbilityStr) })
        {
            var e = new Effect { Type = type, SubType = k.Magical, Creator = creator == GameObject.InvalidId ? c.Id : creator, Tag = tag,
                                CasterLevel = Math.Max(0, casterLevel) };
            e.Ints[0] = ability;
            e.Ints[1] = 2;
            e.Ints[2] = Math.Abs(steps);
            e.Ints[3] = Math.Clamp((int)MathF.Round(scale * 1000f), 1, 1000000);
            effects.Apply(e, k.Temporary, c, seconds);
        }
        Sync(w, c);
        return c.Effects.Any(Ours) ? Done : NotApplicable;               // an immunity kept both effects off
    }

    /// <summary>Ends the change now.</summary>
    public static void End(World w, Creature c)
    {
        if (c.Effects.Any(Ours)) w.System<EffectSystem>().RemoveWhere(c, Ours, includeHidden: true);
        Sync(w, c);
    }

    /// <summary>One of the two effects went: the other goes with it and the size follows.</summary>
    public static void Removed(World w, Creature c, Effect e)
    {
        if (!Ours(e)) return;
        if (c.Effects.Any(o => o != e && Ours(o))) w.System<EffectSystem>().RemoveWhere(c, o => o != e && Ours(o), includeHidden: true);
        Sync(w, c, e);
    }

    /// <summary>Makes the size what the effects on the creature say (also after a load, which brings the effects but the creature's own size).</summary>
    public static void Sync(World w, Creature c, Effect? without = null)
    {
        int form = c.Locals.Ints.GetValueOrDefault(FormShiftLocal);
        if (c.PolymorphForm is { } shape && form != 0)
        {
            c.Size = shape.OldSize + form;
            c.SizeShift = c.Locals.Ints.GetValueOrDefault(OwnShiftLocal) + form;
            return;
        }
        var (want, scale) = c.PolymorphForm != null ? (0, 1f) : Wanted(c, without);
        want += c.PolymorphForm != null ? 0 : form;
        if (c.PolymorphForm == null && c.Locals.Ints.GetValueOrDefault(OwnShiftLocal) is not 0 and var always)
        {
            want += always;
            if (c.Locals.Ints.GetValueOrDefault(OwnScaleLocal) is > 0 and var drawn) scale *= drawn / 1000f;
        }
        float was = c.SizeVisual == 0f ? 1f : c.SizeVisual;
        if (want == c.SizeShift && Math.Abs(scale - was) < 1e-4f) return;
        int by = want - c.SizeShift;
        c.Size += by;
        c.SizeShift = want;
        c.SizeVisual = scale == 1f ? 0f : scale;
        if (Math.Abs(scale - was) > 1e-4f) CreatureRules.Scale(w, c, scale / was);
    }

    /// <summary>The die a weapon rolls a size step up or down (DMG tables 2-2 and 2-3).</summary>
    public static (int Count, int Die) Dice(int count, int die, int step)
    {
        for (; step > 0; step--)
            (count, die) = (count, die) switch
            {
                (1, 2) => (1, 3), (1, 3) => (1, 4), (1, 4) => (1, 6), (1, 6) => (1, 8), (1, 8) => (2, 6), (1, 10) => (2, 8),
                (1, 12) => (3, 6), (2, 4) => (2, 6), (2, 6) => (3, 6), (2, 8) => (3, 8), (2, 10) => (4, 8),
                _ => (count, die),
            };
        for (; step < 0; step++)
            (count, die) = (count, die) switch
            {
                (1, 2) => (1, 1), (1, 3) => (1, 2), (1, 4) => (1, 3), (1, 6) => (1, 4), (1, 8) => (1, 6), (1, 10) => (1, 8),
                (1, 12) => (1, 10), (2, 4) => (1, 6), (2, 6) => (1, 10), (2, 8) => (2, 6), (2, 10) => (2, 8),
                _ => (count, die),
            };
        return (count, die);
    }
}
