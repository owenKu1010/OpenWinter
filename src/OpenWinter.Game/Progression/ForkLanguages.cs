using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>The languages of a new character: how many it may choose, those it has anyway, and those to choose from (fork_language.2da rows).</summary>
public sealed record LanguagePick(int Slots, List<int> Own, List<int> Choices);

/// <summary>
/// Languages (a fork addition, tabletop rules; OW_RULES_CLASSIC turns them off). The module's data holds the list
/// (fork_language.2da) and its scripts do the learning; the engine offers it when a player enters or takes a level, and
/// checks cls_pres_* LANG rows. A new character chooses its first ones at creation. A character's languages are the bits of the local int <see cref="Local"/>.
/// </summary>
public static class ForkLanguages
{
    public const string Local = "ZH_LANG", PickScript = "zh_lang_pick";
    /// <summary>The scripts' notes on a character: it has been given its first languages; how many it may still choose without paying.</summary>
    public const string InitLocal = "ZH_LANG_INIT", FreeLocal = "ZH_LANG_FREE";
    /// <summary>The races past the book's seven may learn any language.</summary>
    const int LastBookRace = 6;
    const string KoboldLabel = "kobold";
    const int Draconic = 0;

    static bool Tabletop(World w) => w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) == 0;

    public static bool Missing(World w, Creature c, int language) =>
        Tabletop(w) && (uint)language < 31 && (c.Locals.Ints.GetValueOrDefault(Local) & (1 << language)) == 0;

    /// <summary>LANGPICK: of the languages in the bit mask, at least <paramref name="count"/> must be known.</summary>
    public static bool TooFew(World w, Creature c, int among, int count) =>
        Tabletop(w) && System.Numerics.BitOperations.PopCount((uint)(c.Locals.Ints.GetValueOrDefault(Local) & among)) < count;

    public static string Name(World w, int language) =>
        w.Resources.TwoDA("fork_language").GetInt(language, "Name", -1) is >= 0 and var strref ? w.Resources.TlkString((uint)strref) : $"#{language}";

    /// <summary>
    /// What a new character speaks and may choose: its race's own languages, and one of its race's or class's bonus
    /// languages for each point of Intelligence bonus. Null under the classic rules or without the module's table.
    /// </summary>
    public static LanguagePick? ForNew(World w, Creature c, int cls)
    {
        var t = w.Resources.TwoDA("fork_language");
        if (t.RowCount == 0 || !Tabletop(w)) return null;
        int race = c.Race;
        bool Has(int row, string column, int bit) => bit < 31 && (t.GetInt(row, column, 0) & (1 << bit)) != 0;
        bool kobold = w.Resources.TwoDA("racialtypes").Get(race, "Label").Contains(KoboldLabel, StringComparison.OrdinalIgnoreCase);
        var own = new List<int>();
        var choices = new List<int>();
        for (int i = 0; i < Math.Min(t.RowCount, 31); i++)
        {
            if (race <= LastBookRace && Has(i, "Auto", race) || kobold && i == Draconic) own.Add(i);
            else if (race > LastBookRace || Has(i, "Bonus", race) || cls >= 0 && Has(i, "Classes", cls)) choices.Add(i);
        }
        return new(Math.Clamp(CreatureRules.AbilityModifier(w, c, NwRules.AbilityInt), 0, choices.Count), own, choices);
    }

    /// <summary>Why the chosen languages aren't allowed (too few is fine: what is left is chosen later).</summary>
    public static void Check(LanguagePick? pick, List<int> chosen, List<RuleError> errors)
    {
        if (pick == null) return;
        if (chosen.Count > pick.Slots) errors.Add(new("languages", $"You can choose {pick.Slots} languages."));
        if (chosen.Any(l => !pick.Choices.Contains(l))) errors.Add(new("languages", "That language is not available to you."));
    }

    /// <summary>Gives a new character its languages, in the scripts' locals.</summary>
    public static void Learn(Creature c, LanguagePick? pick, List<int> chosen)
    {
        if (pick == null) return;
        c.Locals.Ints[Local] = pick.Own.Concat(chosen).Aggregate(0, (mask, l) => mask | 1 << l);
        c.Locals.Ints[InitLocal] = 1;
        if (pick.Slots > chosen.Count) c.Locals.Ints[FreeLocal] = pick.Slots - chosen.Count;
    }

    /// <summary>
    /// Lets the module's script show what the player can learn now (nothing happens without that script). As one enters
    /// the game only what it was to choose at creation; a level's skill points can buy more.
    /// </summary>
    public static void Offer(World w, Creature c, bool entering = false)
    {
        if (!c.IsPC || !Tabletop(w)) return;
        if (entering && c.Locals.Ints.GetValueOrDefault(InitLocal) != 0 && c.Locals.Ints.GetValueOrDefault(FreeLocal) <= 0) return;
        w.Scripts?.Run(PickScript, c.Id);
    }
}
