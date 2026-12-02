using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>The languages of a new character: how many it may choose, those it has anyway, and those to choose from (fork_language.2da rows).</summary>
public sealed record LanguagePick(int Slots, List<int> Own, List<int> Choices);

/// <summary>
/// Languages (a fork addition, tabletop rules; OW_RULES_CLASSIC turns them off). The module's data holds the list
/// (fork_language.2da) and its scripts do the learning; the engine offers it when a player enters or takes a level, and
/// checks cls_pres_* LANG rows. A new character chooses its first ones at creation. A character's languages are the bits of the local int <see cref="Local"/>.
///
/// A race's own languages, by its racialtypes.2da row (any row; a row without them is treated as before): ForkLangAuto, the
/// fork_language rows it speaks from birth ("0;18"); ForkLangBonus, those it may choose with its Intelligence ("3;5", or
/// "*": any that isn't secret: fork_language Secret 1, as Druidic); ForkLangClassSkill 1: Speak Language is always a class
/// skill for it (<see cref="ClassSkill"/>; the module's script prices a language by it). A character made before its race
/// had ForkLangAuto gets those languages as it enters; nothing it chose is taken back. The bits hold 31 languages.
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

    static bool Tabletop(World w) => w.Pnp(PnpRule.Languages);
    public const int MaxLanguages = 31;

    /// <summary>A racialtypes.2da list of fork_language rows ("0;18"); null when the column is empty or missing.</summary>
    static List<int>? RaceList(World w, int race, string column)
    {
        string text = w.Resources.TwoDA("racialtypes").Get(race, column);
        if (text.Length == 0) return null;
        var list = new List<int>();
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(part, out int row) && (uint)row < MaxLanguages) list.Add(row);
        return list;
    }

    /// <summary>A language nobody learns for the asking (fork_language Secret; Druidic).</summary>
    public static bool Secret(World w, int language)
    {
        var t = w.Resources.TwoDA("fork_language");
        return t.GetInt(language, "Secret", 0) != 0 || t.Get(language, "Label").Contains("Druid", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The languages the race speaks from birth by its own row (ForkLangAuto), as bits; 0 without the column and under classic rules.</summary>
    public static int RaceAuto(World w, int race) =>
        Tabletop(w) && RaceList(w, race, "ForkLangAuto") is { } list ? list.Aggregate(0, (mask, l) => mask | 1 << l) : 0;

    /// <summary>Whether the creature speaks the language (a fork_language row). Under classic rules everybody understands everything.</summary>
    public static bool Speaks(World w, Creature c, int language) => !Missing(w, c, language);

    /// <summary>Speak Language is a class skill for the creature whatever its class (its race's ForkLangClassSkill).</summary>
    public static bool ClassSkill(World w, Creature c) =>
        Tabletop(w) && w.Resources.TwoDA("racialtypes").GetInt(Rules.ForkRaceOverlay.TraitRace(c), "ForkLangClassSkill", 0) != 0;

    /// <summary>An existing character gets the languages its race has from birth; none is taken away.</summary>
    public static void GrantRaceAuto(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(InitLocal) == 0 || RaceAuto(w, c.Race) is not (not 0 and var auto)) return;
        int has = c.Locals.Ints.GetValueOrDefault(Local);
        if ((has | auto) != has) c.Locals.Ints[Local] = has | auto;
    }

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
        // the race's own row says (ForkLangAuto, ForkLangBonus); else the table's bits for the book's seven, anything for the rest
        var auto = RaceList(w, race, "ForkLangAuto");
        string bonusText = w.Resources.TwoDA("racialtypes").Get(race, "ForkLangBonus");
        var bonus = bonusText == "*" ? null : RaceList(w, race, "ForkLangBonus");
        bool byRow = auto != null || bonusText.Length > 0;
        for (int i = 0; i < Math.Min(t.RowCount, MaxLanguages); i++)
        {
            if (byRow)
            {
                if (auto != null && auto.Contains(i) || auto == null && race <= LastBookRace && Has(i, "Auto", race)) own.Add(i);
                else if (bonusText == "*" ? !Secret(w, i) : bonus != null ? bonus.Contains(i) : race > LastBookRace ? !Secret(w, i) : Has(i, "Bonus", race)) choices.Add(i);
                else if (cls >= 0 && Has(i, "Classes", cls)) choices.Add(i);
            }
            else if (race <= LastBookRace && Has(i, "Auto", race) || kobold && i == Draconic) own.Add(i);
            else if (race > LastBookRace && !Secret(w, i) || race <= LastBookRace && Has(i, "Bonus", race) || cls >= 0 && Has(i, "Classes", cls)) choices.Add(i);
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
        if (entering) GrantRaceAuto(w, c);
        if (entering && c.Locals.Ints.GetValueOrDefault(InitLocal) != 0 && c.Locals.Ints.GetValueOrDefault(FreeLocal) <= 0
            && ForkClassCounts.LanguagesOwed(w, c) <= 0) return;   // a class's bonus language still to choose (request 251)
        w.Scripts?.Run(PickScript, c.Id);
    }

    // ---- Who understands what (players, other creatures, spells) ----

    /// <summary>A creature that isn't a player: the fork_language rows it speaks ("0;18"), set by the module's author.</summary>
    public const string NpcLocal = "OW_LANGS";
    /// <summary>Kinds of creature and what they speak (Tag, Appearance, Race, Langs "0;18"; the first row that fits, a Tag before an Appearance before a Race).</summary>
    public const string CreatureTable = "fork_creature_lang";
    /// <summary>A local int or an effect's tag: speaks and understands every spoken language (tongues); understands and reads every one (comprehend languages).</summary>
    public const string AllName = "OW_LANG_ALL", HearName = "OW_LANG_HEAR";
    /// <summary>A local int or an effect's tag (OW_TELEPATHY_100): feet within which it talks mind to mind with anything that has a language.</summary>
    public const string TelepathyName = "OW_TELEPATHY";
    /// <summary>Set once a character that started as a barbarian has paid to read and write.</summary>
    public const string LiterateLocal = "ZH_LANG_LITERATE";
    /// <summary>The language a creature is speaking now: a fork_language row plus one (0: its usual one).</summary>
    public const string SpeakingLocal = "OW_SPEAK_LANG";
    const int AllLanguages = int.MaxValue;

    /// <summary>The fork_language row of Common (the row labelled so, else 18), or -1 without the table.</summary>
    public static int Common(World w)
    {
        var t = w.Resources.TwoDA("fork_language");
        for (int i = 0; i < Math.Min(t.RowCount, MaxLanguages); i++)
            if (t.Get(i, "Label").Equals("Common", StringComparison.OrdinalIgnoreCase)) return i;
        return t.RowCount > 18 ? 18 : -1;
    }

    static int Mask(string list)
    {
        int mask = 0;
        foreach (var part in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(part, out int row) && (uint)row < MaxLanguages) mask |= 1 << row;
        return mask;
    }

    /// <summary>
    /// The languages the creature speaks, as bits. A player's are its own (ZH_LANG). Another creature's: what its module
    /// says (OW_LANGS), else its kind's row in fork_creature_lang, else its race's from birth, else Common with an
    /// Intelligence of 3 or more and nothing below that; any it was taught besides (ZH_LANG) count too.
    /// Under classic rules everybody speaks everything.
    /// </summary>
    public static int Known(World w, Creature c)
    {
        if (!Tabletop(w)) return AllLanguages;
        int own = c.Locals.Ints.GetValueOrDefault(Local);
        if (c.IsPC) return own;
        // A psicrystal speaks its master's (接口 268), so its telepathic speech has a language to go with.
        if (Rules.ForkPsicrystal.MasterOf(w, c) is { } master && Rules.ForkPsicrystal.MasterOf(w, master) == null) return own | Known(w, master);
        if (c.Locals.Strings.GetValueOrDefault(NpcLocal) is { Length: > 0 } said) return own | Mask(said);
        if (c.Locals.Ints.GetValueOrDefault(NpcLocal) is not 0 and var bits) return own | bits;
        var t = w.Resources.TwoDA(CreatureTable);
        int best = -1, rank = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int fits = t.Get(r, "Tag") is { Length: > 0 } tag ? (tag.Equals(c.Tag, StringComparison.OrdinalIgnoreCase) ? 3 : 0)
                : t.Get(r, "Appearance").Length > 0 ? (t.GetInt(r, "Appearance", -1) == c.AppearanceType ? 2 : 0)
                : t.Get(r, "Race").Length > 0 && t.GetInt(r, "Race", -1) == c.Race ? 1 : 0;
            if (fits > rank) (best, rank) = (r, fits);
        }
        if (best >= 0) return own | Mask(t.Get(best, "Langs"));
        if (RaceAuto(w, c.Race) is not 0 and var auto) return own | auto;
        int common = Common(w);
        return own | (common >= 0 && Thinks(c) ? 1 << common : 0);
    }

    // AbilityScore never goes below 3; an animal's 1 or 2 is in its own score.
    static bool Thinks(Creature c) => c.Abilities[NwRules.AbilityInt] >= 3;

    /// <summary>Whether the creature can say something in the language.</summary>
    public static bool CanSpeak(World w, Creature c, int language) =>
        !Tabletop(w) || (uint)language < MaxLanguages && ((Known(w, c) & (1 << language)) != 0 || ForkSenses.Named(c, AllName) > 0);

    /// <summary>A character reads and writes what it speaks, save one who has only ever been a barbarian and hasn't paid for it.</summary>
    public static bool Literate(World w, Creature c) =>
        !Tabletop(w) || c.Locals.Ints.GetValueOrDefault(LiterateLocal) != 0
        || c.Classes.Count == 0 && Thinks(c)
        || c.Classes.Any(x => x.Class != NwRules.ClassBarbarian && x.Level > 0);

    /// <summary>
    /// Whether the creature understands the language when it hears it, or reads it when <paramref name="written"/>: one it
    /// speaks (and can read); any spoken one under tongues; any heard or read under comprehend languages.
    /// </summary>
    public static bool Understands(World w, Creature c, int language, bool written = false)
    {
        if (!Tabletop(w) || (uint)language >= MaxLanguages) return true;
        if (ForkSenses.Named(c, HearName) > 0 || !written && ForkSenses.Named(c, AllName) > 0) return true;
        return (Known(w, c) & (1 << language)) != 0 && (!written || Literate(w, c));
    }

    /// <summary>What a creature speaks when nothing says otherwise: Common if it has it, else its first language; -1 with none.</summary>
    public static int Speaking(World w, Creature c)
    {
        if (!Tabletop(w)) return -1;
        if (c.Locals.Ints.GetValueOrDefault(SpeakingLocal) - 1 is >= 0 and var chosen && CanSpeak(w, c, chosen)) return chosen;
        int known = Known(w, c), common = Common(w);
        if (known == 0) return -1;
        if (common >= 0 && (known & (1 << common)) != 0) return common;
        return System.Numerics.BitOperations.TrailingZeroCount(known);
    }

    /// <summary>Whether one can make itself understood to the other in speech: a language one speaks and the other understands, or telepathy in reach.</summary>
    public static bool CanTalk(World w, Creature speaker, Creature listener)
    {
        if (!Tabletop(w) || speaker == listener) return true;
        if (Telepathy(w, speaker, listener)) return true;
        int known = Known(w, speaker);
        if (ForkSenses.Named(speaker, AllName) > 0 && Known(w, listener) != 0) return true;
        for (int i = 0; i < MaxLanguages; i++)
            if ((known & (1 << i)) != 0 && Understands(w, listener, i)) return true;
        return false;
    }

    /// <summary>Mind to mind: either has telepathy that reaches the other, and both have a language.</summary>
    public static bool Telepathy(World w, Creature a, Creature b)
    {
        int feet = Math.Max(ForkSenses.Named(a, TelepathyName), ForkSenses.Named(b, TelepathyName));
        if (feet <= 0 || Known(w, a) == 0 || Known(w, b) == 0) return false;
        return a.Area == b.Area && System.Numerics.Vector3.Distance(a.Position, b.Position) <= feet * 0.3048f;
    }
}
