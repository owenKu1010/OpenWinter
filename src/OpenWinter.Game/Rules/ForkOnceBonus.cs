using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// One-time bonuses a script arms on a creature with local variables (request 76; tabletop rules only).
/// <para>After the roll: <see cref="AfterBonus"/> N with <see cref="AfterKinds"/> (1 attack rolls, touch attacks
/// included; 2 saving throws; 4 initiative). An attack or save that failed and that N more would have made is a
/// success and the bonus is spent; when N would not be enough, or the die showed 1, it stays. Initiative simply
/// adds it and spends it.</para>
/// <para>Before the roll: <see cref="SkillBonus"/> N on the next check of one of <see cref="SkillList"/>
/// ("3,14"; empty: any skill); <see cref="CheckBonus"/> N on the next ability check of one of
/// <see cref="CheckList"/> ("0,2": Strength, Constitution; empty: any).</para>
/// When one is spent the variables are cleared, the player reads the text given (or a plain line), the kind is left
/// in <see cref="Used"/> and the script named in <see cref="UsedScript"/> runs on the creature.
/// </summary>
public static class ForkOnceBonus
{
    public const string AfterBonus = "OW_AFTER_BONUS", AfterKinds = "OW_AFTER_KINDS", AfterText = "OW_AFTER_TEXT",
        SkillBonus = "OW_SKILL_ONCE", SkillList = "OW_SKILL_ONCE_SKILLS", SkillText = "OW_SKILL_ONCE_TEXT",
        CheckBonus = "OW_CHECK_ONCE", CheckList = "OW_CHECK_ONCE_ABILITIES", CheckText = "OW_CHECK_ONCE_TEXT",
        Used = "OW_ONCE_USED", UsedScript = "OW_ONCE_SCRIPT";
    public const int Attack = 1, Save = 2, Initiative = 4, Skill = 8, Check = 16;
    /// <summary>1: the bonuses armed are one and the same, for whatever roll comes first (moment of prescience).</summary>
    public const string OneOfAny = "OW_ONCE_ANY";

    public static void ArmAny(Creature c, int bonus)
    {
        foreach (var (name, value) in new[] { (AfterBonus, bonus), (AfterKinds, Attack | Save | Initiative), (SkillBonus, bonus), (CheckBonus, bonus), (OneOfAny, 1) })
        {
            c.Locals.Ints[name] = value;
            c.Locals.Touch(name);
        }
        foreach (var name in new[] { SkillList, CheckList })
            if (c.Locals.Strings.Remove(name)) c.Locals.Touch(name);
    }

    public static void ClearAny(Creature c)
    {
        if (!c.Locals.Ints.ContainsKey(OneOfAny)) return;
        foreach (var name in new[] { AfterBonus, AfterKinds, SkillBonus, CheckBonus, OneOfAny })
            if (c.Locals.Ints.Remove(name)) c.Locals.Touch(name);
    }

    static bool Tabletop(World w) => w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) == 0;

    /// <summary>The bonus armed for this kind of roll, without spending it; 0: none.</summary>
    public static int Armed(World w, Creature c, int kind) =>
        c.Locals.Ints.GetValueOrDefault(AfterBonus) is var n and > 0 && (c.Locals.Ints.GetValueOrDefault(AfterKinds) & kind) != 0 && Tabletop(w) ? n : 0;

    /// <summary>
    /// A roll that failed: whether the armed bonus turns it into a success (<paramref name="shortBy"/> is how much
    /// the total fell short). Spends it when it does. A natural 1 is not asked.
    /// </summary>
    public static int TakeAfter(World w, Creature c, int kind, int shortBy)
    {
        int n = Armed(w, c, kind);
        if (n <= 0 || shortBy > n) return 0;
        Spend(w, c, kind, n, AfterBonus, AfterKinds, AfterText);
        return n;
    }

    /// <summary>Initiative: adds the armed bonus and spends it.</summary>
    public static int TakeInitiative(World w, Creature c)
    {
        int n = Armed(w, c, Initiative);
        if (n > 0) Spend(w, c, Initiative, n, AfterBonus, AfterKinds, AfterText);
        return n;
    }

    /// <summary>The bonus declared for the next check of this skill; spends it.</summary>
    public static int TakeSkill(World w, Creature c, int skill)
    {
        int n = c.Locals.Ints.GetValueOrDefault(SkillBonus);
        if (n <= 0 || !Tabletop(w)) return 0;
        string list = c.Locals.Strings.GetValueOrDefault(SkillList) ?? "";
        if (list.Length > 0 && !list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Any(s => int.TryParse(s, out int id) && id == skill)) return 0;
        Spend(w, c, Skill, n, SkillBonus, SkillList, SkillText);
        return n;
    }

    /// <summary>
    /// The bonus declared for the next check of this ability (request 64; <see cref="CheckList"/> "0,2", empty: any
    /// ability); spends it.
    /// </summary>
    public static int TakeCheck(World w, Creature c, int ability)
    {
        int n = c.Locals.Ints.GetValueOrDefault(CheckBonus);
        if (n <= 0 || !Tabletop(w)) return 0;
        string list = c.Locals.Strings.GetValueOrDefault(CheckList) ?? "";
        if (list.Length > 0 && !list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Any(s => int.TryParse(s, out int id) && id == ability)) return 0;
        Spend(w, c, Check, n, CheckBonus, CheckList, CheckText);
        return n;
    }

    /// <summary>
    /// Request 345 (psionic disciplines: Fate, Liberty, Planes): the creature int OW_NEXT_ROLL_BONUS_ plus a kind, "GRAPPLE"
    /// (its next grapple check, to start, keep, escape or move in a grapple) "SAVE" (its next saving throw, any kind; request 470 item 6, the shadowy halfling's lucky touch; added before the roll, spent win or lose) or "SPELLRESISTANCE" (its next check to get past
    /// a target's spell or power resistance), is added to that check and cleared, win or lose. The string
    /// OW_NEXT_ROLL_VS_ plus the kind, when set, names the creature types (";", as the creature-type names, or race rows)
    /// it counts against: against others it is neither added nor cleared. A skill, save or ability check, or any d20 at all,
    /// is already covered by <see cref="SkillBonus"/>, <see cref="AfterBonus"/>, <see cref="CheckBonus"/> and ForkLuck.
    /// </summary>
    public const string NextPrefix = "OW_NEXT_ROLL_BONUS_", NextVsPrefix = "OW_NEXT_ROLL_VS_";

    public static int TakeNext(World w, Creature c, string kind, GameObject? versus)
    {
        string local = NextPrefix + kind;
        int n = c.Locals.Ints.GetValueOrDefault(local);
        if (n == 0 || !Tabletop(w)) return 0;
        if (c.Locals.Strings.GetValueOrDefault(NextVsPrefix + kind) is { Length: > 0 } vs)
        {
            if (versus is not Creature foe) return 0;
            string type = CreatureRules.CreatureType(w, foe);
            bool fits = vs.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(x => x.Equals(type, StringComparison.OrdinalIgnoreCase) || int.TryParse(x, out int race) && (race == foe.Race || race == ForkRaceOverlay.Of(foe)));
            if (!fits) return 0;
        }
        c.Locals.Ints.Remove(local); c.Locals.Touch(local);
        if (c.Locals.Strings.Remove(NextVsPrefix + kind)) c.Locals.Touch(NextVsPrefix + kind);
        return n;
    }

    static void Spend(World w, Creature c, int kind, int n, string bonus, string other, string text)
    {
        string line = c.Locals.Strings.GetValueOrDefault(text) ?? "";
        c.Locals.Ints.Remove(bonus); c.Locals.Touch(bonus);
        if (c.Locals.Ints.Remove(other)) c.Locals.Touch(other);
        if (c.Locals.Strings.Remove(other)) c.Locals.Touch(other);
        if (c.Locals.Strings.Remove(text)) c.Locals.Touch(text);
        ClearAny(c);
        c.Locals.Ints[Used] = kind; c.Locals.Touch(Used);
        if (c.HasPlayer) w.Output?.SendMessage(c, line.Length > 0 ? line : $"Insight: +{n} on this roll.");
        if (c.Locals.Strings.GetValueOrDefault(UsedScript) is { Length: > 0 } script) w.Scripts?.Run(script, c.Id);
    }
}
