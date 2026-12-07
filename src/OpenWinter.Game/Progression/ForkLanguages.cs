using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>The languages of a new character: how many it may choose, those it has anyway, and those to choose from (fork_language.2da rows).</summary>
public sealed record LanguagePick(int Slots, List<int> Own, List<int> Choices);

/// <summary>
/// Languages (a fork addition, tabletop rules; OW_RULES_CLASSIC turns them off). The module's data holds the list
/// (fork_language.2da) and its scripts do the learning; the engine offers it when a player enters or takes a level, and
/// checks cls_pres_* LANG rows. A new character chooses its first ones at creation. A character's languages are bits of
/// local ints, 31 to each (request 351): <see cref="Local"/> holds rows 0-30 as ever, ZH_LANG1 rows 31-61, and so on
/// (<see cref="LocalName"/>). Methods answering an int mask give rows 0-30 only.
///
/// A race's own languages, by its racialtypes.2da row (any row; a row without them is treated as before): ForkLangAuto, the
/// fork_language rows it speaks from birth ("0;18"); ForkLangBonus, those it may choose with its Intelligence ("3;5", or
/// "*": any that isn't secret: fork_language Secret 1, as Druidic); ForkLangClassSkill 1: Speak Language is always a class
/// skill for it (<see cref="ClassSkill"/>; the module's script prices a language by it). A character made before its race
/// had ForkLangAuto gets those languages as it enters; nothing it chose is taken back.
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
    /// <summary>How many languages one local int holds, and how many such locals there are.</summary>
    public const int PerLocal = 31, Locals = 32;
    public const int MaxLanguages = PerLocal * Locals;

    /// <summary>The local int holding the <paramref name="index"/>th block of 31 languages.</summary>
    public static string LocalName(int index) => index == 0 ? Local : Local + index;

    /// <summary>The rows the creature has learnt itself (its ZH_LANG locals), in order.</summary>
    public static SortedSet<int> Learnt(Creature c)
    {
        var rows = new SortedSet<int>();
        for (int k = 0; k < Locals; k++)
        {
            int bits = c.Locals.Ints.GetValueOrDefault(LocalName(k));
            if (bits == 0) continue;
            for (int b = 0; b < PerLocal; b++)
                if ((bits & (1 << b)) != 0) rows.Add(k * PerLocal + b);
        }
        return rows;
    }

    public static bool HasLearnt(Creature c, int language) =>
        (uint)language < MaxLanguages && (c.Locals.Ints.GetValueOrDefault(LocalName(language / PerLocal)) & (1 << (language % PerLocal))) != 0;

    /// <summary>Writes the language into the creature's own; false when it had it or there is no such row.</summary>
    public static bool Teach(Creature c, int language)
    {
        if ((uint)language >= MaxLanguages || HasLearnt(c, language)) return false;
        string name = LocalName(language / PerLocal);
        c.Locals.Ints[name] = c.Locals.Ints.GetValueOrDefault(name) | 1 << (language % PerLocal);
        return true;
    }

    /// <summary>Rows 0-30 as bits.</summary>
    static int Bits(IEnumerable<int> rows) => rows.Aggregate(0, (mask, l) => (uint)l < PerLocal ? mask | 1 << l : mask);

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

    /// <summary>The languages the race speaks from birth by its own row (ForkLangAuto); none without the column and under classic rules.</summary>
    public static List<int> RaceAutoRows(World w, int race) => Tabletop(w) ? RaceList(w, race, "ForkLangAuto") ?? [] : [];

    /// <summary><see cref="RaceAutoRows"/> as bits (rows 0-30).</summary>
    public static int RaceAuto(World w, int race) => Bits(RaceAutoRows(w, race));

    /// <summary>Whether the creature speaks the language (a fork_language row). Under classic rules everybody understands everything.</summary>
    public static bool Speaks(World w, Creature c, int language) => !Missing(w, c, language);

    /// <summary>Speak Language is a class skill for the creature whatever its class (its race's ForkLangClassSkill).</summary>
    public static bool ClassSkill(World w, Creature c) =>
        Tabletop(w) && w.Resources.TwoDA("racialtypes").GetInt(Rules.ForkRaceOverlay.TraitRace(c), "ForkLangClassSkill", 0) != 0;

    /// <summary>An existing character gets the languages its race has from birth; none is taken away.</summary>
    public static void GrantRaceAuto(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(InitLocal) == 0 || Rules.ForkReincarnate.Reincarnated(c)) return;   // a new body teaches no tongue
        foreach (int language in RaceAutoRows(w, c.Race)) Teach(c, language);
    }

    public static bool Missing(World w, Creature c, int language) =>
        Tabletop(w) && (uint)language < MaxLanguages && !HasLearnt(c, language) && !FeatGives(w, c, language);

    /// <summary>
    /// fork_feat_lang.2da (Feat, Language; request 393, E54), tabletop rules only: a feat that lets its owner speak a language (a
    /// fork_language row) without learning it. A feat may have several rows.
    /// </summary>
    public const string FeatTable = "fork_feat_lang";

    /// <summary>The fork_language rows the creature's feats give it.</summary>
    public static List<int> FeatRows(World w, Creature c)
    {
        var rows = new List<int>();
        if (!Tabletop(w)) return rows;
        var t = w.Resources.TwoDA(FeatTable);
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Language", -1) is >= 0 and var language && language < MaxLanguages
                && CreatureRules.HasFeat(w, c, t.GetInt(i, "Feat", -1), ignoreUses: true)) rows.Add(language);
        return rows;
    }

    static bool FeatGives(World w, Creature c, int language) => FeatRows(w, c).Contains(language);

    /// <summary>The languages the creature has learnt or its feats give.</summary>
    static bool Has(World w, Creature c, int language) => HasLearnt(c, language) || FeatGives(w, c, language);

    /// <summary>LANGPICK: of the languages in the bit mask, at least <paramref name="count"/> must be known.</summary>
    public static bool TooFew(World w, Creature c, int among, int count) => TooFew(w, c, Among(among), count);

    /// <summary>LANGPICK: of the listed languages, at least <paramref name="count"/> must be known.</summary>
    public static bool TooFew(World w, Creature c, IReadOnlyList<int> among, int count) =>
        Tabletop(w) && among.Count(l => Has(w, c, l)) < count;

    static List<int> Among(int bits) => Enumerable.Range(0, PerLocal).Where(b => (bits & (1 << b)) != 0).ToList();

    /// <summary>A LANGPICK row's ReqParam1: a bit mask of rows 0-30, or, written with a ';' ("5;40", "40;"), a list of rows.</summary>
    public static List<int> Among(string param) =>
        param.Contains(';') ? Rows(param) : int.TryParse(param, out int bits) ? Among(bits) : Among(-1);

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
        for (int k = 1; k < Locals; k++) c.Locals.Ints.Remove(LocalName(k));
        c.Locals.Ints[Local] = 0;
        foreach (int language in pick.Own.Concat(chosen)) Teach(c, language);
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
    /// <summary>Request 706: like <see cref="AllName"/> but mind-affecting (psionic tongues): no use with a creature immune to such effects.</summary>
    public const string MindName = "OW_LANG_MIND";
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

    static List<int> Rows(string list)
    {
        var rows = new List<int>();
        foreach (var part in list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(part, out int row) && (uint)row < MaxLanguages) rows.Add(row);
        return rows;
    }

    /// <summary><see cref="KnownRows"/> as bits (rows 0-30). Under classic rules every bit.</summary>
    public static int Known(World w, Creature c) => Tabletop(w) ? Bits(KnownRows(w, c)) : AllLanguages;

    /// <summary>
    /// The languages the creature speaks. A player's are its own (its ZH_LANG locals). Another creature's: what its module
    /// says (OW_LANGS; as an int, rows 0-30), else its kind's row in fork_creature_lang, else its race's from birth, else
    /// Common with an Intelligence of 3 or more and nothing below that; any it was taught besides count too.
    /// Under classic rules everybody speaks everything.
    /// </summary>
    public static SortedSet<int> KnownRows(World w, Creature c)
    {
        if (!Tabletop(w)) return new(Enumerable.Range(0, Math.Min(w.Resources.TwoDA("fork_language").RowCount, MaxLanguages)));
        var own = Learnt(c);
        own.UnionWith(FeatRows(w, c));
        if (c.IsPC) return own;
        SortedSet<int> With(IEnumerable<int> more) { own.UnionWith(more); return own; }
        // A psicrystal speaks its master's (接口 268), so its telepathic speech has a language to go with.
        if (Rules.ForkPsicrystal.MasterOf(w, c) is { } master && Rules.ForkPsicrystal.MasterOf(w, master) == null) return With(KnownRows(w, master));
        if (c.Locals.Strings.GetValueOrDefault(NpcLocal) is { Length: > 0 } said) return With(Rows(said));
        if (c.Locals.Ints.GetValueOrDefault(NpcLocal) is not 0 and var bits) return With(Among(bits));
        if (CreatureRow(w, c) is >= 0 and var best)
        {
            var t = w.Resources.TwoDA(CreatureTable);
            With(Rows(t.Get(best, "Langs")));
            int smart = t.GetInt(best, "IntCommon", 0);
            if (smart > 0 && c.Abilities[NwRules.AbilityInt] >= smart && Common(w) is >= 0 and var also) own.Add(also);
            return own;
        }
        if (RaceAutoRows(w, c.Race) is { Count: > 0 } auto) return With(auto);
        int common = Common(w);
        return With(common >= 0 && Thinks(c) ? [common] : []);
    }

    /// <summary>Whether the language is one the creature speaks (no tongues); always under classic rules.</summary>
    public static bool Knows(World w, Creature c, int language) => !Tabletop(w) || KnownRows(w, c).Contains(language);

    /// <summary>The creature's own tongue: the first it speaks that isn't Common, else Common; -1 with none.</summary>
    public static int Native(World w, Creature c)
    {
        if (!Tabletop(w)) return -1;
        var known = KnownRows(w, c);
        int common = Common(w);
        foreach (int row in known) if (row != common) return row;
        return known.Count > 0 ? common : -1;
    }

    /// <summary>
    /// The fork_creature_lang row of a creature that isn't a player: the first that fits, a Tag before an Appearance
    /// before a Race; -1 for none. Besides Langs it may say (request 349): IntCommon (with that Intelligence or more it
    /// speaks Common too), Telepathy (feet), Tongues 1 (as under tongues, always), Speaks 0 (understands, can't speak).
    /// </summary>
    static int CreatureRow(World w, Creature c)
    {
        if (c.IsPC) return -1;
        var t = w.Resources.TwoDA(CreatureTable);
        int best = -1, rank = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int fits = t.Get(r, "Tag") is { Length: > 0 } tag ? (tag.Equals(c.Tag, StringComparison.OrdinalIgnoreCase) ? 3 : 0)
                : t.Get(r, "Appearance").Length > 0 ? (t.GetInt(r, "Appearance", -1) == c.AppearanceType ? 2 : 0)
                : t.Get(r, "Race").Length > 0 && t.GetInt(r, "Race", -1) == c.Race ? 1 : 0;
            if (fits > rank) (best, rank) = (r, fits);
        }
        return best;
    }

    static int CreatureColumn(World w, Creature c, string column, int none) =>
        CreatureRow(w, c) is >= 0 and var r ? w.Resources.TwoDA(CreatureTable).GetInt(r, column, none) : none;

    /// <summary>Feet of telepathy: OW_TELEPATHY, else the creature table's.</summary>
    static int TelepathyFeet(World w, Creature c) => Math.Max(ForkSenses.Named(c, TelepathyName), CreatureColumn(w, c, "Telepathy", 0));

    static bool HasTongues(World w, Creature c) => ForkSenses.Named(c, AllName) > 0 || CreatureColumn(w, c, "Tongues", 0) != 0;

    static bool MindTongues(Creature c) => ForkSenses.Named(c, MindName) > 0;

    static bool MindImmune(World w, Creature c) =>
        Rules.EffectImmunity.IsImmune(w, c, Scripting.EffectConstants.Of(w)["IMMUNITY_TYPE_MIND_SPELLS"]);

    /// <summary>Whether the listener understands this speaker's words: <see cref="Understands"/>, save where only mind tongues carry them and the other end is immune.</summary>
    public static bool Hears(World w, Creature listener, Creature speaker, int language)
    {
        if (!Understands(w, listener, language)) return false;
        if (!MindTongues(listener) && !MindTongues(speaker)) return true;
        bool listenerOwn = ForkSenses.Named(listener, HearName) > 0 || HasTongues(w, listener) || Knows(w, listener, language);
        if (!listenerOwn && MindImmune(w, speaker)) return false;
        bool speakerOwn = HasTongues(w, speaker) || Knows(w, speaker, language);
        return speakerOwn || !MindTongues(speaker) || !MindImmune(w, listener);
    }

    static bool Mute(World w, Creature c) => CreatureColumn(w, c, "Speaks", 1) == 0;

    // AbilityScore never goes below 3; an animal's 1 or 2 is in its own score.
    static bool Thinks(Creature c) => c.Abilities[NwRules.AbilityInt] >= 3;

    /// <summary>Whether the creature can say something in the language.</summary>
    public static bool CanSpeak(World w, Creature c, int language) =>
        !Tabletop(w) || (uint)language < MaxLanguages && !Mute(w, c) && (Knows(w, c, language) || HasTongues(w, c) || MindTongues(c));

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
        if (ForkSenses.Named(c, HearName) > 0 || !written && (HasTongues(w, c) || MindTongues(c))) return true;
        return Knows(w, c, language) && (!written || Literate(w, c));
    }

    /// <summary>What a creature speaks when nothing says otherwise: Common if it has it, else its first language; -1 with none.</summary>
    public static int Speaking(World w, Creature c)
    {
        if (!Tabletop(w)) return -1;
        if (c.Locals.Ints.GetValueOrDefault(SpeakingLocal) - 1 is >= 0 and var chosen && CanSpeak(w, c, chosen)) return chosen;
        var known = KnownRows(w, c);
        int common = Common(w);
        if (known.Count == 0 || Mute(w, c)) return -1;
        return known.Contains(common) ? common : known.Min;
    }

    /// <summary>Whether one can make itself understood to the other in speech: a language one speaks and the other understands, or telepathy in reach.</summary>
    public static bool CanTalk(World w, Creature speaker, Creature listener)
    {
        if (!Tabletop(w) || speaker == listener) return true;
        if (Telepathy(w, speaker, listener)) return true;
        if (Mute(w, speaker)) return false;
        if (HasTongues(w, speaker) && KnownRows(w, listener).Count > 0) return true;
        if (MindTongues(speaker) && KnownRows(w, listener).Count > 0 && !MindImmune(w, listener)) return true;
        return KnownRows(w, speaker).Any(l => Hears(w, listener, speaker, l));
    }

    /// <summary>Mind to mind: either has telepathy that reaches the other, and both have a language.</summary>
    public static bool Telepathy(World w, Creature a, Creature b)
    {
        int feet = Math.Max(TelepathyFeet(w, a), TelepathyFeet(w, b));
        if (feet <= 0 || KnownRows(w, a).Count == 0 || KnownRows(w, b).Count == 0) return false;
        return a.Area == b.Area && System.Numerics.Vector3.Distance(a.Position, b.Position) <= feet * 0.3048f;
    }
}
