using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The engine's truename magic (A16, a fork addition): the numbers of Tome of Magic's truenamer and its utterances (ToM ch. 3:
/// the class p.198–203, utterances p.211–228, the laws p.211–212) that the native version of the system works by — the Truespeak
/// check's DC against a creature, an object or a place, the Law of Resistance, Speak Unto the Masses, raising an utterance's spell
/// level or beating spell resistance with the check, the save DC, and how many utterances a truenamer knows in each lexicon.
/// The system is chosen by itself (<see cref="ForkSystems"/> code <see cref="System"/>, tabletop rules only, PRC8's version by
/// default); while PRC8's is played nothing here is used.
/// </summary>
public static class ForkTruenames
{
    /// <summary>The ForkSystems code of the native truename magic.</summary>
    public const string System = "TRUENAMES";
    /// <summary>The utterances the native version knows (Label Name Lexicon Level Reverse Spell PrcSpell Effect Book).</summary>
    public const string UtteranceTable = "fork_utterance";
    /// <summary>classes.2da row of PRC8's truenamer.</summary>
    public const int Truenamer = PrcKnownLearning.Truenamer;

    /// <summary>The three lexicons (ToM p.211): creatures, objects, places.</summary>
    public enum Lexicon { EvolvingMind = 1, CraftedTool = 2, PerfectedMap = 3 }

    /// <summary>Whether the native version is played in this game.</summary>
    public static bool On(World w) => ForkSystems.On(w, System);

    /// <summary>Utterances reach 60 feet unless they say otherwise (ToM p.211).</summary>
    public const int RangeFeet = 60;
    /// <summary>In magical silence the utterance fails one time in five whatever the check (ToM p.211).</summary>
    public const int SilenceFailurePercent = 20;
    /// <summary>Defensive truespeaking: −5 on the check for each foe that could make an attack of opportunity (ToM p.211).</summary>
    public const int DefensivePenaltyPerFoe = 5;
    /// <summary>Raising the check's DC by 5 beats the target's spell resistance outright (ToM p.211).</summary>
    public const int IgnoreResistanceDc = 5;
    /// <summary>Each spell level an utterance is raised by for concentration and dispelling costs 4 on the DC (ToM p.211).</summary>
    public const int PerRaisedLevelDc = 4;
    /// <summary>Law of Resistance (ToM p.212): each success with the same utterance the same day adds 2 to its DC.</summary>
    public const int ResistancePerSuccess = 2;
    /// <summary>Known Personal Truename (ToM p.200): +4 on the check to speak one's own truename.</summary>
    public const int PersonalTruenameBonus = 4;

    /// <summary>The check's DC against a creature (evolving mind, ToM p.211): 15 + twice its CR.</summary>
    public static int CreatureDc(int challengeRating) => 15 + 2 * Math.Max(0, challengeRating);

    /// <summary>
    /// Against one's own truename (Known Personal Truename, ToM p.200): 15 + twice the Hit Dice + 2; the speaker adds
    /// <see cref="PersonalTruenameBonus"/> to the check.
    /// </summary>
    public static int SelfDc(int hitDice) => 15 + 2 * Math.Max(1, hitDice) + 2;

    /// <summary>Against an object (crafted tool, ToM p.219): 15 + twice its caster level (a mundane object: 15).</summary>
    public static int ObjectDc(int casterLevel) => 15 + 2 * Math.Max(0, casterLevel);

    /// <summary>Against a place (perfected map, ToM p.211): 25 + five times the utterance's level, 5 more in a magical area.</summary>
    public static int PlaceDc(int utteranceLevel, bool magicalArea = false) => 25 + 5 * Math.Max(1, utteranceLevel) + (magicalArea ? 5 : 0);

    /// <summary>
    /// Speak Unto the Masses (17th level, ToM p.201): one utterance at several creatures of the same type, each within 30 feet of
    /// another; the DC is the strongest one's plus 2 for every creature past the first.
    /// </summary>
    public static int MassDc(IReadOnlyCollection<int> challengeRatings) =>
        challengeRatings.Count == 0 ? CreatureDc(0) : CreatureDc(challengeRatings.Max()) + 2 * (challengeRatings.Count - 1);

    /// <summary>Feet between any two creatures of a Speak Unto the Masses utterance.</summary>
    public const int MassSpacingFeet = 30;

    /// <summary>
    /// The whole check's DC: the base (creature, object, place or mass) plus the Law of Resistance for the successes with this
    /// utterance today, 5 to beat spell resistance, 4 for each spell level the utterance is raised by.
    /// </summary>
    public static int CheckDc(int baseDc, int successesToday = 0, bool ignoreResistance = false, int raisedLevels = 0) =>
        baseDc + ResistancePerSuccess * Math.Max(0, successesToday) + (ignoreResistance ? IgnoreResistanceDc : 0) + PerRaisedLevelDc * Math.Max(0, raisedLevels);

    /// <summary>The save DC of an utterance (ToM p.200): 10 + half the truenamer level + Charisma modifier.</summary>
    public static int SaveDc(int truenamerLevel, int charismaModifier) => 10 + Math.Max(0, truenamerLevel) / 2 + charismaModifier;

    /// <summary>
    /// Law of Sequence (ToM p.212): an utterance with a duration can't be spoken again while it lasts (its reverse counts as the
    /// same utterance); other utterances, even of the same name at another level, may be.
    /// </summary>
    public static bool SequenceAllows(bool sameUtteranceStillActive) => !sameUtteranceStillActive;

    /// <summary>Utterances known in a lexicon at a truenamer level (table 3-1).</summary>
    public static int KnownAt(int level, Lexicon lexicon)
    {
        if (level <= 0) return 0;
        int l = Math.Min(level, 20);
        return lexicon switch
        {
            Lexicon.EvolvingMind => l,
            Lexicon.CraftedTool => CraftedKnown[l - 1],
            Lexicon.PerfectedMap => PerfectedKnown[l - 1],
            _ => 0,
        };
    }
    static readonly int[] CraftedKnown = [0, 0, 0, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5];
    static readonly int[] PerfectedKnown = [0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4];

    /// <summary>The highest utterance level a truenamer of this level can learn in a lexicon (table 3-1); 0 none yet.</summary>
    public static int MaxLevelAt(int level, Lexicon lexicon)
    {
        if (level <= 0) return 0;
        int l = Math.Min(level, 20);
        return lexicon switch
        {
            Lexicon.EvolvingMind => EvolvingMax[l - 1],
            Lexicon.CraftedTool => CraftedMax[l - 1],
            Lexicon.PerfectedMap => PerfectedMax[l - 1],
            _ => 0,
        };
    }
    static readonly int[] EvolvingMax = [1, 1, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 6, 6, 6];
    static readonly int[] CraftedMax = [0, 0, 0, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5];
    static readonly int[] PerfectedMax = [0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4];

    /// <summary>Knowledge Focus (Ex): +3 on one Knowledge skill at 2nd, 7th, 10th and 14th level (ToM p.200).</summary>
    public static int KnowledgeFocusCount(int level) => (level >= 2 ? 1 : 0) + (level >= 7 ? 1 : 0) + (level >= 10 ? 1 : 0) + (level >= 14 ? 1 : 0);
    public const int KnowledgeFocusBonus = 3;

    /// <summary>Bonus recitation feats at 8th and 15th level (ToM p.200).</summary>
    public static int RecitationFeats(int level) => (level >= 8 ? 1 : 0) + (level >= 15 ? 1 : 0);

    /// <summary>Truename Research as a bonus feat at 6th (ToM p.200).</summary>
    public const int TruenameResearchLevel = 6;
    /// <summary>Scry Name (Su), 9th: once a day, scrying (no save) for one round after a successful check (ToM p.201).</summary>
    public const int ScryLevel = 9, ScryPerDay = 1;
    /// <summary>Distant Whisper (Su), 13th: three times a day, a whispered message to a creature after a check at 15 + twice its CR (ToM p.201).</summary>
    public const int WhisperLevel = 13, WhisperPerDay = 3;
    /// <summary>Speak Unto the Masses (Su), 17th (ToM p.201).</summary>
    public const int MassLevel = 17;
    /// <summary>Name of Power (Su), 20th (ToM p.201).</summary>
    public const int NameOfPowerLevel = 20;

    /// <summary>A truenamer's effective caster level for its utterances (ToM p.211): its truenamer level.</summary>
    public static int CasterLevel(int truenamerLevel) => Math.Max(1, truenamerLevel);
}
