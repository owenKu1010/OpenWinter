using OpenWinter.Game.Combat;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 738: PRC scripts use SKILL_LORE where the book says a Knowledge skill. fork_lore_alias.2da (Script, Kind CHECK or
/// BONUS, Skills: skills.2da labels joined with ';', Mode) says which: under the tabletop rules a listed script's GetSkillRank
/// and GetIsSkillSuccessful of Lore take the best of those skills (CHECK), and its bonuses and penalties to Lore (effects and
/// item properties) go to each of them (BONUS). Script is the script that is running (an include's code runs under the script
/// that includes it); a trailing '*' matches a prefix. Everything else keeps Lore.
/// </summary>
public static class ForkLoreAlias
{
    public const string Table = "fork_lore_alias";
    public const int Lore = 7;
    /// <summary>The tag of the extra item properties a listed script's Lore bonus brought: they go with it.</summary>
    public const string CopyTag = "OW_LORE_ALIAS";

    /// <summary>The skills Lore stands for in the running script; empty: Lore itself.</summary>
    public static List<int> Of(World w, Call c, int skill, bool bonus)
    {
        var found = new List<int>();
        if (skill != Lore || !ForkClassRules.Pnp(w)) return found;
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return found;
        string script = c.Thread.Program.Name, kind = bonus ? "BONUS" : "CHECK";
        for (int i = 0; i < t.RowCount; i++)
        {
            string name = t.Get(i, "Script");
            if (name.Length == 0 || !t.Get(i, "Kind").Equals(kind, StringComparison.OrdinalIgnoreCase)) continue;
            if (name.EndsWith('*') ? !script.StartsWith(name[..^1], StringComparison.OrdinalIgnoreCase) : !script.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            var skills = w.Resources.TwoDA("skills");
            foreach (var label in t.Get(i, "Skills").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (skills.Find("Label", label) is >= 0 and var row && !found.Contains(row)) found.Add(row);
            if (found.Count > 0) break;
        }
        return found;
    }

    public static bool IsLoreBonus(World w, ItemProperty p) =>
        p.SubType == Lore && p.Type == EffectConstants.Of(w)["ITEM_PROPERTY_SKILL_BONUS"];
}
