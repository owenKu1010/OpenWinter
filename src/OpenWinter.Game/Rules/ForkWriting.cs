using System.Text.RegularExpressions;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Writing in a language (request 348, L6; tabletop rules with languages): a placeable or item with
/// <see cref="LanguageLocal"/> shows its description, examined, only to one who reads that language. Another rolls once
/// (DC 20, Decipher Script or Intelligence) for the gist: <see cref="GistLocal"/> if the author wrote one, else the words
/// in 【 】 and [ ] and the numbers among the gibberish. Failed, it sees only the gibberish.
/// </summary>
public static partial class ForkWriting
{
    /// <summary>On a placeable or item: the fork_language row its description is written in, plus one.</summary>
    public const string LanguageLocal = "OW_WRITTEN_LANG";
    /// <summary>On it: what one who only gets the gist reads (optional).</summary>
    public const string GistLocal = "OW_WRITTEN_GIST";
    const string TriedPrefix = "OW_READ_";
    public const int Dc = 20;

    [GeneratedRegex(@"【[^】]*】|\[[^\]]*\]|\d+")]
    private static partial Regex KeyWords();

    /// <summary>What <paramref name="reader"/> reads of the description.</summary>
    public static string Read(World w, Creature reader, GameObject written, string description, Func<int>? die = null)
    {
        int language = written.Locals.Ints.GetValueOrDefault(LanguageLocal) - 1;
        if (language < 0 || description.Length == 0 || !w.Pnp(PnpRule.Languages) || ForkLanguages.Understands(w, reader, language, written: true)) return description;
        string name = ForkLanguages.Name(w, language);
        // the result is kept with the reader for writings of the same tag; a failed one may be tried again after a level
        string key = $"{TriedPrefix}{language}_{written.Tag}";
        int had = reader.Locals.Ints.GetValueOrDefault(key);
        if (had >= 0 && had != reader.TotalLevel + 1)
        {
            int skill = w.System<SkillSystem>().Added(SkillSystem.SkillDecipher);
            int mod = skill >= 0 && CreatureRules.HasSkill(w, reader, skill) && CreatureRules.SkillRankBase(reader, skill) > 0
                ? CreatureRules.SkillRank(w, reader, skill) : CreatureRules.AbilityModifier(w, reader, NwRules.AbilityInt);
            int roll = die?.Invoke() ?? Random.Shared.Next(1, 21);
            had = roll + mod >= Dc ? -1 : reader.TotalLevel + 1;
            reader.Locals.Ints[key] = had;
            if (reader.HasPlayer)
                w.Output?.SendFeedback(reader, $"解读{name}：{roll} + {mod} = {roll + mod}，难度 {Dc}，{(had < 0 ? "看出了大意" : "看不懂")}", FeedbackKind.SavingThrow);
        }
        if (had >= 0) return ForkSpeech.Foreign(w, description, language);
        if (written.Locals.Strings.GetValueOrDefault(GistLocal) is { Length: > 0 } gist) return $"〔{name}·大意〕{gist}";
        var words = KeyWords().Matches(description).Select(m => m.Value).ToList();
        return $"〔{name}·大意〕{string.Join(" … ", words)}\n{ForkSpeech.Foreign(w, description, language)}";
    }
}
