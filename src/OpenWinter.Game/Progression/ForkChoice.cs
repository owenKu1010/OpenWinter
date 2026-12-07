using System.Runtime.CompilerServices;
using System.Text.Json;
using OpenWinter.Game.Nwnx;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Progression;

/// <summary>
/// Requests 654, 667, 670: the "choose one" picks a class or feat asks for (PRC asks them in its own conversations), natively and by data. fork_choice.2da: Label (the key it is stored under), Name (the title: text or a TLK number),
/// Trigger (';' between, any one: feat:&lt;row&gt;, class:&lt;row&gt;:&lt;level&gt;, local:&lt;creature int&gt;, level:&lt;feat&gt;:&lt;levels '|' between, "even" for every even one&gt; = one pick for each of those character levels reached with the feat, from the level
/// it was taken; with ":all" after the levels the ones reached before the feat count too), each:&lt;class&gt; = one pick for each level of the class),
/// Options (feats:&lt;rows&gt;, skills:*|rows, abilities:*|0-5, weapons:*|proficient|baseitems rows, deityweapons:&lt;what weapons: takes when the deity names none&gt;, domains:*|rows, spelllevel:&lt;level&gt;[:&lt;spells.2da columns '|' between&gt;] = any spell of that level (request 685), powers:&lt;level&gt;[:&lt;classes&gt;] = the powers of that level on the
/// manifesting classes' lists, spells:&lt;spells.2da column&gt;:&lt;cap 2da with Level (class level), Max (spell level), Top (how many of the Max level, blank: any)&gt;, anyfeat,
/// table:&lt;2da with Value or Feat, optionally Name, Desc, Icon and Not (feats '|' between: not offered to one who has any)&gt;),
/// Count (1, or class:&lt;class&gt;:&lt;levels '|' between&gt; = one more at each of those class levels), Result (';' between: feat = the picked feat, or the table row's Feat; featmap:&lt;baseitems column&gt;; either may end in @&lt;trigger&gt; to be given only once that holds; skill:&lt;n&gt; = +n in the picked skill;
/// power = the picked power is known (XPH Hidden Talent); local:&lt;name&gt; = creature ints name (first pick + 1) and name_&lt;value&gt; = 1),
/// Repick (1: the last pick may be changed; rest: made again after each rest), Script (run on the creature after a pick, with the strings OW_CHOICE_LABEL and OW_CHOICE_PICKED),
/// System (a ForkSystems code the row belongs to), Unless (';' between; effect:&lt;tag prefix&gt; or local:&lt;int&gt;: not asked of a creature that has it; token:&lt;name&gt;: not asked when PRC8's persistent int of that name is set,
/// token:&lt;name&gt;#: each of name1, name2… that is set is a pick already made),
/// Repeat (1: the same value may be picked at several levels), Optional (1: may be passed over), Prereq (1: only feats whose prerequisites are met),
/// Else (an Options source offered instead when a feat to be given is already had).
/// What was picked is the creature string OW_CHOICE_&lt;Label&gt; ("v,v", -1 for one passed over). A player is shown a window as soon as a choice of theirs is due (<see cref="Poll"/>).
/// </summary>
public static class ForkChoice
{
    public const string Table = "fork_choice", Picked = "OW_CHOICE_", Gave = "OW_CHOICE_GAVE_", SkillLocal = "OW_CHOICE_SKILL_", Done = "OW_CHOICE_DONE_", Owed = "OW_CHOICE_OWED_";
    /// <param name="Why">Empty for one that may be picked; else why it may not be (only with listAll).</param>
    /// <param name="Group">A spell's level (the window lists them under it); -1 for other things.</param>
    public sealed record Option(int Value, string Name, int[] Feats, string Desc = "", string Icon = "", string Why = "", int Group = -1);

    static string Cell(World w, int row, string column) => w.Resources.TwoDA(Table).Get(row, column).Trim() is var v && v != "****" ? v : "";

    static int RowOf(World w, string label)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (label.Length > 0 && Cell(w, r, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    static IEnumerable<string> Parts(string text) => text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    static bool Holds(World w, Creature c, string trigger)
    {
        var p = trigger.Split(':');
        if (p.Length < 2) return false;
        if (p[0].Equals("local", StringComparison.OrdinalIgnoreCase)) return c.Locals.Ints.GetValueOrDefault(p[1]) != 0;
        if (p[0].Equals("template", StringComparison.OrdinalIgnoreCase)) return ForkTemplates.Has(c, p[1]);   // request 685
        if (!int.TryParse(p[1], out int id)) return false;
        if (p[0].Equals("feat", StringComparison.OrdinalIgnoreCase)) return CreatureRules.OwnsFeat(w, c, id);
        return p[0].Equals("class", StringComparison.OrdinalIgnoreCase) && CreatureRules.ClassLevel(c, id) >= (p.Length > 2 && int.TryParse(p[2], out int level) ? Math.Max(1, level) : 1);
    }

    /// <summary>How many picks (each of Count values) the creature has come to: 0 when nothing triggers the row for it.</summary>
    public static int Slots(World w, Creature c, int row)
    {
        string system = Cell(w, row, "System");
        if (system.Length > 0 && !ForkSystems.On(w, system.ToUpperInvariant())) return 0;
        var unless = Parts(Cell(w, row, "Unless")).ToList();
        foreach (var u in unless)
        {
            if (u.StartsWith("effect:", StringComparison.OrdinalIgnoreCase) && c.Effects.Any(e => e.Tag.StartsWith(u[7..], StringComparison.OrdinalIgnoreCase))) return 0;
            if (u.StartsWith("local:", StringComparison.OrdinalIgnoreCase) && c.Locals.Ints.GetValueOrDefault(u[6..]) != 0) return 0;
        }
        int slots = 0;
        foreach (var t in Parts(Cell(w, row, "Trigger")))
        {
            var p = t.Split(':');
            if (p[0].Equals("each", StringComparison.OrdinalIgnoreCase)) slots = Math.Max(slots, p.Length > 1 && int.TryParse(p[1], out int cls) ? CreatureRules.ClassLevel(c, cls) : 0);
            else if (p[0].Equals("level", StringComparison.OrdinalIgnoreCase))
            {
                if (p.Length < 3 || !int.TryParse(p[1], out int feat) || !CreatureRules.OwnsFeat(w, c, feat)) continue;
                bool all = p.Length > 3 && p[3].Equals("all", StringComparison.OrdinalIgnoreCase);
                int from = all ? 1 : Math.Max(1, CreatureRules.FeatGrantLevel(w, c, feat)), total = c.TotalLevel;
                var levels = new HashSet<int>();
                foreach (var part in p[2].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (part.Equals("even", StringComparison.OrdinalIgnoreCase)) for (int l = 2; l <= total; l += 2) levels.Add(l);
                    else if (int.TryParse(part, out int l)) levels.Add(l);
                slots = Math.Max(slots, levels.Count(l => l >= from && l <= total));
            }
            else if (Holds(w, c, t)) slots = Math.Max(slots, 1);
        }
        // read only once something is due: PRC8's earlier answers live in the character's database
        foreach (var u in unless)
            if (slots > 0 && u.StartsWith("token:", StringComparison.OrdinalIgnoreCase)) slots = u.EndsWith('#') ? Math.Max(0, slots - OldPicks(w, c, u[6..^1].Trim())) : Kept(w, c, u[6..].Trim()) ? 0 : slots;
        return slots;
    }

    // PRC8's GetPersistantLocalInt: the player's own character keeps them in its database, others in locals (inc_persist_loca)
    static int OldPicks(World w, Creature c, string name)
    {
        var names = Enumerable.Range(1, 60).Select(i => name + i).ToList();
        var stored = PrcPsionics.Read(w, c, names);
        return names.Count(n => stored.GetValueOrDefault(n) != 0 || c.Locals.Ints.GetValueOrDefault(n) != 0);
    }

    static bool Kept(World w, Creature c, string name) => c.Locals.Ints.GetValueOrDefault(name) != 0 || PrcPsionics.Read(w, c, name) != 0;

    static List<int> Numbers(Creature c, string local) =>
        (c.Locals.Strings.GetValueOrDefault(local) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(v => int.TryParse(v, out int n) ? n : -1).ToList();

    static void Keep(Creature c, string local, IReadOnlyList<int> numbers)
    {
        if (numbers.Count == 0) c.Locals.Strings.Remove(local); else c.Locals.Strings[local] = string.Join(',', numbers);
        c.Locals.Touch(local);
    }

    public static List<int> Values(Creature c, string label) => Numbers(c, Picked + label).Where(n => n >= 0).ToList();

    static readonly string[] Abilities = ["力量", "敏捷", "体质", "智力", "感知", "魅力"];

    static IEnumerable<int> Gives(string result, string kind, World w, int value, int tableFeat)
    {
        if (result.Equals("feat", StringComparison.OrdinalIgnoreCase))
        {
            int feat = kind is "feats" or "anyfeat" ? value : tableFeat;
            if (feat >= 0) yield return feat;
        }
        else if (result.StartsWith("featmap:", StringComparison.OrdinalIgnoreCase) && kind is "weapons" or "deityweapons"
            && w.Resources.TwoDA("baseitems").GetInt(value, result[8..].Trim(), -1) is >= 0 and var mapped) yield return mapped;
    }

    static bool GivesFeats(string result) => result.Equals("feat", StringComparison.OrdinalIgnoreCase) || result.StartsWith("featmap:", StringComparison.OrdinalIgnoreCase);
    static (string What, string When) Split(string result) => result.IndexOf('@') is >= 0 and var at ? (result[..at].Trim(), result[(at + 1)..].Trim()) : (result, "");
    static string KindOf(string source) => source.IndexOf(':') is >= 0 and var at ? source[..at].Trim().ToLowerInvariant() : source.Trim().ToLowerInvariant();

    static bool Proficient(World w, Creature c, int baseItem)
    {
        var t = w.Resources.TwoDA("baseitems");
        var feats = Enumerable.Range(0, 5).Select(i => t.GetInt(baseItem, "ReqFeat" + i, -1)).Where(f => f >= 0).ToList();
        return feats.Count == 0 || feats.Any(f => CreatureRules.OwnsFeat(w, c, f));
    }

    /// <summary>
    /// What may be picked now from the row's Options (or, with <paramref name="instead"/>, its Else). Left out: what was picked before (unless Repeat), options whose immediate feats are all had already (unless the row has an Else),
    /// those a feat result finds no feat for, and with Prereq those whose prerequisites aren't met. With <paramref name="listAll"/> (the window) what was picked before, is had, or lacks a prerequisite is listed too,
    /// with Why saying so (not for anyfeat, where that would be most of the feat table).
    /// </summary>
    public static List<Option> Options(World w, Creature c, int row, IReadOnlyCollection<int>? ignore = null, bool instead = false, bool listAll = false)
    {
        string source = Cell(w, row, instead ? "Else" : "Options");
        string kind = KindOf(source), rest = source.IndexOf(':') is >= 0 and var at ? source[(at + 1)..].Trim() : "";
        var all = instead ? [] : Parts(Cell(w, row, "Result")).Select(r => Split(r)).ToList();
        var results = instead ? new List<string> { "feat" } : all.Where(r => r.When.Length == 0).Select(r => r.What).ToList();
        bool maps = results.Any(GivesFeats);
        bool power = results.Contains("power", StringComparer.OrdinalIgnoreCase);
        bool mayHave = !instead && Cell(w, row, "Else").Length > 0;
        bool prereq = instead || kind == "anyfeat" || w.Resources.TwoDA(Table).GetInt(row, "Prereq", 0) == 1;
        var before = !instead && w.Resources.TwoDA(Table).GetInt(row, "Repeat", 0) != 1 ? Values(c, Cell(w, row, "Label")).ToHashSet() : [];
        if (ignore != null) before.ExceptWith(ignore);
        bool Had(int f) => ignore?.Contains(f) != true && CreatureRules.OwnsFeat(w, c, f);
        var found = new List<Option>();
        string Resref(string table, int r, string column) => w.Resources.TwoDA(table).Get(r, column).Trim() is var v && v != "****" ? v.ToLowerInvariant() : "";
        void Add(int value, string name, int tableFeat = -1, string desc = "", string icon = "", int group = -1)
        {
            var feats = results.SelectMany(r => Gives(r, kind, w, value, tableFeat)).ToList();
            if (maps && feats.Count == 0) return;
            string why = "";
            if (before.Contains(value)) why = "Already chosen";
            else if (maps && !mayHave && feats.All(Had) || power && ignore?.Contains(value) != true && c.Classes.Any(k => k.KnownSpells.Any(l => l.Contains(value)))) why = "Already known";
            else if (prereq)
                why = feats.Where(f => !Had(f)).SelectMany(f => ProgressionRules.FeatPrerequisiteErrors(w, c, f, c.Feats.ToHashSet())).Select(e => e.Message).FirstOrDefault() ?? "";
            if (why.Length > 0 && (!listAll || kind == "anyfeat")) return;
            int shown = tableFeat >= 0 ? tableFeat : kind is "feats" or "anyfeat" ? value : -1;
            if (desc.Length == 0 && shown >= 0) desc = ProgressionRules.Tlk(w, "feat", shown, "DESCRIPTION");
            if (icon.Length == 0 && shown >= 0) icon = Resref("feat", shown, "ICON");
            found.Add(new Option(value, name.Length > 0 ? name : value.ToString(), feats.ToArray(), desc, icon, why, group));
        }
        IEnumerable<int> Numbered(string what) => Parts(what).Select(v => int.TryParse(v, out int n) ? n : -1).Where(n => n >= 0);
        IEnumerable<int> Rows(string table, string what) => what == "*" ? Enumerable.Range(0, w.Resources.TwoDA(table).RowCount) : Numbered(what);
        string Named(string table, int r, string column) => ProgressionRules.Tlk(w, table, r, column);
        void Weapons(string what)
        {
            bool proficient = what.Equals("proficient", StringComparison.OrdinalIgnoreCase);
            foreach (int b in Rows("baseitems", proficient ? "*" : what))
                if (w.Resources.TwoDA("baseitems").GetInt(b, "WeaponType", 0) > 0 && (!proficient || Proficient(w, c, b)) && Named("baseitems", b, "Name") is { Length: > 0 } weapon) Add(b, weapon, desc: Named("baseitems", b, "Description"), icon: Resref("baseitems", b, "DefaultIcon"));
        }
        switch (kind)
        {
            case "feats":
                foreach (int f in Numbered(rest)) Add(f, ProgressionRules.FeatName(w, f));
                break;
            case "anyfeat":
                var feat = w.Resources.TwoDA("feat");
                for (int f = 0; f < feat.RowCount; f++)
                    if (feat.GetInt(f, "ALLCLASSESCANUSE", 0) == 1 && !CreatureRules.OwnsFeat(w, c, f) && ProgressionRules.FeatName(w, f) is { Length: > 0 } general) Add(f, general);
                break;
            case "skills":
                foreach (int skillRow in Rows("skills", rest))
                    if (Named("skills", skillRow, "Name") is { Length: > 0 } skill) Add(skillRow, skill, desc: Named("skills", skillRow, "Description"), icon: Resref("skills", skillRow, "Icon"));
                break;
            case "abilities":
                foreach (int a in rest == "*" ? Enumerable.Range(0, 6) : Numbered(rest))
                    if (a < 6) Add(a, Abilities[a]);
                break;
            case "weapons":
                Weapons(rest);
                break;
            case "deityweapons":
                int god = ForkDeity.Find(w, c.Deity);
                var favoured = god < 0 ? [] : w.Resources.TwoDA(ForkDeity.Table).Get(god, "Weapon").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(v => int.TryParse(v, out _)).ToList();
                Weapons(favoured.Count > 0 ? string.Join(';', favoured) : rest.Length > 0 ? rest : "*");
                break;
            case "domains":
                foreach (int d in Rows("domains", rest))
                    if (Named("domains", d, "Name") is { Length: > 0 } domain) Add(d, domain, desc: Named("domains", d, "Description"), icon: Resref("domains", d, "Icon"));
                break;
            case "powers":
                var spec = rest.Split(':');
                if (!int.TryParse(spec[0], out int level)) break;
                var books = w.Resources.TwoDA("fork_psionics");
                var classes = spec.Length > 1 ? Numbered(spec[1]).ToList() : Enumerable.Range(0, books.RowCount).Select(r => books.GetInt(r, "Class", -1)).ToList();
                var seen = new HashSet<int>();
                foreach (int cls in classes)
                    foreach (var p in ForkPsionics.PowerList(w, cls).Where(p => p.Level == level))
                        if (seen.Add(p.Spell)) Add(p.Spell, Named("spells", p.Spell, "Name"), desc: Named("spells", p.Spell, "SpellDesc"), icon: Resref("spells", p.Spell, "IconResRef"));
                break;
            case "spells":
                var (column, cap, _) = SpellCap(w, c, row, rest);
                if (cap < 0) break;
                var spells = w.Resources.TwoDA("spells");
                for (int spell = 0; spell < spells.RowCount; spell++)
                {
                    if (spells.Get(spell, "UserType") != "1" || spells.GetInt(spell, "Master", -1) >= 0) continue;
                    int of = ForkSpellLevels.ColumnLevel(w, spell, column);
                    if (of < 0 || of > cap || SpellTable.ComponentXp(w, spell) > 0) continue;   // Dungeonscape: not one that costs XP
                    var subs = Enumerable.Range(1, 8).Select(i => spells.GetInt(spell, "SubRadSpell" + i, -1)).Where(s => s >= 0).ToList();
                    foreach (int s in subs.Count > 0 ? subs : [spell])
                        if (SpellTable.ImpactScript(w, s).Length > 0 && Named("spells", s, "Name") is { Length: > 0 } called)
                            Add(s, called, desc: Named("spells", s, "SpellDesc"), icon: Resref("spells", s, "IconResRef"), group: of);
                }
                found.Sort((a, b) => a.Group != b.Group ? a.Group.CompareTo(b.Group) : string.CompareOrdinal(a.Name, b.Name));
                break;
            case "spelllevel":   // request 685: any spell of that level on one of the lists (spells.2da columns, '|' between)
                var asked = rest.Split(':', StringSplitOptions.TrimEntries);
                if (!int.TryParse(asked[0], out int wanted)) break;
                var lists = (asked.Length > 1 ? asked[1] : "Wiz_Sorc|Cleric|Druid|Bard|Paladin|Ranger").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var every = w.Resources.TwoDA("spells");
                for (int spell = 0; spell < every.RowCount; spell++)
                {
                    if (every.Get(spell, "UserType") != "1" || every.GetInt(spell, "Master", -1) >= 0) continue;
                    if (!lists.Any(l => ForkSpellLevels.ColumnLevel(w, spell, l) == wanted)) continue;
                    var parts = Enumerable.Range(1, 8).Select(i => every.GetInt(spell, "SubRadSpell" + i, -1)).Where(s => s >= 0).ToList();
                    foreach (int s in parts.Count > 0 ? parts : [spell])
                        if (SpellTable.ImpactScript(w, s).Length > 0 && Named("spells", s, "Name") is { Length: > 0 } called)
                            Add(s, called, desc: Named("spells", s, "SpellDesc"), icon: Resref("spells", s, "IconResRef"), group: wanted);
                }
                found.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
                break;
            case "table":
                var t = w.Resources.TwoDA(rest);
                for (int r = 0; r < t.RowCount; r++)
                {
                    int tableFeat = t.GetInt(r, "Feat", -1), value = t.GetInt(r, "Value", tableFeat);
                    if (value < 0) continue;
                    if (t.Get(r, "Not").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(n => int.TryParse(n, out int barred) && CreatureRules.OwnsFeat(w, c, barred))) continue;
                    // optional Name, Desc (text or a TLK number) and Icon columns
                    string Text(string column) => t.Get(r, column).Trim() is var v && v != "****" ? uint.TryParse(v, out uint strref) ? w.Resources.TlkString(strref) : v : "";
                    string name = Text("Name");
                    if (name.Length == 0) name = tableFeat >= 0 ? ProgressionRules.FeatName(w, tableFeat) : "";
                    Add(value, name, tableFeat, Text("Desc"), Resref(rest, r, "Icon"));
                }
                break;
        }
        return found;
    }

    // the class a Count of class:… (else the Trigger) names
    static int RowClass(World w, int row)
    {
        foreach (var t in Parts(Cell(w, row, "Count")).Concat(Parts(Cell(w, row, "Trigger"))))
        {
            var p = t.Split(':');
            if (p.Length > 1 && (p[0].Equals("class", StringComparison.OrdinalIgnoreCase) || p[0].Equals("each", StringComparison.OrdinalIgnoreCase)) && int.TryParse(p[1], out int cls)) return cls;
        }
        return -1;
    }

    // spells:<column>:<cap 2da>: the column, the highest level now (-1: none), and how many of that level may be picked (0: any)
    static (string Column, int Max, int Top) SpellCap(World w, Creature c, int row, string rest)
    {
        var spec = rest.Split(':', StringSplitOptions.TrimEntries);
        if (spec.Length < 2) return ("", -1, 0);
        var t = w.Resources.TwoDA(spec[1]);
        int cls = RowClass(w, row), level = cls >= 0 ? CreatureRules.ClassLevel(c, cls) : c.TotalLevel, best = -1;
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Level", int.MaxValue) <= level && (best < 0 || t.GetInt(r, "Level", 0) > t.GetInt(best, "Level", 0))) best = r;
        return best < 0 ? (spec[0], -1, 0) : (spec[0], t.GetInt(best, "Max", -1), t.GetInt(best, "Top", 0));
    }

    static (int Group, int Max) TopLimit(World w, Creature c, int row)
    {
        string source = Cell(w, row, "Options");
        if (KindOf(source) != "spells") return (-1, 0);
        var (_, cap, top) = SpellCap(w, c, row, source[(source.IndexOf(':') + 1)..]);
        return top > 0 ? (cap, top) : (-1, 0);
    }

    static int Count(World w, Creature c, int row)
    {
        var p = Cell(w, row, "Count").Split(':', StringSplitOptions.TrimEntries);
        if (p.Length < 3) return Math.Max(1, w.Resources.TwoDA(Table).GetInt(row, "Count", 1));
        int level = int.TryParse(p[1], out int cls) ? CreatureRules.ClassLevel(c, cls) : 0;
        return Math.Max(1, p[2].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Count(v => int.TryParse(v, out int at) && at <= level));
    }
    static string Repick(World w, int row) => Cell(w, row, "Repick").ToLowerInvariant();
    static int Made(World w, Creature c, int row, string label) => (Numbers(c, Picked + label).Count + Count(w, c, row) - 1) / Count(w, c, row);
    static int OwedBy(Creature c, string label) => c.Locals.Ints.GetValueOrDefault(Owed + label);

    /// <summary>The rows with a pick still to be made: a level of it reached, or a feat owed in place of one already had.</summary>
    public static List<int> Pending(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        var due = new List<int>();
        for (int r = 0; r < t.RowCount; r++)
            if (Cell(w, r, "Label") is { Length: > 0 } label && (OwedBy(c, label) > 0 || Slots(w, c, r) > Made(w, c, r, label))) due.Add(r);
        return due;
    }

    /// <summary>Makes a pick (or changes the last one where the row allows). False, with nothing changed, when none is due or the values aren't right.</summary>
    public static bool Pick(World w, Creature c, string label, IReadOnlyList<int> values)
    {
        int row = RowOf(w, label);
        if (row < 0) return false;
        label = Cell(w, row, "Label");
        int slots = Slots(w, c, row), made = Made(w, c, row, label), count = Count(w, c, row);
        if (slots <= made && OwedBy(c, label) > 0) return PickInstead(w, c, row, label, values);
        var before = Numbers(c, Picked + label);
        bool again = slots <= made;
        if (again && (slots == 0 || made == 0 || Repick(w, row) != "1")) return false;
        var kept = again ? before.Take((made - 1) * count).ToList() : before.ToList();
        var last = before.Skip(kept.Count).Where(v => v >= 0).ToList();
        if (again) Undo(w, c, row, label, last, kept);
        var options = Options(w, c, row);
        bool optional = w.Resources.TwoDA(Table).GetInt(row, "Optional", 0) == 1;
        bool right = values.Count == 0 ? optional
            : values.Count == Math.Min(count, options.Count) && values.Distinct().Count() == values.Count && values.All(v => options.Any(o => o.Value == v));
        if (right && TopLimit(w, c, row) is { Max: > 0 } limit) right = values.Count(v => options.Any(o => o.Value == v && o.Group == limit.Group)) <= limit.Max;
        if (!right)
        {
            if (again) Apply(w, c, row, label, last, Options(w, c, row), kept);
            return false;
        }
        Apply(w, c, row, label, values, options, kept);
        if (Cell(w, row, "Script") is { Length: > 0 } script)
        {
            c.Locals.Strings["OW_CHOICE_LABEL"] = label;
            c.Locals.Strings["OW_CHOICE_PICKED"] = string.Join(',', values);
            w.Scripts?.Run(script, c.Id);
        }
        return true;
    }

    // a feat in place of one that was had already
    static bool PickInstead(World w, Creature c, int row, string label, IReadOnlyList<int> values)
    {
        var options = Options(w, c, row, instead: true);
        if (values.Count != 1 || options.FirstOrDefault(o => o.Value == values[0]) is not { } chosen) return false;
        Give(c, label, chosen.Feats);
        Add(c, Owed + label, -1);
        return true;
    }

    static void Give(Creature c, string label, IEnumerable<int> feats)
    {
        var gave = Numbers(c, Gave + label);
        foreach (int feat in feats)
            if (!c.Feats.Contains(feat)) { c.Feats.Add(feat); gave.Add(feat); }
        Keep(c, Gave + label, gave);
    }

    /// <summary>Gives the results held until a trigger (Result …@class:9:3) once it holds; one already had is owed another when the row has an Else.</summary>
    public static void Sync(World w, Creature c, int row)
    {
        string label = Cell(w, row, "Label"), kind = KindOf(Cell(w, row, "Options"));
        var later = Parts(Cell(w, row, "Result")).Select(r => Split(r)).Where(r => r.When.Length > 0 && GivesFeats(r.What)).ToList();
        if (later.Count == 0) return;
        var done = Numbers(c, Done + label);
        bool changed = false;
        foreach (int value in Values(c, label))
            foreach (var (what, when) in later.Where(r => Holds(w, c, r.When)))
                foreach (int feat in Gives(what, kind, w, value, TableFeat(w, row, value)))
                {
                    if (done.Contains(feat)) continue;
                    done.Add(feat);
                    changed = true;
                    if (!c.Feats.Contains(feat)) Give(c, label, [feat]);
                    else if (Cell(w, row, "Else").Length > 0) Add(c, Owed + label, 1);
                }
        if (changed) Keep(c, Done + label, done);
    }

    static int TableFeat(World w, int row, int value)
    {
        string source = Cell(w, row, "Options");
        if (KindOf(source) != "table") return -1;
        var t = w.Resources.TwoDA(source[(source.IndexOf(':') + 1)..].Trim());
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Value", t.GetInt(r, "Feat", -1)) == value) return t.GetInt(r, "Feat", -1);
        return -1;
    }

    /// <summary>A completed rest: the choices made anew each rest (Repick rest) are undone, so they are asked again.</summary>
    public static void Rested(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (Repick(w, r) == "rest" && Cell(w, r, "Label") is { Length: > 0 } label && Numbers(c, Picked + label).Count > 0)
            {
                Undo(w, c, r, label, Values(c, label), []);
                Told.Remove(c);
            }
    }

    static void Add(Creature c, string local, int amount)
    {
        int now = c.Locals.Ints.GetValueOrDefault(local) + amount;
        if (now == 0) c.Locals.Ints.Remove(local); else c.Locals.Ints[local] = now;
        c.Locals.Touch(local);
    }

    static void Apply(World w, Creature c, int row, string label, IReadOnlyList<int> values, List<Option> options, List<int> kept)
    {
        foreach (var result in Parts(Cell(w, row, "Result")))
        {
            if (result.StartsWith("skill:", StringComparison.OrdinalIgnoreCase) && int.TryParse(result[6..], out int bonus))
                foreach (int v in values) Add(c, SkillLocal + v, bonus);
            else if (result.StartsWith("local:", StringComparison.OrdinalIgnoreCase) && values.Count > 0)
            {
                string name = result[6..].Trim();
                c.Locals.Ints[name] = values[0] + 1;
                c.Locals.Touch(name);
                foreach (int v in values) { c.Locals.Ints[name + "_" + v] = 1; c.Locals.Touch(name + "_" + v); }
            }
            else if (result.Equals("power", StringComparison.OrdinalIgnoreCase))
                foreach (int v in values) ForkPsionics.AddTalent(c, v, PowerLevelOf(w, row));
        }
        foreach (var option in options.Where(o => values.Contains(o.Value)))
            foreach (int feat in option.Feats)
                if (!c.Feats.Contains(feat)) Give(c, label, [feat]);
                else if (Cell(w, row, "Else").Length > 0 && !Numbers(c, Gave + label).Contains(feat)) Add(c, Owed + label, 1);
        var all = kept.ToList();
        all.AddRange(values);
        for (int i = values.Count; i < Count(w, c, row); i++) all.Add(-1);   // passed over, or fewer to be had
        Keep(c, Picked + label, all);
        Sync(w, c, row);
    }

    static int PowerLevelOf(World w, int row)
    {
        var p = Cell(w, row, "Options").Split(':');
        return p.Length > 1 && int.TryParse(p[1], out int level) ? Math.Max(1, level) : 1;
    }

    // takes back what the picks in values gave; kept is what stays picked
    static void Undo(World w, Creature c, int row, string label, IReadOnlyList<int> values, List<int> kept)
    {
        foreach (var result in Parts(Cell(w, row, "Result")))
        {
            if (result.StartsWith("skill:", StringComparison.OrdinalIgnoreCase) && int.TryParse(result[6..], out int bonus))
                foreach (int v in values) Add(c, SkillLocal + v, -bonus);
            else if (result.StartsWith("local:", StringComparison.OrdinalIgnoreCase))
            {
                string name = result[6..].Trim();
                c.Locals.Ints.Remove(name);
                c.Locals.Touch(name);
                foreach (int v in values) { c.Locals.Ints.Remove(name + "_" + v); c.Locals.Touch(name + "_" + v); }
            }
            else if (result.Equals("power", StringComparison.OrdinalIgnoreCase))
                foreach (int v in values) ForkPsionics.RemoveTalent(c, v);
        }
        // a row with one pick takes back all it gave; of a row with several, the last pick's own feats
        var gave = Numbers(c, Gave + label);
        string kind = KindOf(Cell(w, row, "Options"));
        var mine = kept.Count == 0 ? gave.ToList()
            : values.SelectMany(v => Parts(Cell(w, row, "Result")).SelectMany(r => Gives(Split(r).What, kind, w, v, TableFeat(w, row, v)))).Where(gave.Contains).ToList();
        foreach (int feat in mine) { c.Feats.Remove(feat); gave.Remove(feat); }
        Keep(c, Gave + label, gave);
        Keep(c, Picked + label, kept);
        if (kept.Count == 0)
        {
            Keep(c, Done + label, []);
            if (c.Locals.Ints.Remove(Owed + label)) c.Locals.Touch(Owed + label);
        }
    }

    static object? Describe(World w, Creature c, int row)
    {
        string label = Cell(w, row, "Label"), name = Cell(w, row, "Name");
        if (uint.TryParse(name, out uint strref)) name = w.Resources.TlkString(strref);
        int count = Count(w, c, row), made = Made(w, c, row, label), slots = Slots(w, c, row);
        bool instead = slots <= made && OwedBy(c, label) > 0, again = !instead && slots <= made;
        var picked = again ? Numbers(c, Picked + label).Skip(Math.Max(0, made - 1) * count).Where(v => v >= 0).ToList() : [];
        // a choice made again lists what it gave as well, so those don't count as had
        var mine = again ? picked.Concat(Numbers(c, Gave + label)).ToHashSet() : null;
        var options = Options(w, c, row, mine, instead, listAll: true);
        int open = options.Count(o => o.Why.Length == 0);
        if (open == 0) return null;
        var top = TopLimit(w, c, row);
        return new
        {
            topGroup = top.Group, topMax = top.Max,
            label, name = name.Length > 0 ? name : label, count = instead ? 1 : Math.Min(count, open), picked,
            optional = !instead && w.Resources.TwoDA(Table).GetInt(row, "Optional", 0) == 1, instead,
            options = options.Select(o => new { value = o.Value, name = o.Name, desc = o.Desc, icon = o.Icon, why = o.Why, group = o.Group }).ToArray(),
        };
    }

    /// <summary>The "choice-data" notify: what is due, and with <paramref name="all"/> also what may be chosen again.</summary>
    static void Send(World w, Creature c, bool all, string only = "")
    {
        var t = w.Resources.TwoDA(Table);
        var rows = Pending(w, c);
        if (all)
            for (int r = 0; r < t.RowCount; r++)
                if (!rows.Contains(r) && Repick(w, r) == "1" && Cell(w, r, "Label") is { Length: > 0 } label && Slots(w, c, r) > 0 && Values(c, label).Count > 0) rows.Add(r);
        if (only.Length > 0) rows = rows.Where(r => Cell(w, r, "Label").Equals(only, StringComparison.OrdinalIgnoreCase)).ToList();
        w.Output?.Notify("choice-data", c, new { choices = rows.Select(r => Describe(w, c, r)).Where(d => d != null).ToArray() }, c);
    }

    static readonly ConditionalWeakTable<Creature, string> Told = new();

    /// <summary>Once a second: held results are given as their time comes, and a player is shown the window when what is due changes.</summary>
    public static void Poll(World w)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return;
        foreach (var area in w.Areas)
            foreach (var c in area.Objects.OfType<Creature>().Where(x => x.HasPlayer).ToList())
            {
                for (int r = 0; r < t.RowCount; r++)
                    if (Cell(w, r, "Label") is { Length: > 0 } label && c.Locals.Strings.ContainsKey(Picked + label)) Sync(w, c, r);
                string due = string.Join(',', Pending(w, c).Select(r => $"{r}:{Slots(w, c, r)}:{OwedBy(c, Cell(w, r, "Label"))}"));
                if (Told.TryGetValue(c, out var told) && told == due) continue;
                Told.AddOrUpdate(c, due);
                if (due.Length > 0) Send(w, c, all: false);
            }
    }

    [ClientRequest("choice-open")]
    static void OpenRequest(Request r) => Send(r.World, r.Player, all: true, r.Str("label"));

    [ClientRequest("choice-pick")]
    static void PickRequest(Request r)
    {
        var values = r.Element("values") is { ValueKind: JsonValueKind.Array } list
            ? list.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : -1).ToList() : [];
        Pick(r.World, r.Player, r.Str("label"), values);
        Send(r.World, r.Player, all: false);
    }

    /// <summary>ChoiceOpen (push the creature; pops 1 and shows its player the window when something is due or may be chosen again, else 0).</summary>
    [NwnxFunc("OpenWinter", "ChoiceOpen")]
    static void OpenCall(NwnxCall n)
    {
        if (n.PopObject<Creature>() is not { } c) { n.Push(0); return; }
        var t = n.World.Resources.TwoDA(Table);
        bool any = Pending(n.World, c).Count > 0 || Enumerable.Range(0, t.RowCount).Any(r => Repick(n.World, r) == "1" && Slots(n.World, c, r) > 0);
        if (any) Send(n.World, c, all: true);
        n.Push(any ? 1 : 0);
    }

    /// <summary>ChoicePicked (push the creature, the label; pops what was picked as "v,v", empty when nothing was).</summary>
    [NwnxFunc("OpenWinter", "ChoicePicked")]
    static void PickedCall(NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c ? string.Join(',', Values(c, label)) : "");
    }
}
