using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 687 C: the cheat console's lists. list = spell, feat, item, creature, area, template, or one of <see cref="ForkCheatSystems.Lists"/> (L); search matches the name, the resref or the
/// row number; source = nwn, prc8 or ow; group = a key of the groups answered; level = a spell's innate level; page from 0, <see cref="PageSize"/>
/// rows each. The answer is {list, groups:[{key,name,count}] (counted before the group filter), rows:[{id,resref,name,group,source,note}], page, pages, total}.
/// Spell groups: psionic, invocation, utterance, mystery, maneuver, "school:&lt;letter&gt;" for spells and "ability" for the other rows; feat groups are the
/// level-up list's kinds (<see cref="FeatKinds"/>); items are grouped by base item, creatures by race. Items and creatures are every blueprint the
/// game can load, not just the palette's. Rows are gathered once a world and kept.
/// </summary>
public static class ForkCheatList
{
    public const int PageSize = 100;

    public sealed record Entry(int Id, string Resref, string Name, string Group, string GroupName, string Source, string Note, int Level = -1);

    static readonly ConditionalWeakTable<World, Dictionary<string, List<Entry>>> Kept = new();

    static List<Entry>? All(World w, string list)
    {
        if (list == "area") return w.Areas.Select(a => new Entry((int)a.Id, a.ResRef, a.Name.Resolve(w.Resources.Talk), "area", "区域", "", "")).ToList();
        var kept = Kept.GetValue(w, _ => new());
        if (kept.TryGetValue(list, out var found)) return found;
        found = list switch
        {
            "spell" => Spells(w),
            "feat" => Feats(w),
            "item" => Items(w),
            "creature" => Creatures(w),
            "template" => Templates(w),
            _ => ForkCheatSystems.Lists.Contains(list) ? Learnable(w, list) : null,
        };
        if (found != null) kept[list] = found;
        return found;
    }

    public static object? Query(World w, string list, string search, string source, string group, int level, int page)
    {
        if (All(w, list) is not { } all) return null;
        search = search.Trim();
        var matching = all.Where(e => (search.Length == 0 || e.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || e.Resref.Contains(search, StringComparison.OrdinalIgnoreCase) || e.Id.ToString() == search)
            && (source.Length == 0 || e.Source == source) && (level < 0 || e.Level == level)).ToList();
        var groups = matching.GroupBy(e => e.Group).Select(g => new { key = g.Key, name = g.First().GroupName, count = g.Count() }).OrderBy(g => g.key, StringComparer.Ordinal).ToArray();
        if (group.Length > 0) matching = matching.Where(e => e.Group == group).ToList();
        int pages = Math.Max(1, (matching.Count + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        var rows = matching.Skip(page * PageSize).Take(PageSize).Select(e => new { id = e.Id, resref = e.Resref, name = e.Name, group = e.Group, source = e.Source, note = e.Note }).ToArray();
        return new { list, groups, rows, page, pages, total = matching.Count };
    }

    // ------------------------------------------------------------------ spells

    static readonly Dictionary<string, string> KindNames = new()
    {
        ["psionic"] = "灵能", ["invocation"] = "祈唤", ["utterance"] = "言灵", ["mystery"] = "秘术", ["maneuver"] = "招式", ["ability"] = "能力与其他",
        ["school:A"] = "防护系", ["school:C"] = "咒法系", ["school:D"] = "预言系", ["school:E"] = "惑控系", ["school:V"] = "塑能系",
        ["school:I"] = "幻术系", ["school:N"] = "死灵系", ["school:T"] = "变化系", ["school:G"] = "通用",
    };

    /// <summary>The spells.2da rows of the other systems, from their classes' own lists.</summary>
    static Dictionary<int, string> Kinds(World w)
    {
        var kinds = new Dictionary<int, string>();
        var classes = w.Resources.TwoDA("classes");
        for (int cls = 0; cls < classes.RowCount; cls++)
        {
            foreach (var (spell, _) in ForkPsionics.PowerList(w, cls)) kinds.TryAdd(spell, "psionic");
            string feats = classes.Get(cls, "FeatsTable").ToLowerInvariant();
            if (feats.Length > 8)
            {
                var powers = w.Resources.TwoDA("cls_psipw" + feats[8..]);
                for (int r = 0; r < powers.RowCount; r++)
                    if (powers.GetInt(r, "RealSpellID", -1) is >= 0 and var power) kinds.TryAdd(power, "psionic");
            }
            foreach (var m in PrcManeuvers.Catalog(w, cls)) if (m.Spell >= 0) kinds.TryAdd(m.Spell, "maneuver");
            if (PrcKnownLearning.SystemOf(cls) is not { } system) continue;
            var file = w.Resources.TwoDA(PrcKnownLearning.ChoiceFile(w, cls));
            for (int r = 0; r < file.RowCount; r++)
                if (file.GetInt(r, "SpellID", -1) is > 0 and var known) kinds.TryAdd(known, system switch { PrcKnownSystem.Invocation => "invocation", PrcKnownSystem.Utterance => "utterance", _ => "mystery" });
        }
        return kinds;
    }

    static List<Entry> Spells(World w)
    {
        var t = w.Resources.TwoDA("spells");
        var kinds = Kinds(w);
        var list = new List<Entry>();
        for (int s = 0; s < t.RowCount; s++)
        {
            // a spell with choices is cast as one of them, not as itself
            if (t.GetInt(s, "Name", -1) < 0 || t.GetInt(s, "SubRadSpell1", -1) >= 0) continue;
            string name = ProgressionRules.Tlk(w, "spells", s, "Name");
            if (name.Length == 0) continue;
            string kind = kinds.GetValueOrDefault(s) ?? "";
            if (kind.Length == 0)
            {
                if (t.Get(s, "ImpactScript").Length == 0 || t.Get(s, "ImpactScript") == "****") continue;
                kind = t.Get(s, "UserType") == "1" ? "school:" + t.Get(s, "School").ToUpperInvariant() : "ability";
            }
            int level = t.GetInt(s, "Innate", -1);
            list.Add(new Entry(s, "", name, kind, KindNames.GetValueOrDefault(kind) ?? kind, ForkSpellOrigin.Of(w, s), level >= 0 ? level + " 环" : "", level));
        }
        return list;
    }

    // ------------------------------------------------------------------ feats

    static readonly Dictionary<string, string> FeatGroupNames = new()
    {
        ["tool"] = "工具", ["epic"] = "传奇", ["meta"] = "超魔", ["incarnum"] = "魂能", ["psionic"] = "灵能", ["divine"] = "神术", ["craft"] = "制作",
        ["armor"] = "护甲", ["weapon"] = "武器", ["resist"] = "抗力", ["skill"] = "技能", ["enemy"] = "宿敌", ["cast"] = "施法", ["shape"] = "变形",
        ["spell"] = "类法术能力", ["combat"] = "战斗", ["defense"] = "防御", ["class"] = "职业与种族", ["breath"] = "吐息", ["other"] = "其他",
    };

    static List<Entry> Feats(World w)
    {
        var t = w.Resources.TwoDA("feat");
        var meta = FeatKinds.MetaFeats(w);
        var classes = FeatKinds.ClassOf(w);
        var list = new List<Entry>();
        for (int f = 0; f < t.RowCount; f++)
        {
            if (t.GetInt(f, "FEAT", -1) < 0) continue;
            string name = ProgressionRules.FeatName(w, f);
            if (name.Length == 0) continue;
            string kind = FeatKinds.Of(w, f, name, meta, classes);
            string called = kind.StartsWith("class:", StringComparison.Ordinal) && int.TryParse(kind[6..], out int cls) ? ProgressionRules.ClassName(w, cls) : FeatGroupNames.GetValueOrDefault(kind) ?? kind;
            list.Add(new Entry(f, "", name, kind, called, ForkSpellOrigin.OfRow(w, "feat", f), ""));
        }
        return list;
    }

    // ------------------------------------------------------------------ blueprints

    /// <summary>Every blueprint of a type, once each, with where it comes from: the base game's, a PRC package's, else this game's.</summary>
    static IEnumerable<(string Resref, string Source)> Blueprints(World w, ushort type)
    {
        var sources = w.Resources.Sources.ToArray();
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // lowest layer first: the one that brought a blueprint names its origin, whoever overrides it
        for (int i = sources.Length - 1; i >= 0; i--)
        {
            string origin = sources[i] is KeyBifSource ? ForkSpellOrigin.Nwn
                : Path.GetFileName(sources[i].Description).Contains("prc", StringComparison.OrdinalIgnoreCase) ? ForkSpellOrigin.Prc8 : ForkSpellOrigin.Ow;
            foreach (var key in sources[i].Keys)
                if (key.Type == type) found.TryAdd(key.ResRef, origin);
        }
        foreach (var key in sources.OfType<KeyBifSource>().SelectMany(s => s.Keys).Where(k => k.Type == type)) found[key.ResRef] = ForkSpellOrigin.Nwn;
        return found.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (p.Key, p.Value));
    }

    static List<Entry> Items(World w)
    {
        var list = new List<Entry>();
        var bases = new Dictionary<int, string>();
        foreach (var (resref, source) in Blueprints(w, ResType.Uti))
        {
            try
            {
                if (w.Resources.ReadGff(resref, ResType.Uti) is not { } g) continue;
                int b = (int)g.GetInt("BaseItem", -1);
                if (!bases.TryGetValue(b, out var kind)) bases[b] = kind = b >= 0 && b < w.Resources.TwoDA("baseitems").RowCount ? ProgressionRules.Tlk(w, "baseitems", b, "Name") : "";
                string name = g.GetLocString("LocalizedName").Resolve(w.Resources.Talk);
                list.Add(new Entry(b, resref, name.Length > 0 ? name : resref, "base:" + b, kind.Length > 0 ? kind : b.ToString(), source, ""));
            }
            catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or IndexOutOfRangeException) { }   // a broken blueprint is left out
        }
        return list;
    }

    static List<Entry> Creatures(World w)
    {
        var list = new List<Entry>();
        var races = new Dictionary<int, string>();
        foreach (var (resref, source) in Blueprints(w, ResType.Utc))
        {
            try
            {
                if (w.Resources.ReadGff(resref, ResType.Utc) is not { } g) continue;
                int race = (int)g.GetInt("Race", -1);
                if (!races.TryGetValue(race, out var kind)) races[race] = kind = race >= 0 && race < w.Resources.TwoDA("racialtypes").RowCount ? ProgressionRules.Tlk(w, "racialtypes", race, "Name") : "";
                string name = (g.GetLocString("FirstName").Resolve(w.Resources.Talk) + " " + g.GetLocString("LastName").Resolve(w.Resources.Talk)).Trim();
                list.Add(new Entry(race, resref, name.Length > 0 ? name : resref, "race:" + race, kind.Length > 0 ? kind : race.ToString(), source,
                    "CR " + g.GetFloat("ChallengeRating").ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
            }
            catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or IndexOutOfRangeException) { }
        }
        return list;
    }

    // ------------------------------------------------------------------ the other systems

    /// <summary>The lists of cheat-know: grouped by the class whose list names the row (the same row once per class).</summary>
    static List<Entry> Learnable(World w, string list) => ForkCheatSystems.Catalog(w, list)
        .Select(x => new Entry(x.Id, "", ForkCheatSystems.Name(w, list, x.Id), x.Class >= 0 ? "class:" + x.Class : list,
            x.Class >= 0 ? ProgressionRules.ClassName(w, x.Class) : list == "epic" ? "传奇法术" : "语言",
            list is "language" or "epic" ? "" : ForkSpellOrigin.Of(w, x.Id), x.Level >= 0 ? x.Level + " 级" : "", x.Level))
        .Where(e => e.Name.Length > 0).OrderBy(e => e.Group, StringComparer.Ordinal).ThenBy(e => e.Level).ThenBy(e => e.Id).ToList();

    // ------------------------------------------------------------------ templates

    static List<Entry> Templates(World w)
    {
        var t = w.Resources.TwoDA(ForkTemplates.Table);
        var list = new List<Entry>();
        for (int r = 0; r < t.RowCount; r++)
            if (ForkTemplates.Label(w, r) is { Length: > 0 } label) list.Add(new Entry(r, label, ForkTemplates.Name(w, r), "template", "模版", "", ""));
        return list;
    }
}
