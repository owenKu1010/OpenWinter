using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

public static partial class ClassPanels
{
    public const string GenericPrefix = "class-feats:";

    /// <summary>
    /// A class's page for every class the character has that has no section of its own: its level, each ability the class gave it
    /// that is used by pressing (a button, with the day's uses as boxes that tick off, and it can be kept on the quickbar), and the
    /// rest named as passive. A class that has a section of its own gets the passive list at the end of it. Abilities another section already shows are left out. The tone says what kind of class it is (the client
    /// tints the page's seal with it), from the class's own table: spells of the arcane, the divine, or neither (martial or finesse).
    /// </summary>
    static void AddGeneric(World w, Creature pc, List<PanelGroup> groups)
    {
        var classes = w.Resources.TwoDA("classes");
        var shown = groups.Select(g => NameKey(g.Title)).ToList();
        int sections = groups.Count;
        var common = CommonFeats(w);
        var shownFeats = groups.SelectMany(g => g.Rows).Where(r => r.Feat >= 0).Select(r => r.Feat).ToHashSet();
        foreach (var c in pc.Classes)
        {
            if (c.Level <= 0 || c.Class < 0 || c.Class >= classes.RowCount || !ProgressionRules.IsPlayerClass(w, c.Class)) continue;
            string label = NameKey(classes.Get(c.Class, "Label")), name = Tlk(w, classes.GetInt(c.Class, "Name", -1), classes.Get(c.Class, "Label")), key = NameKey(name);
            int own = shown.FindIndex(k => SameName(label, k) || SameName(key, k) || SameName(k, key));
            if (own < 0) shown.Add(key);
            var table = CreatureRules.ClassTable(w, c.Class, "FeatsTable");
            var active = new List<PanelRow>();
            var always = new List<(int Feat, int Level, string Name)>();
            var seen = new HashSet<int>();
            for (int i = 0; i < table.RowCount; i++)
            {
                int feat = table.GetInt(i, "FeatIndex", -1), at = table.GetInt(i, "GrantedOnLevel", -1);
                if (feat < 0 || at < 1 || at > c.Level || table.GetInt(i, "List", -1) != 3 || !seen.Add(feat) || shownFeats.Contains(feat) || common.Contains(feat) || !Has(w, pc, feat)) continue;
                if (FeatName(w, feat) is not { Length: > 0 } fname) continue;
                if (!AbilityRequests.IsActiveFeat(w, feat))
                {
                    if (!IsProficiency(w, feat, fname)) always.Add((feat, at, fname));
                    continue;
                }
                var row = Action(w, pc, feat, fname);
                int max = CreatureRules.MaxFeatUses(w, pc, feat);
                if (max > 0) row = row with { Current = Math.Min(max, CreatureRules.RemainingFeatUses(w, pc, feat)), Max = max };
                var feats = w.Resources.TwoDA("feat");
                if (Tlk(w, feats.GetInt(feat, "DESCRIPTION", -1), "") is { Length: > 0 } d && Gist(d) is { Length: > 0 } gist) row = row with { Items = [gist] };
                active.Add(row);
            }
            if (own >= 0)
            {
                // The class's own section (shown starts as the sections' titles, in order): only what is always in effect is added to it.
                if (own >= sections) continue;
                var listed = SectionFeats(groups[own].Title);
                var rest = Highest(always.Where(p => !listed.Contains(p.Feat)).Select(p => (p.Name, p.Level)));
                if (rest.Count > 0) groups[own] = groups[own] with { Rows = [.. groups[own].Rows, Passives(rest)] };
                continue;
            }
            var passive = Highest(always.Select(p => (p.Name, p.Level)));
            var rows = new List<PanelRow> { Text("Class level", "{0}", PanelSeverity.Normal, c.Level.ToString()) };
            rows.AddRange(active);
            if (passive.Count > 0) rows.Add(Passives(passive));
            if (active.Count == 0 && passive.Count == 0) rows.Add(Text("Class gifts", "Nothing to use yet; this class's gifts come with its levels."));
            var g = new PanelGroup(GenericPrefix + key, name, rows) { Tone = ToneOf(classes, c.Class) };
            groups.Add(g with { Icon = Emblem(w, g) });
        }
    }

    /// <summary>The feats a class's own section already speaks of, whether or not the character has them.</summary>
    static HashSet<int> SectionFeats(string title)
    {
        string t = NameKey(title);
        var feats = ClassFeats.FirstOrDefault(p => { string k = NameKey(p.Key); return k == t || SameName(k, t); }).Value;
        var set = new HashSet<int>(feats ?? []);
        if (set.Contains(OccultSlayerRules.FeatDefense)) set.Add(OccultSlayerRules.FeatCloak);
        return set;
    }

    /// <summary>Weapon, armour and shield proficiencies: the inventory says what can be worn, so a class's page leaves them out.</summary>
    static bool IsProficiency(World w, int feat, string name)
    {
        string label = w.Resources.TwoDA("feat").Get(feat, "LABEL");
        // Some of the single-weapon ones carry other labels: their names tell.
        if (name.StartsWith("擅长武器") || name.StartsWith("擅長武器") || name.StartsWith("Weapon Proficiency", StringComparison.OrdinalIgnoreCase)) return true;
        return label.Contains("Prof", StringComparison.OrdinalIgnoreCase) && !label.Contains("Profession", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Of an ability that comes in steps (name +1, +2…; II, III; (+1d6)), only the step gained latest is named.</summary>
    public static List<string> Highest(IEnumerable<(string Name, int Level)> feats) =>
        [.. feats.GroupBy(p => Step.Replace(p.Name, "")).Select(g => g.OrderBy(p => p.Level).Last().Name)];

    static readonly System.Text.RegularExpressions.Regex Step = new(@"\s*([（(]\s*\+?\d+(d\d+)?\s*[）)]|[+＋]\d+(d\d+)?|(?<![A-Za-z])[IVX]+)$");

    static PanelRow Passives(List<string> names) =>
        new(PanelRowKind.List, "Always in effect") { Items = [.. names.Take(8), .. names.Count > 8 ? new[] { "…" } : []] };

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Aurora.Resources.ResMan, HashSet<int>> CommonCache = [];

    /// <summary>
    /// The feats nearly every class hands out at its first level (riding, jumping, the handbook, combat manoeuvres...): they are on
    /// the ordinary menus, so a class's own page leaves them out. A feat is common when six or more of the eleven classes the game came with give it at level 1 (a class's own gift, like rage, is in one or two).
    /// </summary>
    static HashSet<int> CommonFeats(World w) => CommonCache.GetValue(w.Resources, _ =>
    {
        var classes = w.Resources.TwoDA("classes");
        var count = new Dictionary<int, int>();
        int players = 0;
        for (int cls = 0; cls < Math.Min(11, classes.RowCount); cls++)
        {
            if (!ProgressionRules.IsPlayerClass(w, cls)) continue;
            players++;
            var t = CreatureRules.ClassTable(w, cls, "FeatsTable");
            var once = new HashSet<int>();
            for (int i = 0; i < t.RowCount; i++)
                if (t.GetInt(i, "List", -1) == 3 && t.GetInt(i, "GrantedOnLevel", 99) <= 1 && t.GetInt(i, "FeatIndex", -1) is >= 0 and var f) once.Add(f);
            foreach (var f in once) count[f] = count.GetValueOrDefault(f) + 1;
        }
        return count.Where(p => p.Value >= 6).Select(p => p.Key).ToHashSet();
    });

    /// <summary>The first sentence of a description, cut short enough to sit under a button.</summary>
    static string Gist(string d)
    {
        d = d.Replace("\r", " ").Replace("\n", " ").Trim();
        // Feat texts open with "Feat type / Prerequisites / Specifics" labels before the description proper: keep what follows it.
        foreach (var marker in new[] { "说明：", "说明:", "說明：", "Description:", "Specifics:" })
            if (d.IndexOf(marker, StringComparison.Ordinal) is var at and >= 0) { d = d[(at + marker.Length)..].Trim(); break; }
        if (d.StartsWith("属性") || d.StartsWith("屬性") || d.StartsWith("Key ability", StringComparison.OrdinalIgnoreCase)) return "";   // a skill feat's text: no description to show
        int stop = d.IndexOfAny(['.', '。', '!', '！']);
        if (stop > 8 && stop < 70) return d[..(stop + 1)];
        return d.Length <= 60 ? d : d[..57].TrimEnd() + "…";
    }

    /// <summary>"arcane", "divine", "finesse" or "martial": by the spell levels the class's table gives, else by its key ability.</summary>
    static string ToneOf(Aurora.Formats.TwoDA classes, int cls)
    {
        if (classes.GetInt(cls, "ArcSpellLvlMod", 0) > 0 || classes.Get(cls, "Arcane") == "1") return "arcane";
        if (classes.GetInt(cls, "DivSpellLvlMod", 0) > 0 || classes.Get(cls, "Divine") == "1") return "divine";
        if (classes.Get(cls, "SpellCaster") == "1") return classes.Get(cls, "PrimaryAbil").StartsWith("W", StringComparison.OrdinalIgnoreCase) ? "divine" : "arcane";
        return classes.Get(cls, "PrimaryAbil").StartsWith("D", StringComparison.OrdinalIgnoreCase) ? "finesse" : "martial";
    }
}
