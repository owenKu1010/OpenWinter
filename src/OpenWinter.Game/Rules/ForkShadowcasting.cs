using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The engine's shadow magic (A16, a fork addition): the numbers of Tome of Magic's shadowcaster and its mysteries (ToM ch. 2: the
/// class p.108–113, mysteries p.120–150) that the native version of the system works by — the three tiers of mysteries
/// (apprentice, initiate, master) and how each is used as the shadowcaster rises (arcane, spell-like, supernatural), uses per day,
/// the levels table 2-2 opens, fundamentals, the path rule for learning, save DCs, and the class features.
/// The system is chosen by itself (<see cref="ForkSystems"/> code <see cref="System"/>, tabletop rules only, PRC8's version by
/// default); while PRC8's is played nothing here is used.
/// </summary>
public static class ForkShadowcasting
{
    /// <summary>The ForkSystems code of the native shadow magic.</summary>
    public const string System = "SHADOWCASTING";
    /// <summary>The mysteries the native version knows (Label Name Path Level Position Spell PrcSpell Effect Book).</summary>
    public const string MysteryTable = "fork_mystery";
    /// <summary>classes.2da rows of PRC8's shadowcaster and shadowsmith.</summary>
    public const int Shadowcaster = PrcKnownLearning.Shadowcaster, Shadowsmith = PrcKnownLearning.Shadowsmith;

    /// <summary>The three tiers (ToM p.110): mystery levels 1–3, 4–6 and 7–9. Fundamentals are level 0.</summary>
    public enum Tier { Fundamental = 0, Apprentice = 1, Initiate = 2, Master = 3 }

    /// <summary>How a mystery is used at the shadowcaster's level (ToM p.110).</summary>
    public enum Mode { Arcane = 1, SpellLike = 2, Supernatural = 3 }

    /// <summary>Whether the native version is played in this game.</summary>
    public static bool On(World w) => ForkSystems.On(w, System);

    public static Tier TierOf(int mysteryLevel) => mysteryLevel switch
    {
        <= 0 => Tier.Fundamental,
        <= 3 => Tier.Apprentice,
        <= 6 => Tier.Initiate,
        _ => Tier.Master,
    };

    /// <summary>The highest tier a shadowcaster of this level may learn (ToM p.110): initiate from 7th, master from 13th.</summary>
    public static Tier MaxTier(int level) => level >= 13 ? Tier.Master : level >= 7 ? Tier.Initiate : level >= 1 ? Tier.Apprentice : Tier.Fundamental;

    /// <summary>
    /// How a mystery is used (ToM p.110): the tier the shadowcaster is now learning is arcane; the one below it spell-like; two
    /// below supernatural. So apprentice mysteries are arcane until 7th, spell-like from 7th, supernatural from 13th; initiate
    /// ones arcane until 13th, then spell-like; master ones always arcane. Fundamentals are supernatural.
    /// </summary>
    public static Mode ModeOf(int level, int mysteryLevel)
    {
        var tier = TierOf(mysteryLevel);
        if (tier == Tier.Fundamental) return Mode.Supernatural;
        int below = Math.Max(0, (int)MaxTier(level) - (int)tier);
        return below switch { 0 => Mode.Arcane, 1 => Mode.SpellLike, _ => Mode.Supernatural };
    }

    /// <summary>Uses a day for each time a mystery is known (ToM p.110): arcane once, spell-like twice, supernatural three times.</summary>
    public static int UsesPerDay(Mode mode) => (int)mode;

    /// <summary>An arcane-mode mystery has somatic components (arcane spell failure) and an observer may notice the shadow move (Spot DC 15).</summary>
    public static bool HasSomatic(Mode mode) => mode == Mode.Arcane;
    public const int ShadowSpotDc = 15;

    /// <summary>
    /// The highest mystery level a shadowcaster of this level may have (table 2-2): a tier's three levels open at its 1st, 3rd and
    /// 5th class level (tiers start at 1st, 7th and 13th), so 2nd-level mysteries at 3rd, 4th-level ones at 7th, 9th-level at 17th.
    /// </summary>
    public static int MaxMysteryLevel(int level)
    {
        int max = 0;
        for (int m = 1; m <= 9; m++)
            if (Math.Min(level, 20) >= (m - 1) / 3 * 6 + 1 + (m - 1) % 3 * 2) max = m;
        return level <= 0 ? 0 : max;
    }

    /// <summary>
    /// Uses a day of each known mystery of one level (table 2-2): 0 while that level is not open, then by its mode (1 arcane,
    /// 2 spell-like, 3 supernatural); a mystery learnt twice has two such allotments. No bonus uses for a high ability (ToM p.110).
    /// </summary>
    public static int UsesAt(int level, int mysteryLevel) =>
        mysteryLevel < 1 || mysteryLevel > MaxMysteryLevel(level) ? 0 : UsesPerDay(ModeOf(level, mysteryLevel));

    /// <summary>Mysteries known (ToM p.110): one at 1st and one more each level (a fundamental may be taken in its place).</summary>
    public static int KnownAt(int level) => Math.Clamp(level, 0, 20);

    /// <summary>Fundamentals known (ToM p.109): three at 1st, one more at 4th and every four levels after (8 at 20th).</summary>
    public static int FundamentalsAt(int level) => level <= 0 ? 0 : 3 + Math.Min(level, 20) / 4;

    /// <summary>Fundamentals are used three times a day each (Su), at will from 14th (ToM p.109).</summary>
    public static int FundamentalUses(int level) => level >= 14 ? int.MaxValue : 3;
    public const int FundamentalsAtWillLevel = 14;

    /// <summary>Fundamental save DC (ToM p.109): 10 + Charisma modifier.</summary>
    public static int FundamentalDc(int charismaModifier) => 10 + charismaModifier;

    /// <summary>Mystery save DC (ToM p.110): 10 + mystery level + Charisma modifier.</summary>
    public static int SaveDc(int mysteryLevel, int charismaModifier) => 10 + Math.Max(0, mysteryLevel) + charismaModifier;

    /// <summary>Intelligence needed to use a mystery (ToM p.110): 10 + its level.</summary>
    public static int MinIntelligence(int mysteryLevel) => 10 + Math.Max(0, mysteryLevel);

    /// <summary>A shadowcaster's caster level for its mysteries: its shadowcaster level (ToM p.110).</summary>
    public static int CasterLevel(int level) => Math.Max(1, level);

    /// <summary>
    /// Whether a mystery may be learnt (ToM p.110). Its level must be open (<see cref="MaxMysteryLevel"/>); the first mystery of a path (position 1) then at once. Any later
    /// one also needs every earlier mystery of its path and at least two mysteries of the level just below it.
    /// </summary>
    public static bool CanLearn(int level, int mysteryLevel, int pathPosition, bool earlierOfPathKnown, int knownOfLevelBelow)
    {
        if (mysteryLevel <= 0) return true;
        if (mysteryLevel > MaxMysteryLevel(level)) return false;
        if (pathPosition <= 1) return true;
        return earlierOfPathKnown && knownOfLevelBelow >= 2;
    }

    /// <summary>Bonus feats (from 2nd, ToM p.111): half the paths begun (any mystery known in it), rounded down; fundamentals don't count.</summary>
    public static int BonusFeats(int level, int pathsBegun) => level < 2 ? 0 : Math.Max(0, pathsBegun) / 2;

    /// <summary>Umbral Sight (ToM p.111): darkvision 30 feet at 3rd (or 30 more), and from 11th sees through any darkness to 60 feet.</summary>
    public static int DarkvisionFeet(int level) => level >= 11 ? 60 : level >= 3 ? 30 : 0;
    public const int SeeMagicalDarknessLevel = 11;

    /// <summary>Shadow sustenance (Ex, ToM p.111): 5th eat once a week, 10th sleep one hour, 15th immune to nonmagical poison and disease, 20th no breath, food or sleep.</summary>
    public const int SustenanceFood = 5, SustenanceSleep = 10, SustenanceImmune = 15, SustenanceFull = 20;

    /// <summary>
    /// <see cref="CanLearn"/> for a mystery by its real spell, reading its path and place from fork_mystery; a spell the table
    /// doesn't have is not held back (PRC8's own rule still applies).
    /// </summary>
    public static bool MayLearn(World w, int level, int realSpell, IReadOnlyCollection<int> knownRealSpells)
    {
        var t = w.Resources.TwoDA(MysteryTable);
        int row = -1;
        for (int r = 0; r < t.RowCount && row < 0; r++)
            if (t.GetInt(r, "Spell", -1) == realSpell) row = r;
        if (row < 0) return true;
        int mlevel = t.GetInt(row, "Level", 0), pos = t.GetInt(row, "Position", 0);
        if (mlevel <= 0) return true;
        string path = t.Get(row, "Path");
        bool earlier = true;
        int below = 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            int lv = t.GetInt(r, "Level", 0);
            bool known = knownRealSpells.Contains(t.GetInt(r, "Spell", -1));
            if (known && lv == mlevel - 1) below++;
            if (t.Get(r, "Path") == path && (lv - 1) / 3 == (mlevel - 1) / 3 && t.GetInt(r, "Position", 0) < pos && !known) earlier = false;
        }
        return CanLearn(level, mlevel, pos, earlier, below);
    }
}
