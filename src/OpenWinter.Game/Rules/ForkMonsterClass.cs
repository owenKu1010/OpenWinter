using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Monster classes (a fork addition; Savage Species, Planar Handbook): a race taken a level at a time, some levels
/// of which give no Hit Die. fork_monclass.2da has a row per class level: Class, Level, HD (0: the level gives no hit
/// points, skill points, feat or ability increase; attack and saves are the class's own tables, which repeat the row),
/// then what the creature has by that level in all: Str..Cha, Natural, DR, DRPower, SR, Cold, Fire, PoisonSave (100:
/// immune), and DRBypass (what overcomes the reduction by the book, <see cref="DamageReductionBypass"/>). Race, on any row of the class, names the race it is for. A character that has levels in such a class has
/// what the table says under either rules, as true dragons do; that it must be finished before another class is
/// taken, that no other race takes it, and that an old character with the race's Hit Dice in its racial class has what
/// the class gives by that many Hit Dice (all of it with all of them) are tabletop rules only, the last also under
/// forced racial Hit Dice (<see cref="ForkRacialHitDice"/>) whichever rules. Nothing here applies while polymorphed.
/// </summary>
public static class ForkMonsterClass
{
    public const string Table = "fork_monclass";
    /// <summary>The class PRC gives racial Hit Dice in for an outsider, and every other racial class row an old character may have them in.</summary>
    public const string RacialClassColumn = "RacialClass", RacialDiceColumn = "RacialHD";
    const int Immune = 100, ImmuneResistance = 9999;
    static readonly string[] AbilityColumns = { "Str", "Dex", "Con", "Int", "Wis", "Cha" };

    sealed class ClassRows
    {
        public int Race = -1, RacialClass = -1, RacialDice;
        public readonly SortedDictionary<int, int> Rows = new();      // class level -> table row
        public int Top => Rows.Count > 0 ? Rows.Keys.Max() : 0;
    }

    static readonly ConditionalWeakTable<TwoDA, Dictionary<int, ClassRows>> Cache = new();

    static Dictionary<int, ClassRows> Classes(World w)
    {
        var t = w.Resources.TwoDA(Table);
        return Cache.GetValue(t, static t =>
        {
            var all = new Dictionary<int, ClassRows>();
            for (int r = 0; r < t.RowCount; r++)
            {
                int cls = t.GetInt(r, "Class", -1), level = t.GetInt(r, "Level", 0);
                if (cls < 0 || level < 1) continue;
                if (!all.TryGetValue(cls, out var rows)) all[cls] = rows = new ClassRows();
                rows.Rows[level] = r;
                if (t.GetInt(r, "Race", -1) is >= 0 and var race) rows.Race = race;
                if (t.GetInt(r, RacialClassColumn, -1) is >= 0 and var racial) rows.RacialClass = racial;
                if (t.GetInt(r, RacialDiceColumn, 0) is > 0 and var dice) rows.RacialDice = dice;
            }
            return all;
        });
    }

    static bool Tabletop(World w) => ForkRaceGaps.Tabletop(w);

    public static bool IsMonsterClass(World w, int cls) => Classes(w).ContainsKey(cls);

    /// <summary>The levels a monster class has, 0 for any other class.</summary>
    public static int Levels(World w, int cls) => Classes(w).TryGetValue(cls, out var rows) ? rows.Top : 0;

    /// <summary>Whether that level of the class gives no Hit Die.</summary>
    public static bool EmptyLevel(World w, int cls, int classLevel) =>
        ForkTemplateClass.EmptyLevel(w, cls) || Classes(w).TryGetValue(cls, out var rows) && rows.Rows.TryGetValue(classLevel, out int r) && w.Resources.TwoDA(Table).GetInt(r, "HD", 1) == 0;

    /// <summary>The creature's monster class and the level it counts as having in it, or (-1, 0).</summary>
    public static (int Class, int Level) Of(World w, Creature c)
    {
        var all = Classes(w);
        if (all.Count == 0) return (-1, 0);
        foreach (var cc in c.Classes)
            if (cc.Level > 0 && all.TryGetValue(cc.Class, out var rows)) return (cc.Class, Math.Min(CreatureRules.ClassLevel(c, cc.Class), rows.Top));
        if (!Tabletop(w) && !ForkRacialHitDice.On(w)) return (-1, 0);
        // An old character, or one made under forced racial Hit Dice (either rules, F8 2026-12-06), given the race's Hit Dice in the racial class: with all of them it has all the class would
        // have given it; with some (the user, 2026-12-02: give them) it has what the class gives by that many Hit Dice.
        foreach (var (cls, rows) in all)
            if (rows.Race == c.Race && rows.RacialClass >= 0 && rows.RacialDice > 0 && CreatureRules.ClassLevel(c, rows.RacialClass) is > 0 and var have)
                return (cls, have >= rows.RacialDice ? rows.Top : LevelForDice(w, rows, have));
        return (-1, 0);
    }

    /// <summary>The highest level of the class whose Hit Dice add up to no more than these (levels without one come along).</summary>
    static int LevelForDice(World w, ClassRows rows, int dice)
    {
        var t = w.Resources.TwoDA(Table);
        int sum = 0, best = 0;
        foreach (var (level, r) in rows.Rows)
        {
            sum += t.GetInt(r, "HD", 1) == 0 ? 0 : 1;
            if (sum > dice) break;
            best = level;
        }
        return best;
    }

    static int Value(World w, Creature c, string column) =>
        Row(w, c) is var at and >= 0 ? w.Resources.TwoDA(Table).GetInt(at, column, 0) : 0;

    /// <summary>The table row for the level the creature counts as having, or -1 (no monster class, or polymorphed).</summary>
    static int Row(World w, Creature c)
    {
        if (c.PolymorphForm != null) return -1;
        var (cls, level) = Of(w, c);
        if (cls < 0) return -1;
        int at = -1;
        foreach (var (l, r) in Classes(w)[cls].Rows) { if (l > level) break; at = r; }
        return at;
    }

    /// <summary>Hit Dice: the creature's levels less those of a monster class that give none.</summary>
    public static int HitDice(World w, Creature c)
    {
        int total = c.TotalLevel - ForkTemplateClass.EmptyDice(w, c);
        var all = Classes(w);
        if (all.Count == 0) return total;
        foreach (var cc in c.Classes)
            if (all.ContainsKey(cc.Class))
                for (int l = 1; l <= cc.Level; l++) if (EmptyLevel(w, cc.Class, l)) total--;
        return total;
    }

    /// <summary>The monster class the creature has begun and not finished, or -1 (tabletop rules).</summary>
    public static int Unfinished(World w, Creature c)
    {
        if (!Tabletop(w)) return -1;
        foreach (var cc in c.Classes)
            if (cc.Level > 0 && Levels(w, cc.Class) is > 0 and var top && CreatureRules.ClassLevel(c, cc.Class) < top) return cc.Class;
        return -1;
    }

    /// <summary>Why the creature can't take a level in the class, or null (tabletop rules): another race's class, or its own isn't finished.</summary>
    public static string? Refusal(World w, Creature c, int cls)
    {
        // Forced racial Hit Dice: the race takes its racial class whole instead (ForkRacialHitDice), and the monster
        // class's table gives what it has at that many Hit Dice (Of).
        if (ForkRacialHitDice.Applies(w, c))
            return Classes(w).TryGetValue(cls, out var whole) && whole.Race == c.Race ? "Racial Hit Dice are forced: the race's Hit Dice are taken whole, not as a monster class." : null;
        if (!Tabletop(w)) return null;
        if (Classes(w).TryGetValue(cls, out var rows) && rows.Race >= 0 && rows.Race != c.Race) return "That class is for another race.";
        if (Unfinished(w, c) is >= 0 and var own && own != cls) return "The levels of your race's class must be finished first.";
        if (c.TotalLevel > 0 && rows != null && CreatureRules.ClassLevel(c, cls) == 0) return "A race's class is begun at first level.";
        if (c.TotalLevel == 0 && rows == null && Classes(w).Values.Any(x => x.Race == c.Race)) return "Your race begins in its own class.";
        return null;
    }

    /// <summary>
    /// Request 561: the caster levels the monster class gives in itself at the creature's level in it (fork_monclass CastLevel, a number a row,
    /// the last one at or below the level; an empty column means the class casts at its full level): -1 when it doesn't say or the rules are classic.
    /// </summary>
    public static int CasterLevel(World w, Creature c, int cls)
    {
        if (!Tabletop(w) || !Classes(w).TryGetValue(cls, out var rows)) return -1;
        var t = w.Resources.TwoDA(Table);
        int level = CreatureRules.ClassLevel(c, cls), got = -1;
        foreach (var (l, r) in rows.Rows)
        {
            if (l > level) break;
            if (!t.IsEmpty(r, "CastLevel")) got = Math.Max(0, t.GetInt(r, "CastLevel", 0));
        }
        return got;
    }

    /// <summary>
    /// Request 561: the feats the monster class's row for the creature's level lists (fork_monclass Feats, ';', feat.2da rows: all of them up
    /// to that level, as the other columns do). Given while the level stands and taken back with it, those the creature didn't have already.
    /// Tabletop rules, not while polymorphed. Kept by <see cref="ForkFeatGifts.Sync"/>.
    /// </summary>
    public static void SyncFeats(World w, Creature c)
    {
        const string key = "OW_MONFEATS";
        var want = new List<int>();
        if (Row(w, c) is >= 0 and var at && Tabletop(w))
            foreach (var s in w.Resources.TwoDA(Table).Get(at, "Feats").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (int.TryParse(s, out int f) && f >= 0) want.Add(f);
        var given = (c.Locals.Strings.GetValueOrDefault(key) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
        if (want.Count == 0 && given.Count == 0) return;
        bool changed = false;
        foreach (int f in given.Where(f => !want.Contains(f)).ToList()) { c.Feats.Remove(f); given.Remove(f); changed = true; }
        foreach (int f in want)
            if (!given.Contains(f) && !c.Feats.Contains(f)) { c.Feats.Add(f); given.Add(f); changed = true; }
        if (!changed) return;
        if (given.Count > 0) c.Locals.Strings[key] = string.Join(';', given); else c.Locals.Strings.Remove(key);
        c.Locals.Touch(key);
        w.MarkChanged(c);
    }

    public static int AbilityGrowth(World w, Creature c, int ability) => Value(w, c, AbilityColumns[ability]);
    public static int NaturalArmor(World w, Creature c) => Value(w, c, "Natural");
    public static int SpellResistance(World w, Creature c) => Value(w, c, "SR");

    /// <summary>Request 461, 1: the Regen column, the hit points a round the class's level gives back (a tagged REGENERATE effect, kept by ForkFeatGifts.Sync about once a second).</summary>
    public static int Regeneration(World w, Creature c) => Math.Max(0, Value(w, c, "Regen"));

    /// <summary>
    /// What overcomes the class's damage reduction by the book, as the DRBypass column writes it (the damage reduction
    /// table's way: magic epic good evil lawful chaotic silver coldiron adamantine bludgeoning piercing slashing, "+" all of
    /// them, "|" any one, "-" nothing: "silver|good" for a chain devil's 5/silver or good); null when the row leaves it
    /// empty or writes something else. Until the damage reduction that tells a blow's traits is in the engine, the hit
    /// still meets DRPower (<see cref="DamageReduction"/>); this is the text for it to read then, and for scripts now.
    /// </summary>
    public static string? DamageReductionBypass(World w, Creature c)
    {
        if (Row(w, c) is not (>= 0 and var at)) return null;
        var text = w.Resources.TwoDA(Table).Get(at, "DRBypass").Trim().ToLowerInvariant();
        return ValidBypass(text) ? text : null;
    }

    static readonly HashSet<string> BypassNames = new() { "magic", "epic", "psionic", "good", "evil", "lawful", "chaotic", "silver", "coldiron", "adamantine", "bludgeoning", "piercing", "slashing" };

    /// <summary>"-", or names joined by "+" and "|".</summary>
    public static bool ValidBypass(string text) =>
        text == "-" || text.Length > 0 && text.Split('|').All(any => any.Split('+').All(n => BypassNames.Contains(n.Trim())));

    /// <summary>Damage reduction against a hit of this power; DRPower is the enhancement that overcomes it (0 or empty: none does).</summary>
    public static int DamageReduction(World w, GameObject o, int power) =>
        o is Creature c && Value(w, c, "DR") is > 0 and var dr && (Value(w, c, "DRPower") is not (> 0 and var need) || power < need) ? dr : 0;

    /// <summary>Request 556: damage reduction against a blow with its traits. A row with DRBypass ("silver|good") is stopped by what <see cref="ReductionBlow.StoppedBy"/> says; one without goes by DRPower as before.</summary>
    public static int DamageReduction(World w, GameObject o, ReductionBlow blow)
    {
        if (o is Creature c && blow.Tabletop && Value(w, c, "DR") is > 0 and var dr && DamageReductionBypass(w, c) is { } text && ReductionBypass.Parse(text) is { } bypass)
            return blow.StoppedBy(bypass) ? dr : 0;
        return DamageReduction(w, o, blow.EffectivePower);
    }

    /// <summary>Resistance to cold or fire damage (a great deal: immune), 0 for any other damage.</summary>
    public static int Resistance(World w, GameObject o, int damageType)
    {
        if (o is not Creature c) return 0;
        int cold = (damageType & Combat.CombatK.DamageCold) != 0 ? Value(w, c, "Cold") : 0;
        int fire = (damageType & Combat.CombatK.DamageFire) != 0 ? Value(w, c, "Fire") : 0;
        int best = Math.Max(cold, fire);
        return best >= Immune ? ImmuneResistance : best;
    }

    /// <summary>What the class adds to saving throws against poison (0 when immune: <see cref="PoisonImmune"/>).</summary>
    public static int SaveBonus(World w, Creature c, int saveType) =>
        saveType == NwRules.SaveTypePoison && Value(w, c, "PoisonSave") is > 0 and < Immune and var bonus ? bonus : 0;

    public static bool PoisonImmune(World w, Creature c) => Value(w, c, "PoisonSave") >= Immune;
}
