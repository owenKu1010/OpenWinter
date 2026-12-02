using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Progression;

/// <summary>
/// A class's features going on past its table by a fixed interval (request 226; DMG ch.6 epic classes, CAr/CW/CAd/XPH
/// epic prestige classes). Tabletop rules only: the classic rules keep the tables as they are.
/// fork_classextend.2da, one row per class and feature: Class (classes.2da row), Effect (a label scripts ask for),
/// Feat (feat.2da row or ****), Start (the first class level it grows at), Every (the interval; **** grows once),
/// Amount (added each time), Cap (the last class level it grows at; **** none), Pick (1: each time is a choice the
/// player still has to make, counted as owed until a script settles it).
/// A row with a Feat grants feat Feat+k at its k-th step (k from 0): consecutive rows of feat.2da (Sneak Attack 11d6,
/// 12d6, ...). Effect BONUS_FEAT gives Amount class bonus feats each step and takes over from the class's own bonus
/// feat table from level Start − Every + 1 on (the class's own bonus feats stop: DMG p.207). Any other row is a number
/// scripts read with ClassExtend (rage per day, trap sense, ...).
/// Characters past the rows' Start from before the table (or from before this) catch up as they log in: due feats are
/// added, and the bonus feats and picks they missed are owed (only added, never taken away).
/// </summary>
public static class ForkClassExtend
{
    public const string Table = "fork_classextend";
    public const string BonusFeat = "BONUS_FEAT";

    /// <summary>Creature local int: OW_EPIC_SEEN_ plus the class row, the class level settled up to.</summary>
    public const string SeenLocal = "OW_EPIC_SEEN_";
    /// <summary>Creature local int: OW_EPIC_OWED_ plus the class row, _, the Effect: picks still owed.</summary>
    public const string OwedLocal = "OW_EPIC_OWED_";
    /// <summary>Internal: the legality replay sets it for a level taken before these rules.</summary>
    internal const string OffLocal = "OW_EPIC_OFF";
    /// <summary>Level history entry: taken under these rules; and the owed bonus feats it used.</summary>
    public const string MarkField = "OW_EpicExt", OwedField = "OW_EpicOwed";
    /// <summary>Template list of feats given outside a level (caught up at login, owed picks): legal.</summary>
    public const string GrantedList = "OW_EpicGranted";

    readonly record struct Row(int Class, string Effect, int Feat, int Start, int Every, int Amount, int Cap, bool Pick)
    {
        /// <summary>The steps reached at a class level.</summary>
        public int Steps(int level)
        {
            int top = Cap > 0 ? Math.Min(level, Cap) : level;
            if (top < Start) return 0;
            return Every > 0 ? (top - Start) / Every + 1 : 1;
        }
        public bool IsBonusFeat => Effect.Equals(BonusFeat, StringComparison.OrdinalIgnoreCase);
        /// <summary>The first class level the row takes over at (a bonus feat row: from the level after the last table feat).</summary>
        public int From => Start - Math.Max(1, Every) + 1;
    }

    static List<Row> Rows(World w, int cls)
    {
        var t = w.Resources.TwoDA(Table);
        var rows = new List<Row>();
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "Class", -1) != cls || t.GetInt(i, "Start", -1) is not (> 0 and var start)) continue;
            rows.Add(new Row(cls, t.Get(i, "Effect").Trim(), t.GetInt(i, "Feat", -1), start, t.GetInt(i, "Every", 0),
                t.GetInt(i, "Amount", 1), t.GetInt(i, "Cap", 0), t.GetInt(i, "Pick", 0) == 1));
        }
        return rows;
    }

    /// <summary>The rows count: the table has rows and the tabletop rules are in force.</summary>
    public static bool Active(World w) => w.Resources.TwoDA(Table).RowCount > 0 && !Rules.ForkMetaMagic.Classic(w);

    static bool On(World w, Creature c) => Active(w) && c.Locals.Ints.GetValueOrDefault(OffLocal) == 0;

    /// <summary>Whether the class has rows (and they count).</summary>
    public static bool Has(World w, int cls) => Active(w) && Rows(w, cls).Count > 0;

    /// <summary>The Effect's number at the creature's level in the class: the sum of its rows' steps times Amount; null without a row.</summary>
    public static int? Value(World w, Creature c, int cls, string effect)
    {
        if (!Active(w)) return null;
        var rows = Rows(w, cls).Where(r => r.Effect.Equals(effect, StringComparison.OrdinalIgnoreCase)).ToList();
        if (rows.Count == 0) return null;
        int level = Rules.CreatureRules.ClassLevel(c, cls);
        return rows.Sum(r => r.Steps(level) * r.Amount);
    }

    /// <summary>
    /// The class level a save DC worked out from it counts (request 249; CAr, epic prestige classes): under the tabletop
    /// rules a prestige class's levels past 10 count half, rounded down (14th level counts 12); base classes, classes not
    /// past 10 and the classic rules count every level. Only a ten-level prestige class can go past 10 (shorter ones stop
    /// at classes.2da MaxLevel), so that is all it takes. Needs no fork_classextend.2da.
    /// </summary>
    public static int DCLevel(World w, Creature c, int cls)
    {
        int level = Rules.CreatureRules.ClassLevel(c, cls);
        return level > 10 && !Rules.ForkMetaMagic.Classic(w) && ProgressionRules.IsPrestige(w, cls) ? 10 + (level - 10) / 2 : level;
    }

    static string Owed(int cls, string effect) => OwedLocal + cls + "_" + effect.ToUpperInvariant();

    /// <summary>The picks of an Effect the creature still owes for the class.</summary>
    public static int OwedPicks(Creature c, int cls, string effect) => Math.Max(0, c.Locals.Ints.GetValueOrDefault(Owed(cls, effect)));

    static void AddOwed(Creature c, int cls, string effect, int n)
    {
        int now = OwedPicks(c, cls, effect) + n;
        if (now > 0) c.Locals.Ints[Owed(cls, effect)] = now;
        else c.Locals.Ints.Remove(Owed(cls, effect));
    }

    /// <summary>The feats the rows give up to a class level that the creature doesn't have.</summary>
    public static List<int> DueFeats(World w, Creature c, int cls, int level)
    {
        var due = new List<int>();
        if (!On(w, c)) return due;
        foreach (var r in Rows(w, cls))
        {
            if (r.Feat < 0) continue;
            for (int k = 0; k < r.Steps(level); k++)
                if (r.Feat + k is var f && ProgressionRules.FeatExists(w, f) && !c.Feats.Contains(f) && !due.Contains(f)) due.Add(f);
        }
        return due;
    }

    /// <summary>The bonus feats at a new class level when a BONUS_FEAT row takes over there; null to use the class's table.</summary>
    public static int? BonusFeatSlots(World w, Creature c, int cls, int level)
    {
        if (!On(w, c)) return null;
        var rows = Rows(w, cls).Where(r => r.IsBonusFeat).ToList();
        if (rows.Count == 0 || level < rows.Min(r => r.From)) return null;
        return rows.Sum(r => (r.Steps(level) - r.Steps(level - 1)) * r.Amount);
    }

    /// <summary>Owed bonus feats the level-up of the class offers on top of the level's own.</summary>
    public static int OwedBonusFeats(World w, Creature c, int cls) => On(w, c) ? OwedPicks(c, cls, BonusFeat) : 0;

    /// <summary>
    /// After a level in the class (LevelApplier): the picks of the level are owed, the owed bonus feats it used are
    /// paid, and the class counts as settled up to the level. Marks the level's history entry.
    /// </summary>
    public static void Levelled(World w, Creature c, int cls, int level, int owedBonusUsed, GffStruct? entry)
    {
        if (!On(w, c)) return;
        var rows = Rows(w, cls);
        if (rows.Count == 0) return;
        foreach (var r in rows.Where(r => r.Pick && !r.IsBonusFeat))
            AddOwed(c, cls, r.Effect, (r.Steps(level) - r.Steps(level - 1)) * r.Amount);
        if (owedBonusUsed > 0) AddOwed(c, cls, BonusFeat, -owedBonusUsed);
        c.Locals.Ints[SeenLocal + cls] = level;
        if (entry != null)
        {
            entry.SetByte(MarkField, 1);
            if (owedBonusUsed > 0) entry.SetInt(OwedField, owedBonusUsed);
        }
    }

    /// <summary>
    /// The catch-up as the character logs in: each class past what was settled gets its due feats, owes the picks it
    /// missed, and owes the bonus feats the rows give beyond what the class's own table gave at those levels.
    /// </summary>
    public static bool Settle(World w, Creature c)
    {
        if (!On(w, c) || c.Classes.Count == 0) return false;
        bool changed = false;
        foreach (var cc in c.Classes.ToList())
        {
            var rows = Rows(w, cc.Class);
            if (rows.Count == 0) continue;
            int seen = c.Locals.Ints.GetValueOrDefault(SeenLocal + cc.Class);
            if (seen >= cc.Level) continue;
            foreach (int f in DueFeats(w, c, cc.Class, cc.Level)) { Give(c, f); changed = true; }
            foreach (var r in rows.Where(r => r.Pick && !r.IsBonusFeat))
                if ((r.Steps(cc.Level) - r.Steps(seen)) * r.Amount is > 0 and var n) { AddOwed(c, cc.Class, r.Effect, n); changed = true; }
            if (rows.Any(r => r.IsBonusFeat))
            {
                int owed = 0;
                for (int l = Math.Max(seen + 1, 1); l <= cc.Level; l++)
                    if (BonusFeatSlots(w, c, cc.Class, l) is int now) owed += Math.Max(0, now - ProgressionRules.BonusFeatSlots(w, cc.Class, l));
                if (owed > 0) { AddOwed(c, cc.Class, BonusFeat, owed); changed = true; }
            }
            c.Locals.Ints[SeenLocal + cc.Class] = cc.Level;
        }
        if (changed) w.MarkChanged(c);
        return changed;
    }

    /// <summary>
    /// A script's choice of an owed bonus feat: 1 taken, 2 not allowed (not a bonus feat of the class, already had,
    /// prerequisites unmet, not allowed by the rules in force), -1 nothing owed.
    /// </summary>
    public static int PickBonusFeat(World w, Creature c, int cls, int feat)
    {
        if (OwedBonusFeats(w, c, cls) <= 0) return -1;
        int level = Rules.CreatureRules.ClassLevel(c, cls);
        if (!ProgressionRules.FeatExists(w, feat) || !ProgressionRules.IsBonusFeat(w, cls, feat, level) || !ProgressionRules.RulesAllow(w, feat) || !Rules.ForkSystems.Offers(w, "feat", feat)) return 2;
        if (ForkPickGroups.Reserved(ForkPickGroups.For(w, c, cls, level)).Contains(feat)) return 2;
        if (c.Feats.Contains(feat) && w.Resources.TwoDA("feat").GetInt(feat, "GAINMULTIPLE") != 1) return 2;
        if (ProgressionRules.FeatPrerequisiteErrors(w, c, feat, c.Feats.Where(f => f != feat).ToList(), c).Count > 0) return 2;
        Give(c, feat);
        AddOwed(c, cls, BonusFeat, -1);
        w.MarkChanged(c);
        return 1;
    }

    /// <summary>A script settled one owed pick of an Effect (a new favoured enemy): 1 done, -1 nothing owed.</summary>
    public static int Paid(World w, Creature c, int cls, string effect)
    {
        if (OwedPicks(c, cls, effect) <= 0) return -1;
        AddOwed(c, cls, effect, -1);
        w.MarkChanged(c);
        return 1;
    }

    static void Give(Creature c, int feat)
    {
        if (!c.Feats.Contains(feat)) c.Feats.Add(feat);
        GreatAbilities.Gain(c, new[] { feat });
        var list = c.Template.GetList(GrantedList);
        if (!c.Template.Has(GrantedList)) c.Template.SetList(GrantedList, list);
        list.Add(new GffStruct().SetWord("Feat", feat));
    }

    /// <summary>The feats given outside a level (legal without a level that gave them).</summary>
    public static HashSet<int> GivenOutsideLevels(Creature c) =>
        c.Template.GetList(GrantedList).Select(f => (int)f.GetInt("Feat")).ToHashSet();
}
