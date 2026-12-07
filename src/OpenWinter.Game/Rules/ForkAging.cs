using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Growing old (a fork addition; Player's Handbook p.109). fork_age.2da (Race, Adult, Dice1..Dice3, Middle, Old,
/// Venerable, MaxDice) has a race's ages; a race without a row doesn't age. At middle age, old age and venerable age a
/// character loses 1, 2 and 3 points of Strength, Dexterity and Constitution and gains 1 point of Intelligence, Wisdom
/// and Charisma, each on top of the last. What has come of it is kept on the character, not worked out from its age
/// each time: some who stop aging keep what they had, and nothing is given back when a threshold moves.
/// Player characters only, and only under the tabletop rules; a character from before this (no OW_AgeVer in its file)
/// has an age nobody chose by these rules, and doesn't age until its player has set one.
/// </summary>
public static class ForkAging
{
    public const int Adult = 0, MiddleAge = 1, Old = 2, Venerable = 3;
    /// <summary>What is written into a character's file once its age counts.</summary>
    public const int Version = 1;
    /// <summary>The bodily abilities' loss by stage: 1, then 2 more, then 3 more.</summary>
    static readonly int[] Loss = { 0, 1, 3, 6 };
    static readonly string[] DiceColumns = { "Dice1", "Dice2", "Dice3" };

    /// <summary>A race's row; -1 without one.</summary>
    static readonly ConditionalWeakTable<TwoDA, Dictionary<int, int>> Cache = new();

    static int Row(World w, int race)
    {
        var t = w.Resources.TwoDA("fork_age");
        if (t.RowCount == 0) return -1;
        var rows = Cache.GetValue(t, static t =>
        {
            var map = new Dictionary<int, int>();
            for (int i = 0; i < t.RowCount; i++)
                if (t.GetInt(i, "Race", -1) is int race and >= 0) map.TryAdd(race, i);
            return map;
        });
        return rows.GetValueOrDefault(race, -1);
    }

    static int Value(World w, int race, string column) =>
        Row(w, race) is int r and >= 0 ? w.Resources.TwoDA("fork_age").GetInt(r, column, 0) : 0;

    /// <summary>Whether the race grows old at all.</summary>
    public static bool Ages(World w, int race) => Row(w, race) >= 0;

    /// <summary>
    /// The race whose years the creature counts: the row laid over its race (the dragonborn of the rite of rebirth, Races of the
    /// Dragon p.10: its own middle, old and venerable ages, counted from the day it hatched) when fork_age has a row for it, else its race.
    /// </summary>
    public static int AgeRace(World w, Creature c) => ForkRaceOverlay.Of(c) is >= 0 and var over && Ages(w, over) ? over : c.Race;

    /// <summary>Whether these rules are played and the creature is one they hold for.</summary>
    public static bool Applies(World w, Creature c) => c.IsPC && c.AgeRules > 0 && w.Pnp(PnpRule.Aging) && Ages(w, AgeRace(w, c));

    /// <summary>The stage an age is at for a race: 0 adult, 1 middle age, 2 old, 3 venerable.</summary>
    public static int StageAt(World w, int race, int age, int scale = 1)
    {
        int r = Row(w, race);
        if (r < 0) return Adult;
        var t = w.Resources.TwoDA("fork_age");
        int stage = Adult;
        if (t.GetInt(r, "Middle", 0) is int middle and > 0 && age >= middle * Math.Max(1, scale)) stage = MiddleAge;
        if (t.GetInt(r, "Old", 0) is int old and > 0 && age >= old * Math.Max(1, scale)) stage = Old;
        if (t.GetInt(r, "Venerable", 0) is int venerable and > 0 && age >= venerable * Math.Max(1, scale)) stage = Venerable;
        return stage;
    }

    /// <summary>The stage of the creature's years (which may be further than what has come of them).</summary>
    public static int Stage(World w, Creature c) => StageAt(w, AgeRace(w, c), c.Age, Scale(w, c));

    /// <summary>
    /// How many times the years of the race's table are for this creature (request 437, fork_age_scale.2da: Feat, Mult, Label): the
    /// biggest Mult of the rows whose feats it has, else 1. A kobold of dragon blood lives five or ten times as long.
    /// </summary>
    public static int Scale(World w, Creature c) => ScaleBy(w, f => CreatureRules.HasFeat(w, c, f, ignoreUses: true));

    /// <summary>
    /// Request 476: the same scale for a list of feats (a character that is still being made: the feats it will get), so the age
    /// chosen at creation is kept within what those feats allow.
    /// </summary>
    public static int ScaleOf(World w, IEnumerable<int> feats)
    {
        var have = feats as ISet<int> ?? feats.ToHashSet();
        return ScaleBy(w, have.Contains);
    }

    static int ScaleBy(World w, Func<int, bool> has)
    {
        var t = w.Resources.TwoDA("fork_age_scale");
        int mult = 1;
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Mult", 1) is int m and > 1 && m > mult && FeatsOf(t.Get(i, "Feat") ?? "").Any(has)) mult = m;
        return mult;
    }

    /// <summary>The feat rows a cell lists (feat.2da rows split by ";", or a range such as 3841-3855).</summary>
    public static IEnumerable<int> FeatsOf(string cell)
    {
        if (cell.Length == 0 || cell == "****") yield break;
        foreach (string part in cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int dash = part.IndexOf('-', 1);
            if (dash > 0 && int.TryParse(part[..dash], out int lo) && int.TryParse(part[(dash + 1)..], out int hi))
            {
                for (int f = lo; f <= hi && f - lo < 2000; f++) yield return f;
            }
            else if (int.TryParse(part, out int one)) yield return one;
        }
    }

    /// <summary>What an age does to an ability at these stages: the body's loss, the mind's gain.</summary>
    public static int Adjustment(int ability, int physical, int mental) =>
        ability is NwRules.AbilityStr or NwRules.AbilityDex or NwRules.AbilityCon
            ? -Loss[Math.Clamp(physical, Adult, Venerable)] : Math.Clamp(mental, Adult, Venerable);

    /// <summary>A score with the creature's age in it. Age never takes a score below 1.</summary>
    public static int Adjust(World w, Creature c, int ability, int score)
    {
        if ((c.AgePhysical | c.AgeMental) == 0 || !Applies(w, c)) return score;
        int by = Adjustment(ability, c.AgePhysical, c.AgeMental);
        if (by < 0 && (Ageless(w, c) & NoAgePenalty) != 0) return score;      // request 433: the body's loss is never counted
        return by >= 0 ? score + by : Math.Max(Math.Min(score, 1), score + by);
    }

    /// <summary>
    /// Brings what the creature's years have come to up to its age: a stage it has reached and hasn't yet felt. Nothing
    /// is taken back by this. True when something changed.
    /// </summary>
    public static bool Settle(World w, Creature c)
    {
        if (!c.IsPC || c.AgeRules <= 0 || !Ages(w, AgeRace(w, c))) return false;
        int stage = Stage(w, c);
        int physical = (Ageless(w, c) & NoBodilyLoss) != 0 ? c.AgePhysical : Math.Max(c.AgePhysical, stage);
        if (physical == c.AgePhysical && stage <= c.AgeMental) return false;
        c.AgePhysical = physical;
        c.AgeMental = Math.Max(c.AgeMental, stage);
        Changed(w, c);
        return true;
    }

    /// <summary>
    /// Makes the creature this old (a script's SetAge, or the player of an older character choosing): what its years have
    /// come to is that age's, younger or older. From then on its age counts.
    /// </summary>
    public static void SetAge(World w, Creature c, int age)
    {
        c.Age = Math.Max(0, age);
        if (!c.IsPC) return;
        int stage = Ages(w, AgeRace(w, c)) ? Stage(w, c) : Adult;
        if (c.AgeRules > 0 && stage == c.AgePhysical && stage == c.AgeMental) return;
        c.AgeRules = Version;
        c.AgePhysical = c.AgeMental = stage;
        Changed(w, c);
    }

    /// <summary>The age at which the creature is venerable (its race's, with its years' scale); 0 for a race that doesn't age.</summary>
    public static int VenerableAt(World w, Creature c) => Value(w, c.Race, "Venerable") * Math.Max(1, Scale(w, c));

    /// <summary>
    /// The years past venerable age it will live: the race's MaxDice (a number of dice, or CHA for a kobold's Charisma bonus
    /// in years) rolled, times its years' scale. -1 when the race has none (it doesn't die of its years).
    /// </summary>
    public static int LifeRoll(World w, Creature c)
    {
        int r = Row(w, c.Race);
        if (r < 0) return -1;
        string cell = w.Resources.TwoDA("fork_age").Get(r, "MaxDice") ?? "";
        int years;
        if (cell.Equals("CHA", StringComparison.OrdinalIgnoreCase)) years = Math.Max(1, CreatureRules.BaseAbility(w, c, NwRules.AbilityCha));
        else if (Dice(cell) is var (count, faces)) { years = 0; for (int i = 0; i < count; i++) years += Random.Shared.Next(faces) + 1; }
        else return -1;
        return Math.Max(1, years * Math.Max(1, Scale(w, c)));
    }

    /// <summary>
    /// A character from before these rules (no OW_AgeVer) of a race that ages, played under them: its player is asked once per
    /// login to set its age, within what the books allow; that age is then the one that counts. Not answered: asked again next time.
    /// </summary>
    public static void AskLegacy(World w, Creature c)
    {
        if (!c.IsPC || !c.HasPlayer || c.IsDMAvatar || c.AgeRules > 0 || !w.Pnp(PnpRule.Aging) || !Ages(w, c.Race)) return;
        int cls = c.Classes.Count > 0 ? c.Classes[0].Class : 0;
        if (StartingRange(w, c.Race, cls, Scale(w, c)) is not var (min, max)) return;
        string prompt = $"这个角色是在年龄规则出现之前创建的。请填写 TA 现在几岁（{min}–{max} 岁）；填了之后才开始计年龄、受年龄影响。现在写的是 {c.Age} 岁。取消的话下次登录再问。";
        ForkPrompt.Text(w, c, prompt, 4, answer =>
        {
            if (!int.TryParse(answer?.Trim(), out int age) || age <= 0)
            {
                w.Output?.SendMessage(c, "没有填年龄，下次登录再问。");
                return;
            }
            age = Starting(w, c.Race, cls, age, Scale(w, c));
            SetAge(w, c, age);
            w.Output?.SendMessage(c, $"年龄设为 {age} 岁。");
        });
    }

    /// <summary>
    /// The rite of rebirth's end (Races of the Dragon p.10, "Age" and the Mechanics of Rebirth): the new dragonborn comes out an
    /// adult whatever its age was, loses every bonus and penalty its years had given, and grows old again from then on (middle age
    /// after 200 years, by the dragonborn's own table once fork_age has a row for the race laid over). Its years begin again at the
    /// race's adult age; what its years have come to is nothing.
    /// </summary>
    public static void Reborn(World w, Creature c)
    {
        c.AgeRules = Version;
        c.AgePhysical = c.AgeMental = Adult;
        if (Ages(w, AgeRace(w, c))) c.Age = Value(w, AgeRace(w, c), "Adult") * Scale(w, c);
        Changed(w, c);
    }

    /// <summary>What a creature's agelessness covers (bits, as OW_AGELESS has them).</summary>
    public const int NoBodilyLoss = 1, NoOldAgeDeath = 2, NoMagicalAging = 4, NoAgePenalty = 8;

    /// <summary>
    /// What the creature's classes make it ageless in (fork_ageless.2da: Class, Level, Mode): Timeless Body (monk 17,
    /// druid 15, soulborn 19) and the like is mode 5: no more bodily loss from age, penalties already taken stay, the
    /// mind's gains still come, and magical aging does nothing; death still comes when its time is up.
    /// </summary>
    public static int Ageless(World w, Creature c)
    {
        var t = w.Resources.TwoDA("fork_ageless");
        int mode = c.Locals.Ints.GetValueOrDefault(ForkAgeRules.AgelessVariable);   // what a script declared (MakeAgeless)
        for (int i = 0; i < t.RowCount; i++)
        {
            bool byClass = t.GetInt(i, "Class", -1) is int cls and >= 0 && CreatureRules.ClassLevel(c, cls) is int level and > 0
                && level >= t.GetInt(i, "Level", 1);
            if (byClass || ByRace(t, i, c) || ByFeat(w, t, i, c)) mode |= t.GetInt(i, "Mode", 0);
        }
        return mode;
    }

    /// <summary>Request 433: a row's Race column (racialtypes.2da row), for the creature's race as the rules read it.</summary>
    static bool ByRace(Aurora.Formats.TwoDA t, int row, Creature c) =>
        t.GetInt(row, "Race", -1) is int race and >= 0 && (c.Race == race || ForkRaceOverlay.TraitRace(c) == race);

    /// <summary>Request 433: a row's Feat column (feat.2da rows split by ";", or a range such as 3841-3855): any one the creature has.</summary>
    static bool ByFeat(World w, Aurora.Formats.TwoDA t, int row, Creature c) => HasAny(w, c, t.Get(row, "Feat") ?? "");

    /// <summary>Whether the creature has any feat a cell lists (feat.2da rows split by ";", or a range such as 3841-3855).</summary>
    static bool HasAny(World w, Creature c, string cell) => FeatsOf(cell).Any(f => CreatureRules.HasFeat(w, c, f, ignoreUses: true));

    /// <summary>Constitution carries hit points with it.</summary>
    static void Changed(World w, Creature c)
    {
        if (c.RulesInitialised) CreatureRules.SyncHitPoints(w, c);
    }

    /// <summary>
    /// Which of the three columns of starting ages a class has (fork_age_class.2da: Class, Group): 1 for those who need
    /// little schooling (barbarian, rogue, sorcerer), 2 (bard, fighter, paladin, ranger), 3 for the long-schooled
    /// (cleric, druid, monk, wizard). A class the table doesn't have counts as 2.
    /// </summary>
    public static int ClassGroup(World w, int cls)
    {
        var t = w.Resources.TwoDA("fork_age_class");
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Class", -1) == cls) return Math.Clamp(t.GetInt(i, "Group", 2), 1, 3);
        return 2;
    }

    /// <summary>A cell such as 2d6 or 4d100: how many dice of how many faces. Null for anything else.</summary>
    public static (int Count, int Faces)? Dice(string cell)
    {
        int d = cell.IndexOf('d', StringComparison.OrdinalIgnoreCase);
        return d > 0 && int.TryParse(cell.AsSpan(0, d), out int count) && int.TryParse(cell.AsSpan(d + 1), out int faces) && count > 0 && faces > 0
            ? (count, faces) : null;
    }

    /// <summary>The dice a race adds to its adulthood for a starting age of that class.</summary>
    public static (int Count, int Faces)? StartingDice(World w, int race, int cls) =>
        Row(w, race) is int r and >= 0 ? Dice(w.Resources.TwoDA("fork_age").Get(r, DiceColumns[ClassGroup(w, cls) - 1])) : null;

    /// <summary>
    /// The ages a new character of that race and class may be given, or null for a race that doesn't age: no younger
    /// than adulthood and one year for each of its starting dice (the book's least), no older than the first year of
    /// venerable age (the book sets no upper end; past that the years left are no longer the player's to know).
    /// </summary>
    public static (int Min, int Max)? StartingRange(World w, int race, int cls, int scale = 1) =>
        Row(w, race) < 0 ? null : GroupRange(w, race, ClassGroup(w, cls), scale);

    static (int Min, int Max) GroupRange(World w, int race, int group, int scale = 1)
    {
        int r = Row(w, race);
        int min = Value(w, race, "Adult") + (Dice(w.Resources.TwoDA("fork_age").Get(r, DiceColumns[Math.Clamp(group, 1, 3) - 1]))?.Count ?? 0);
        scale = Math.Max(1, scale);   // request 437: a longer-lived creature's years are all the table's times the scale
        return (min * scale, Math.Max(min, Value(w, race, "Venerable")) * scale);
    }

    /// <summary>
    /// What character creation shows for a race while these rules are played (null otherwise): the least age for each
    /// of the three class groups, the most, and where middle, old and venerable age begin.
    /// </summary>
    public static object? ChargenInfo(World w, int race) =>
        !w.Pnp(PnpRule.Aging) || Row(w, race) < 0 ? null : new
        {
            min = new[] { 1, 2, 3 }.Select(g => GroupRange(w, race, g).Min).ToArray(),
            max = GroupRange(w, race, 2).Max,
            stages = new[] { Value(w, race, "Middle"), Value(w, race, "Old"), Value(w, race, "Venerable") },
            // Request 476: fork_age_scale's rows (Mult above 1): the age range grows by the biggest Mult whose feats the player picked.
            scales = Scales(w),
        };

    /// <summary>fork_age_scale's rows for the character screen: the feats and the Mult (rows of Mult 1 or less left out).</summary>
    public static object[] Scales(World w)
    {
        var t = w.Resources.TwoDA("fork_age_scale");
        var list = new List<object>();
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "Mult", 1) is int m and > 1 && FeatsOf(t.Get(i, "Feat") ?? "").ToArray() is { Length: > 0 } feats)
                list.Add(new { feats, mult = m });
        return list.ToArray();
    }

    /// <summary>A new character's age: what its player chose, kept within <see cref="StartingRange"/> while these rules are played.</summary>
    public static int Starting(World w, int race, int cls, int chosen, int scale = 1) =>
        w.Pnp(PnpRule.Aging) && StartingRange(w, race, cls, scale) is var (min, max) ? Math.Clamp(chosen, min, max) : chosen;
}
