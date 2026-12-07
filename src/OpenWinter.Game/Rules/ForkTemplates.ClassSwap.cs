using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 719, 8: what a template does to the classes its bearer has. fork_template_class rows (Template, Class (classes.2da
/// row), MinLevel (1 when empty)) take hold once the creature has the template and that many levels of the class, taken before or
/// after: Domains (";", domains.2da rows or Labels, takes the place of the class's two domains and their granted feats), Rebuke 1
/// (it rebukes undead instead of turning them), Fall 1 (the class is fallen, <see cref="ForkFallen"/>), Feats (";", given).
/// Taking the template away undoes it.
/// </summary>
public sealed partial class ForkTemplates
{
    public const string ClassTable = "fork_template_class";
    const string ClassSwapPrefix = "OW_TEMPLATE_CLASS_";

    static IEnumerable<(string Key, int Class, int MinLevel, int Row)> ClassRows(World w, string label)
    {
        var t = w.Resources.TwoDA(ClassTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!t.Get(r, "Template").Trim().Equals(label, StringComparison.OrdinalIgnoreCase) || t.GetInt(r, "Class", -1) is not (>= 0 and var cls)) continue;
            int min = t.ColumnIndex("MinLevel") >= 0 ? Math.Max(1, t.GetInt(r, "MinLevel", 1)) : 1;
            yield return ($"{ClassSwapPrefix}{label.ToUpperInvariant()}_{cls}_{min}", cls, min, r);
        }
    }

    static string ClassCell(World w, int row, string column) =>
        w.Resources.TwoDA(ClassTable) is var t && t.ColumnIndex(column) >= 0 && t.Get(row, column) is var s && s != "****" ? s.Trim() : "";

    /// <summary>Whether a template makes the creature rebuke undead whatever its alignment says.</summary>
    public static bool ForcesRebuke(World w, Creature c) =>
        c.Locals.Strings.ContainsKey(ListLocal) && On(w)
        && Of(c).Any(label => ClassRows(w, label).Any(x => ClassCell(w, x.Row, "Rebuke") == "1" && CreatureRules.ClassLevel(c, x.Class) >= x.MinLevel));

    /// <summary>Lays on what is due and not yet done. What was changed is kept in a local: "domain1,domain2|feats given|feats taken|fell".</summary>
    static void ClassSync(World w, Creature c)
    {
        foreach (var label in Of(c))
            foreach (var (key, cls, min, row) in ClassRows(w, label))
            {
                if (c.Locals.Strings.ContainsKey(key) || CreatureRules.ClassLevel(c, cls) < min) continue;
                var given = new List<int>();
                var taken = new List<int>();
                string domainsWere = "";
                void Give(int feat) { if (feat >= 0 && !c.Feats.Contains(feat)) { c.Feats.Add(feat); given.Add(feat); } }
                var domains = w.Resources.TwoDA("domains");
                var wanted = List(ClassCell(w, row, "Domains")).Select(s => int.TryParse(s, out int n) ? n
                    : Enumerable.Range(0, domains.RowCount).FirstOrDefault(i => domains.Get(i, "Label").Equals(s, StringComparison.OrdinalIgnoreCase), -1)).Where(n => n >= 0).ToList();
                if (wanted.Count > 0 && c.Classes.FirstOrDefault(k => k.Class == cls) is { } cc)
                {
                    domainsWere = $"{cc.Domain1},{cc.Domain2}";
                    int Granted(int domain) => domain >= 0 && domain < domains.RowCount ? domains.GetInt(domain, "GrantedFeat", -1) : -1;
                    var kept = wanted.Select(Granted).ToList();
                    foreach (int old in new[] { Granted(cc.Domain1), Granted(cc.Domain2) })
                        if (old >= 0 && !kept.Contains(old) && c.Feats.Remove(old)) taken.Add(old);
                    cc.Domain1 = wanted[0];
                    cc.Domain2 = wanted.Count > 1 ? wanted[1] : -1;
                    kept.ForEach(Give);
                }
                foreach (var s in List(ClassCell(w, row, "Feats")))
                    if (int.TryParse(s, out int feat)) Give(feat);
                bool fell = ClassCell(w, row, "Fall") == "1" && c.Locals.Ints.GetValueOrDefault(ForkFallen.Prefix + cls) == 0;
                if (fell) ForkFallen.Set(c, cls, true);
                SetString(c, key, string.Join('|', domainsWere, string.Join(';', given), string.Join(';', taken), fell ? "1" : ""));
            }
    }

    static void ClassRelease(World w, Creature c, string label)
    {
        foreach (var (key, cls, _, _) in ClassRows(w, label))
        {
            if (!c.Locals.Strings.TryGetValue(key, out var text)) continue;
            var p = text.Split('|');
            if (p.Length == 4)
            {
                foreach (var s in List(p[1])) if (int.TryParse(s, out int feat)) c.Feats.Remove(feat);
                foreach (var s in List(p[2])) if (int.TryParse(s, out int feat) && !c.Feats.Contains(feat)) c.Feats.Add(feat);
                var d = p[0].Split(',');
                if (d.Length == 2 && c.Classes.FirstOrDefault(k => k.Class == cls) is { } cc && int.TryParse(d[0], out int d1) && int.TryParse(d[1], out int d2))
                    (cc.Domain1, cc.Domain2) = (d1, d2);
                if (p[3] == "1") ForkFallen.Set(c, cls, false);
            }
            Forget(c, key);
        }
    }
}
