using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// MM "alternate form": a changed body has the new form's Strength, Dexterity and Constitution in place of its own (not a
/// bonus; equipment and spells still add to them), and keeps its hit points. Both a shape change (<see cref="ForkShift"/>,
/// request 657: the blueprint's scores with the blueprint's racial adjustment) and a keep form of fork_form with SetStr,
/// SetDex or SetCon cells (request 683: the cell is the score) come through here.
/// </summary>
public static class ForkBodyScores
{
    public static readonly string[] Locals = { "OW_FORM_SET_STR", "OW_FORM_SET_DEX", "OW_FORM_SET_CON" };

    /// <summary>Set while hit points are worked out: they go by the creature's own Constitution.</summary>
    [ThreadStatic] internal static bool OwnConstitution;

    static int Index(int ability) => ability == NwRules.AbilityStr ? 0 : ability == NwRules.AbilityDex ? 1 : ability == NwRules.AbilityCon ? 2 : -1;

    /// <summary>The score the form's body has in place of the creature's own, or null.</summary>
    public static int? Of(World w, Creature c, int ability)
    {
        int at = Index(ability);
        if (at < 0 || OwnConstitution && at == 2) return null;
        if (c.PolymorphForm is { Shift: { } shift } p)
        {
            int score = at == 0 ? p.Str : at == 1 ? p.Dex : p.Con;
            if (score > 0) return score + Progression.ProgressionRules.RacialAdjustment(w, (ushort)shift.FormRace, ability);
        }
        return c.Locals.Ints.TryGetValue(Locals[at], out int set) && set > 0 ? set : null;
    }

    /// <summary>Whether the creature's Constitution is a form's.</summary>
    internal static bool HasConstitution(Creature c) => c.PolymorphForm is { Shift: not null, Con: > 0 } || c.Locals.Ints.GetValueOrDefault(Locals[2]) > 0;
}
