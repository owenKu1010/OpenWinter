using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;

namespace OpenWinter.Game.Rules;

/// <summary>A form a character may be offered: a creature blueprint, its name, and whether the character learned it itself.</summary>
public sealed record ShiftForm(string ResRef, string Name, bool Learned);

/// <summary>
/// Request 658: which forms a character may take by each profile. The forms are fork_shiftform.2da's (ResRef, Name, Profiles)
/// and the ones the character learned from a creature it saw. fork_shiftlimit.2da (Profile, Class, MinLevel, RaceType,
/// MinSize, MaxSize) opens racial types and sizes by level; fork_shiftprofile's Classes, HdCap, HdMax, SizeStep and SameType
/// bound them, and its UseFeats, AltFeats, ExtraFeat/ExtraUses, FreeLevel, Uses, Action, MoveFeat, SwiftFeat and Duration
/// say what a change costs and how long it lasts. A PRC8 character's stored forms are moved into the list the first time it
/// is read.
/// </summary>
public static class ForkShiftForms
{
    public const string Catalogue = "fork_shiftform", Limits = "fork_shiftlimit", LearnedLocal = "OW_SHIFT_LEARNED", MovedLocal = "OW_SHIFT_MOVED";
    public const int BlackListFeat = 2918, ChangelingShape = 4561;
    static readonly int[] Humanoid = { 0, 1, 2, 3, 4, 5, 6, 12, 13, 14 };
    /// <summary>PRC8's list numbers (prc_inc_shifting SHIFTER_TYPE_*) and the profile each goes to.</summary>
    static readonly (int List, string Profile)[] PrcLists = { (1, "shifter"), (5, "changeshape"), (6, "alterself"), (7, "disguise"), (8, "wild") };

    static string Cell(TwoDA t, int row, string column) => t.Get(row, column) is var s && s != "****" ? s.Trim() : "";
    static IEnumerable<string> Parts(string cell) => cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    static List<int> Numbers(string cell) => Parts(cell).Select(x => int.TryParse(x, out int v) ? v : -1).Where(v => v >= 0).ToList();
    static string Setting(World w, ShiftProfile p, string column) => Cell(w.Resources.TwoDA(ForkShift.Table), p.Row, column);
    static int Number(World w, ShiftProfile p, string column, int fallback = 0) => int.TryParse(Setting(w, p, column), out int v) ? v : fallback;

    static int LevelsIn(Creature c, List<int> classes) =>
        classes.Count == 0 ? c.TotalLevel : c.Classes.Where(k => classes.Contains(k.Class)).Sum(k => k.Level);

    /// <summary>The level the profile counts: the levels in its Classes, or the character's Hit Dice.</summary>
    public static int Level(World w, Creature c, ShiftProfile p) =>
        p.Label.Equals(c.Locals.Strings.GetValueOrDefault(Requests.ForkShiftRequests.GrantLocal), StringComparison.OrdinalIgnoreCase)
            ? c.Locals.Ints.GetValueOrDefault(Requests.ForkShiftRequests.GrantLevelLocal, c.TotalLevel)
            : LevelsIn(c, Numbers(Setting(w, p, "Classes")));

    /// <summary>The profile whose Spells, QuickSpells or BackSpells name the spell, or null.</summary>
    public static string? BySpell(World w, int spell, Creature? c = null) => SpellRole(w, spell, c)?.Profile;

    /// <summary>What the spell does: its profile, whether it changes back, the quick slot it uses (-1: it opens the list).</summary>
    /// <remarks>Several profiles may name one spell (each race its own); the one <paramref name="c"/> owns is taken.</remarks>
    public static (string Profile, bool Back, int Slot)? SpellRole(World w, int spell, Creature? c = null)
    {
        if (spell < 0) return null;
        var t = w.Resources.TwoDA(ForkShift.Table);
        (string, bool, int)? first = null;
        for (int r = 0; r < t.RowCount; r++)
        {
            string label = Cell(t, r, "Label").ToLowerInvariant();
            (string, bool, int) role;
            if (Numbers(Cell(t, r, "BackSpells")).Contains(spell)) role = (label, true, -1);
            else if (Numbers(Cell(t, r, "QuickSpells")).IndexOf(spell) is >= 0 and var slot) role = (label, false, slot);
            else if (Numbers(Cell(t, r, "Spells")).Contains(spell)) role = (label, false, -1);
            else continue;
            if (c == null || Owns(w, c, r)) return role;
            first ??= role;
        }
        return first;
    }

    /// <summary>A profile's family: "changeshape_feyri" is a "changeshape" and shares its forms.</summary>
    public static string Family(string profile) => profile.ToLowerInvariant().Split('_')[0];

    /// <summary>Whether the creature has one of the profile's Needs feats (without Needs, of its UseFeats).</summary>
    public static bool Owns(World w, Creature c, int row)
    {
        var t = w.Resources.TwoDA(ForkShift.Table);
        string needs = Cell(t, row, "Needs");
        return Numbers(needs.Length > 0 ? needs : Cell(t, row, "UseFeats")).Any(f => CreatureRules.HasFeat(w, c, f, ignoreUses: true));
    }

    // ------------------------------------------------------------------ the list

    static List<(string Profile, string ResRef, string Name)> Learned(Creature c) =>
        (c.Locals.Strings.GetValueOrDefault(LearnedLocal) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('\t')).Where(x => x.Length == 3).Select(x => (x[0], x[1], x[2])).ToList();

    static void Keep(Creature c, List<(string Profile, string ResRef, string Name)> list)
    {
        if (list.Count == 0) c.Locals.Strings.Remove(LearnedLocal);
        else c.Locals.Strings[LearnedLocal] = string.Join('\n', list.Select(x => x.Profile + "\t" + x.ResRef + "\t" + x.Name));
        c.Locals.Touch(LearnedLocal);
    }

    public static bool Add(Creature c, string profile, string resref, string name)
    {
        var list = Learned(c);
        profile = Family(profile);
        resref = resref.ToLowerInvariant();
        if (resref.Length == 0 || list.Any(x => x.Profile == profile && x.ResRef == resref)) return false;
        list.Add((profile, resref, name.Replace('\t', ' ').Replace('\n', ' ')));
        Keep(c, list);
        return true;
    }

    public static bool Forget(World w, Creature c, string profile, string resref)
    {
        Move(w, c);
        var list = Learned(c);
        if (list.RemoveAll(x => x.Profile == Family(profile) && x.ResRef.Equals(resref, StringComparison.OrdinalIgnoreCase)) == 0) return false;
        Keep(c, list);
        return true;
    }

    /// <summary>Remembers a creature the character looks at. Null when done, else why not.</summary>
    public static string? Learn(World w, Creature c, Creature target, string profile)
    {
        if (ForkShift.Profile(w, profile) is not { } p) return "没有这种变身。";
        if (target.IsPC || target.Player != null) return "不能记下玩家角色。";
        if (ForkShift.Blueprint(w, target.ResRef) is not { } utc) return "这个生物没有可记下的形态。";
        if (target.Feats.Contains(BlackListFeat) || Templated(w, target.ResRef, utc) || ForkTemplates.Of(target).Count > 0) return "这个生物的形态无法模仿。";
        return Add(c, p.Label, target.ResRef, target.Name.Resolve(w.Resources.Talk)) ? null : "已经记下过了。";
    }

    /// <summary>The forms offered by a profile: the catalogue's, then the learned ones not in it.</summary>
    public static List<ShiftForm> Forms(World w, Creature c, string profile)
    {
        Move(w, c);
        var forms = new List<ShiftForm>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var mine = Learned(c).Where(x => x.Profile == Family(profile)).ToList();
        var t = w.Resources.TwoDA(Catalogue);
        for (int r = 0; r < t.RowCount; r++)
        {
            string resref = Cell(t, r, "ResRef").ToLowerInvariant();
            if (resref.Length == 0 || !Parts(Cell(t, r, "Profiles")).Any(x => x.Equals(profile, StringComparison.OrdinalIgnoreCase) || x.Equals(Family(profile), StringComparison.OrdinalIgnoreCase)) || !seen.Add(resref)) continue;
            string name = Cell(t, r, "Name");
            if (int.TryParse(name, out int strref)) name = Progression.ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref)));
            forms.Add(new ShiftForm(resref, name.Replace('_', ' '), mine.Any(x => x.ResRef == resref)));
        }
        foreach (var x in mine)
            if (seen.Add(x.ResRef)) forms.Add(new ShiftForm(x.ResRef, x.Name, true));
        return forms;
    }

    /// <summary>Moves PRC8's stored forms (persistent arrays PRC_ShiftingResRefs_N and PRC_ShiftingNames_N) into the list, once.</summary>
    public static void Move(World w, Creature c)
    {
        if (c.Locals.Ints.ContainsKey(MovedLocal) || !ForkShift.On(w)) return;
        c.Locals.Ints[MovedLocal] = 1;
        c.Locals.Touch(MovedLocal);
        bool inDb = c.IsPC && c.Master == GameObject.InvalidId;
        var db = inDb ? w.System<PersistenceSystem>().ObjectDb(c) : null;
        string? Read(int type, string name)
        {
            if (!inDb)
                return type == 1 ? c.Locals.Ints.TryGetValue(name, out int v) ? v.ToString() : null : c.Locals.Strings.GetValueOrDefault(name);
            if (db == null) return null;
            using var q = db.Prepare("SELECT value FROM sqlocalsplayer_table WHERE type = @type AND varname = @name;", out _);
            if (q == null) return null;
            q.BindText(q.ParameterIndex("@type"), type.ToString());
            q.BindText(q.ParameterIndex("@name"), name);
            return q.Step() == 100 /* SQLITE_ROW */ ? q.Text(0) : null;
        }
        foreach (var (list, to) in PrcLists)
        {
            // PRC8 kept a changeling's forms in the list of Disguise Self.
            string profile = list == 7 && c.Feats.Contains(ChangelingShape) ? "changeshape" : to;
            // The array's int is its size plus one.
            if (!int.TryParse(Read(1, "PRC_ShiftingResRefs_" + list), out int size)) continue;
            for (int i = 0; i < Math.Min(size - 1, 500); i++)
                if (Read(4, $"PRC_ShiftingResRefs_{list}_{i}") is { Length: > 0 } resref)
                    Add(c, profile, resref, Read(4, $"PRC_ShiftingNames_{list}_{i}") ?? resref);
        }
    }

    // ------------------------------------------------------------------ who may take what

    static bool Templated(World w, string resref, GffStruct utc)
    {
        foreach (var v in utc.GetList("VarTable"))
            if (v.GetString("Name") == ForkTemplates.ListLocal && v.GetString("Value").Length > 0) return true;
        var t = w.Resources.TwoDA(ForkMonster.Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "ResRef").Trim().Equals(resref, StringComparison.OrdinalIgnoreCase)) return Cell(t, r, "Templates").Length > 0;
        return false;
    }

    /// <summary>Why the creature may not take that blueprint's form by this profile (player text), or null when it may.</summary>
    public static string? Why(World w, Creature c, string resref, string profile)
    {
        if (ForkShift.Profile(w, profile) is not { } p) return "没有这种变身。";
        if (ForkShift.Blueprint(w, resref) is not { } utc) return "找不到这个形态。";
        if (utc.GetList("FeatList").Any(f => f.GetInt("Feat") == BlackListFeat) || Templated(w, resref, utc)) return "这个生物的形态无法模仿。";
        int appearance = (int)utc.GetInt("Appearance_Type");
        var looks = w.Resources.TwoDA("appearance");
        if (looks.ColumnIndex("ForkIncorporeal") >= 0 && looks.GetInt(appearance, "ForkIncorporeal", 0) != 0) return "不能变成虚体生物。";
        int race = (int)utc.GetInt("Race"), size = CreatureRules.AppearanceSize(w, appearance);
        int own = c.PolymorphForm?.OldRace ?? c.Race, ownSize = c.PolymorphForm?.OldSize ?? c.Size;
        int hd = utc.GetList("ClassList").Sum(k => (int)k.GetInt("ClassLevel"));
        int level = Level(w, c, p);
        string cap = Setting(w, p, "HdCap").ToLowerInvariant();
        int most = cap == "class" ? level : cap == "character" ? c.TotalLevel : int.TryParse(cap, out int n) ? n : int.MaxValue;
        if (Number(w, p, "HdMax") is > 0 and var top) most = Math.Min(most, top);
        if (hd > most) return $"生命骰太高（{hd}，上限 {most}）。";
        if (Setting(w, p, "SizeStep") is { Length: > 0 } step && int.TryParse(step, out int steps) && Math.Abs(size - ownSize) > steps) return "体型相差太大。";
        if (Number(w, p, "SameType") == 1 && race != own && !(Humanoid.Contains(race) && Humanoid.Contains(own))) return "生物类别不同。";
        return Limit(w, c, p, race, size, level);
    }

    static string? Limit(World w, Creature c, ShiftProfile p, int race, int size, int profileLevel)
    {
        var t = w.Resources.TwoDA(Limits);
        bool anyTypes = false, anySizes = false, type = false, sizeOpen = false;
        int typeAt = int.MaxValue;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!Cell(t, r, "Profile").Equals(p.Label, StringComparison.OrdinalIgnoreCase)) continue;
            var races = Numbers(Cell(t, r, "RaceType"));
            bool sized = Cell(t, r, "MinSize").Length > 0 || Cell(t, r, "MaxSize").Length > 0;
            int min = t.GetInt(r, "MinSize", 0), max = t.GetInt(r, "MaxSize", 99), need = t.GetInt(r, "MinLevel", 0);
            var classes = Numbers(Cell(t, r, "Class"));
            int have = classes.Count > 0 ? LevelsIn(c, classes) : profileLevel;
            anyTypes |= races.Count > 0;
            anySizes |= sized;
            if (races.Count > 0 && races.Contains(race))
            {
                typeAt = Math.Min(typeAt, need);
                if (have >= need) { type = true; if (sized && size >= min && size <= max) sizeOpen = true; }
            }
            else if (races.Count == 0 && sized && have >= need && size >= min && size <= max) sizeOpen = true;
        }
        if (anyTypes && !type) return typeAt == int.MaxValue ? "不能变成这类生物。" : $"要到 {typeAt} 级才能变成这类生物。";
        if (anySizes && !sizeOpen) return "这个体型还不能变。";
        return null;
    }

    // ------------------------------------------------------------------ what it costs

    /// <summary>Uses left and the day's most; both -1 when the change costs nothing.</summary>
    public static (int Left, int Most) Uses(World w, Creature c, ShiftProfile p)
    {
        if (Setting(w, p, "Uses") == "0") return (-1, -1);
        if (p.Label.Equals(c.Locals.Strings.GetValueOrDefault(Requests.ForkShiftRequests.GrantLocal), StringComparison.OrdinalIgnoreCase)
            && Setting(w, p, "UseFeats").Length == 0) return (-1, -1);
        if (Number(w, p, "FreeLevel") is > 0 and var free && Level(w, c, p) >= free) return (-1, -1);
        var feats = Numbers(Setting(w, p, "UseFeats"));
        if (feats.Count == 0) return (-1, -1);
        int left = 0, most = 0;
        foreach (var feat in Paying(w, c, feats.Concat(Numbers(Setting(w, p, "AltFeats")))))
        {
            int max = CreatureRules.MaxFeatUses(w, c, feat);
            if (max < 0) return (-1, -1);
            most += max;
            left += CreatureRules.RemainingFeatUses(w, c, feat);
        }
        return (left, most);
    }

    /// <summary>Of those feats, the ones the creature has, each counter once.</summary>
    static IEnumerable<int> Paying(World w, Creature c, IEnumerable<int> feats)
    {
        var seen = new HashSet<int>();
        foreach (var feat in feats)
        {
            int rank = CreatureRules.HighestOwnedFeat(w, c, feat);
            if (rank >= 0 && seen.Add(rank)) yield return feat;
        }
    }

    static bool Spend(World w, Creature c, ShiftProfile p)
    {
        var (left, _) = Uses(w, c, p);
        if (left < 0) return true;
        foreach (var feat in Paying(w, c, Numbers(Setting(w, p, "UseFeats")).Concat(Numbers(Setting(w, p, "AltFeats")))))
        {
            if (CreatureRules.RemainingFeatUses(w, c, feat) <= 0) continue;
            CreatureRules.AdjustFeatUses(w, c, feat, -1);
            return true;
        }
        return false;
    }

    /// <summary>Extra Wild Shape and the like: what the profiles' ExtraFeat feats add to a feat of their UseFeats.</summary>
    public static int ExtraUses(World w, Creature c, int feat)
    {
        var t = w.Resources.TwoDA(ForkShift.Table);
        if (t.RowCount == 0 || t.ColumnIndex("ExtraFeat") < 0 || !ForkShift.On(w)) return 0;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!Numbers(Cell(t, r, "UseFeats")).Contains(feat)) continue;
            return Numbers(Cell(t, r, "ExtraFeat")).Count(f => c.Feats.Contains(f)) * Math.Max(0, t.GetInt(r, "ExtraUses", 0));
        }
        return 0;
    }

    /// <summary>"standard", "move", "swift" or "free": the action a change by this profile takes the creature.</summary>
    public static string Action(World w, Creature c, ShiftProfile p)
    {
        bool Has(string column) => Numbers(Setting(w, p, column)).Any(f => CreatureRules.HasFeat(w, c, f, ignoreUses: true));
        if (Has("SwiftFeat")) return "swift";
        if (Has("MoveFeat")) return "move";
        return Setting(w, p, "Action").ToLowerInvariant() is { Length: > 0 } action ? action : "standard";
    }

    /// <summary>How long a change lasts, in seconds (0: until changed back): Duration hour, tenmin, minute or round, a level; day: 24 hours.</summary>
    public static float Seconds(World w, Creature c, ShiftProfile p)
    {
        float unit = Setting(w, p, "Duration").ToLowerInvariant() switch
        {
            "hour" => w.Clock.HourMs / 1000f,
            "tenmin" => 600f,
            "minute" => 60f,
            "round" => 6f,
            _ => 0f,
        };
        // "day": 24 hours whatever the level.
        if (Setting(w, p, "Duration").Equals("day", StringComparison.OrdinalIgnoreCase)) return 24 * w.Clock.HourMs / 1000f;
        return unit * Math.Max(1, Level(w, c, p));
    }

    /// <summary>
    /// The character's own change: checks the form, pays a use and takes the shape. Null when done, else why not (player text).
    /// </summary>
    public static string? Take(World w, Creature c, string resref, string profile, bool keepGear = false)
    {
        if (!ForkShift.On(w)) return "本模组没有启用新版变形。";
        if (ForkShift.Profile(w, profile) is not { } p) return "没有这种变身。";
        if (c.IsDead) return "现在无法变形。";
        if (Why(w, c, resref, profile) is { } why) return why;
        if (Uses(w, c, p).Left == 0) return "今天的变身次数用完了。";
        if (ForkShift.To(w, c, resref, p.Label, Seconds(w, c, p), keepGear) != ForkShift.Done) return "现在无法变形。";
        Spend(w, c, p);
        return null;
    }
}
