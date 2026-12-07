using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>What a requested check came to (request 491). <c>Roll</c> is the die (0 when the target was immune to the save), <c>Bonus</c> everything added, <c>Total</c> both; <c>Success</c> follows the rules of the kind.</summary>
public readonly record struct CheckResult(int Kind, int Id, int Dc, int Roll, int Bonus, int Total, bool Success, bool Immune, string Reason);

/// <summary>
/// Request 491: a dungeon master (an AI or a human) asks for a check of one creature, the engine rolls it with all the creature's own bonuses, shows the result to the
/// players in the combat log with the reason, and gives it back. Tabletop 3.5: a skill check d20 + skill modifier against the DC, never an automatic success or failure
/// (SkillSystem.Check); a saving throw d20 + save, a natural 1 failing and a natural 20 succeeding (CreatureRules.RollSave, which is what the classic side rolls too);
/// an ability check d20 + the ability's modifier + what the creature adds to that ability's checks (ForkClassRules.AbilityCheck), no automatic result.
/// </summary>
public static class ForkChecks
{
    public const int Skill = 0, Save = 1, Ability = 2;
    public static readonly string[] AbilityNames = { "Strength", "Dexterity", "Constitution", "Intelligence", "Wisdom", "Charisma" };

    /// <summary>Whether the request names something that exists: a skill row, a save 1 Fortitude, 2 Reflex, 3 Will, an ability 0–5.</summary>
    public static bool Valid(World w, int kind, int id) => kind switch
    {
        Skill => id >= 0 && id < w.Resources.TwoDA("skills").RowCount,
        Save => id is >= 1 and <= 3,
        Ability => id is >= 0 and <= 5,
        _ => false,
    };

    /// <summary>
    /// Rolls the check now and calls <paramref name="done"/> with the result (on the game thread, before this returns); null (and no call) when the creature is dead or gone or the
    /// kind and id are not a check. A save: <paramref name="dc"/> is the difficulty of the save; the creature's immunities count (the result is a success with no roll).
    /// </summary>
    public static CheckResult? Request(World w, Creature c, int kind, int id, int dc, string reason = "", Action<CheckResult>? done = null)
    {
        if (c.IsDestroyed || !Valid(w, kind, id)) return null;
        dc = Math.Clamp(dc, 0, 255);
        reason = reason.Trim();
        var result = kind switch
        {
            Skill => RollSkill(w, c, id, dc, reason),
            Save => RollSave(w, c, id, dc, reason),
            _ => RollAbility(w, c, id, dc, reason),
        };
        if (c.HasPlayer) w.Output?.Notify("check-result", c, new { kind, id, dc, roll = result.Roll, bonus = result.Bonus, total = result.Total, success = result.Success, immune = result.Immune, reason }, c);
        done?.Invoke(result);
        return result;
    }

    static CheckResult RollSkill(World w, Creature c, int skill, int dc, string reason)
    {
        var skills = w.System<Skills.SkillSystem>();
        var r = skills.Check(c, skill, dc, feedback: false);
        string label = skills.SkillName(skill) + (reason.Length > 0 ? " (" + reason + ")" : "");
        skills.Report(c, r, label: label);
        return new CheckResult(Skill, skill, dc, r.Take20 ? 20 : r.Roll, r.Bonus, r.Total, r.Success, false, reason);
    }

    static CheckResult RollSave(World w, Creature c, int save, int dc, string reason)
    {
        int roll = 0, bonus = 0;
        int outcome = CreatureRules.RollSave(w, c, save, dc, reason: reason, rolled: (r, b) => { roll = r; bonus = b; });
        bool ok = outcome != CreatureRules.SaveFailed;
        return new CheckResult(Save, save, dc, roll, bonus, roll + bonus, ok, outcome == CreatureRules.SaveImmune, reason);
    }

    static CheckResult RollAbility(World w, Creature c, int ability, int dc, string reason)
    {
        int roll = ForkConditions.D20?.Invoke() ?? Random.Shared.Next(1, 21);
        int bonus = CreatureRules.Modifier(CreatureRules.AbilityScore(w, c, ability)) + Combat.ForkClassRules.AbilityCheck(w, c, ability, rolled: true);
        bool ok = ForkOnceEffect.CheckPasses(w, c, roll, bonus, dc, out roll);
        string text = $"{c.Name.Resolve(w.Resources.Talk)} : {AbilityNames[ability]} Check{(reason.Length > 0 ? " (" + reason + ")" : "")} : *{(ok ? "success" : "failure")}* : ({roll} + {bonus} = {roll + bonus} vs. DC: {dc})";
        if (c.HasPlayer) w.Output?.SendFeedback(c, text, FeedbackKind.UseSkill);
        return new CheckResult(Ability, ability, dc, roll, bonus, roll + bonus, ok, false, reason);
    }
}
