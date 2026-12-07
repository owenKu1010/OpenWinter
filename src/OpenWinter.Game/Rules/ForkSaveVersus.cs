using System.Globalization;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A saving throw bonus that counts only against some kinds of spell or power (request 596 item 2, XPH Conceal Thoughts: +4 on saves against mind reading). The effect is an
/// EffectSavingThrowIncrease whose kinds are written on it (<see cref="Make"/>, OW_EffectSaveVersus); the kinds are the names of fork_spell_effect.2da (Spell, Effect: "MINDREADING" and the like,
/// see <see cref="CreatureRules.SpellEffects"/>), and it counts for a saving throw rolled against a spell that has one of them (<see cref="Bonus"/>, added by CreatureRules.SpellSaveBonus).
/// Not a bonus to any other save: the plain save adjustments leave it out. Both rule sets.
/// </summary>
public static class ForkSaveVersus
{
    public const string Mark = "OW_SAVE_KIND|";
    /// <summary>Request 706-18: the kind of a gaze attack: every spells.2da row with GAZE in its label, and any row fork_spell_effect.2da says.</summary>
    public const string Gaze = "OW_GAZE", GazeMark = "GAZE";

    /// <summary>The effect: <paramref name="bonus"/> on the saves of <paramref name="save"/> (SAVING_THROW_ALL, FORT, REFLEX or WILL) against spells of the <paramref name="kinds"/> (";" between).</summary>
    public static Effect Make(int save, int bonus, string kinds)
    {
        var e = new Effect { Type = NwRules.EffectSavingThrowIncrease };
        e.Ints[0] = save;
        e.Ints[1] = bonus;
        e.Ints[2] = NwRules.SaveTypeAll;
        e.Strings[3] = Mark + kinds;
        return e;
    }

    /// <summary>The kinds an effect is limited to (null: it is an ordinary save bonus).</summary>
    public static string[]? Kinds(Effect e) =>
        e.Type == NwRules.EffectSavingThrowIncrease && e.Strings.Length >= 4 && e.Strings[3] is { } s && s.StartsWith(Mark, StringComparison.Ordinal)
            ? s[Mark.Length..].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : null;

    /// <summary>
    /// What a spell counts as for these effects (request 597 item 2, CPsi Shield of Thought / Spell Shield: bonus only against powers, or only against spells): the kinds of fork_spell_effect.2da plus
    /// its source, SRC_POWER (a psionic power; a psi-like ability is one too), SRC_SPELL (a spell that is neither a power nor a spell-like ability), SRC_SPELLLIKE (a spell-like or psi-like ability, <see cref="SpellCastInfo.SpellLike"/>);
    /// supernatural abilities are rows of that table with SRC_SUPERNATURAL.
    /// </summary>
    public static HashSet<string> SpellKinds(World w, int spell, SpellCastInfo? cast)
    {
        var has = new HashSet<string>(CreatureRules.SpellEffects(w, spell), StringComparer.OrdinalIgnoreCase);
        bool power = Combat.SoulbowRules.IsPower(w, spell), like = cast is { SpellLike: true };
        if (power) has.Add("SRC_POWER");
        if (like) has.Add("SRC_SPELLLIKE");
        if (!power && !like) has.Add("SRC_SPELL");
        if (spell >= 0 && w.Resources.TwoDA("spells").Get(spell, "Label").Contains(GazeMark, StringComparison.OrdinalIgnoreCase)) has.Add(Gaze);   // request 706-18
        return has;
    }

    /// <summary>What such effects on the creature add to a save against the spell (0 for no spell, no kinds or none of its kinds).</summary>
    public static int Bonus(World w, Creature c, int spell, int save, SpellCastInfo? cast = null)
    {
        if (spell < 0) return 0;
        HashSet<string>? has = null;
        int best = 0, worst = 0;
        foreach (var e in CreatureRules.Effects(c))
        {
            if (Kinds(e) is not { } kinds || e.Ints[0] != NwRules.SaveAll && e.Ints[0] != save) continue;
            has ??= SpellKinds(w, spell, cast);
            if (kinds.Any(has.Contains))
            {
                best = Math.Max(best, e.Ints[1]);   // the same kind of cover does not add up with itself
                worst = Math.Min(worst, e.Ints[1]);   // request 706-18: nor do penalties
            }
        }
        return best + worst;
    }

    /// <summary>EffectSaveVersus (push the save, the bonus, the kinds; pops OW_YES, then the effect).</summary>
    [NwnxFunc("OpenWinter", "EffectSaveVersus")]
    static void EffectCall(NwnxCall n)
    {
        string kinds = n.PopString();
        int bonus = n.PopInt(), save = n.PopInt();
        n.Push(new NwnxValue(NwnxType.Effect, Make(save, bonus, kinds)));
        n.Push(1);
    }
}
