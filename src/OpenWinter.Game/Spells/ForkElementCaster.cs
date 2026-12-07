using System.Globalization;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Element specialization and sect spells of a spontaneous caster with limited known spells (request 554; the shugenja of Complete Divine).
/// Three tables:
/// <list type="bullet">
/// <item>fork_elemcaster.2da: Class (classes.2da row), Elements (';' the elements one may prefer: air;earth;fire;water, empty = all), Opposed
/// (';' pairs preferred:forbidden, e.g. air:earth;earth:air;fire:water;water:fire).</item>
/// <item>fork_elempref.2da: Class, Level (class level), P0..P9 (how many of the known spells of that spell level, beyond the sect's, must be of
/// the preferred element: the middle number of the book's o+a+b).</item>
/// <item>fork_sect.2da: Class, Label, Name (text or strref), Elements (';' which elements this sect lets one prefer, empty = the class's),
/// S0..S9 (spells.2da row of the sect's fixed spell at each level, -1 none).</item>
/// <item>fork_spellelem.2da: Spell (spells.2da row), Element (air, earth, fire, water, or anything else = none).</item>
/// </list>
/// A character picks its sect and element once (<see cref="Choose"/>; creature strings <see cref="ElementLocal"/><c>&lt;class&gt;</c> and
/// <see cref="SectLocal"/><c>&lt;class&gt;</c>). From then on the level planner adds the sect's spell of each level the class has spells of
/// to the spells it knows without a choice (it counts in the class's known spells of that level), refuses a spell of the opposed element, and
/// asks for at least the table's number of the preferred element among the picks. A character that has not picked is not restricted.
/// Skipped when levels are replayed (<c>World.SystemReplay</c>), so existing characters are not hit.
/// </summary>
public static class ForkElementCaster
{
    public const string ElementLocal = "OW_ELEM_", SectLocal = "OW_SECT_";
    public const int Done = 1, NotElementClass = 0, BadSect = -1, BadElement = -2, AlreadyChosen = -3;

    static readonly string[] Elements = ["air", "earth", "fire", "water"];

    static int Row(World w, string table, int cls)
    {
        var t = w.Resources.TwoDA(table);
        for (int r = 0; r < t.RowCount; r++) if (t.GetInt(r, "Class", -1) == cls) return r;
        return -1;
    }

    public static bool IsElementClass(World w, int cls) => cls >= 0 && Row(w, "fork_elemcaster", cls) >= 0;

    static List<string> Split(string cell) =>
        cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.ToLowerInvariant()).ToList();

    /// <summary>The elements the class may prefer.</summary>
    public static List<string> Allowed(World w, int cls)
    {
        int r = Row(w, "fork_elemcaster", cls);
        if (r < 0) return [];
        var list = Split(w.Resources.TwoDA("fork_elemcaster").Get(r, "Elements"));
        return list.Count == 0 ? [.. Elements] : list;
    }

    /// <summary>The sects of the class: (label, name, elements the sect lets one prefer).</summary>
    public static List<(string Label, string Name, List<string> Elements)> Sects(World w, int cls)
    {
        var res = new List<(string, string, List<string>)>();
        var t = w.Resources.TwoDA("fork_sect");
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.GetInt(r, "Class", -1) != cls) continue;
            var el = Split(t.Get(r, "Elements"));
            res.Add((t.Get(r, "Label"), t.Get(r, "Name"), el.Count == 0 ? Allowed(w, cls) : el));
        }
        return res;
    }

    /// <summary>The sects and the elements to choose from, "label:el1,el2;label:..." (for a script).</summary>
    public static string Choices(World w, int cls) =>
        string.Join(";", Sects(w, cls).Select(s => s.Label + ":" + string.Join(",", s.Elements.Intersect(Allowed(w, cls)))));

    public static string Preferred(Creature c, int cls) => c.Locals.Strings.GetValueOrDefault(ElementLocal + cls) ?? "";
    public static string Sect(Creature c, int cls) => c.Locals.Strings.GetValueOrDefault(SectLocal + cls) ?? "";

    /// <summary>Whether the creature has picked its sect and element for the class.</summary>
    public static bool Chosen(Creature c, int cls) => Preferred(c, cls).Length > 0 && Sect(c, cls).Length > 0;

    /// <summary>Picks the sect and the element (once; the element must be one the sect allows).</summary>
    public static int Choose(World w, Creature c, int cls, string sect, string element)
    {
        if (!IsElementClass(w, cls)) return NotElementClass;
        if (Chosen(c, cls)) return AlreadyChosen;
        var s = Sects(w, cls).FirstOrDefault(x => x.Label.Equals(sect, StringComparison.OrdinalIgnoreCase));
        if (s.Label == null) return BadSect;
        element = element.ToLowerInvariant();
        if (!s.Elements.Contains(element) || !Allowed(w, cls).Contains(element)) return BadElement;
        c.Locals.Strings[ElementLocal + cls] = element; c.Locals.Touch(ElementLocal + cls);
        c.Locals.Strings[SectLocal + cls] = s.Label; c.Locals.Touch(SectLocal + cls);
        w.MarkChanged(c);
        return Done;
    }

    /// <summary>The element a spell belongs to (fork_spellelem), or "".</summary>
    public static string ElementOf(World w, int spell)
    {
        var t = w.Resources.TwoDA("fork_spellelem");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell) return t.Get(r, "Element").ToLowerInvariant();
        return "";
    }

    /// <summary>The element the creature's class forbids (the opposed one of its preferred), or "".</summary>
    public static string Forbidden(World w, Creature c, int cls)
    {
        string pref = Preferred(c, cls);
        int r = Row(w, "fork_elemcaster", cls);
        if (pref.Length == 0 || r < 0) return "";
        foreach (var pair in Split(w.Resources.TwoDA("fork_elemcaster").Get(r, "Opposed")))
        {
            var p = pair.Split(':');
            if (p.Length == 2 && p[0] == pref) return p[1];
        }
        return "";
    }

    /// <summary>Whether a spell is of the forbidden element (a character that has chosen, outside a level replay).</summary>
    public static bool Barred(World w, Creature c, int cls, int spell) =>
        w.SystemReplay == null && Chosen(c, cls) && Forbidden(w, c, cls) is { Length: > 0 } f && ElementOf(w, spell) == f;

    /// <summary>The spell the sect gives at a spell level, or -1.</summary>
    public static int SectSpell(World w, Creature c, int cls, int level)
    {
        if (!Chosen(c, cls) || level is < 0 or > 9) return -1;
        var t = w.Resources.TwoDA("fork_sect");
        string sect = Sect(c, cls);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Class", -1) == cls && t.Get(r, "Label").Equals(sect, StringComparison.OrdinalIgnoreCase))
                return t.GetInt(r, "S" + level, -1);
        return -1;
    }

    /// <summary>Request 716: the level the sect gives this spell at, or -1. The book's sect spells are additions to the class list.</summary>
    public static int SectLevel(World w, Creature c, int cls, int spell)
    {
        if (spell < 0 || !Chosen(c, cls)) return -1;
        for (int level = 0; level <= 9; level++)
            if (SectSpell(w, c, cls, level) == spell) return level;
        return -1;
    }

    /// <summary>Request 716: +1 to the save DC of a spell of the preferred element.</summary>
    public static int SaveDc(World w, Creature c, int cls, int spell) =>
        Preferred(c, cls) is { Length: > 0 } pref && ElementOf(w, spell) == pref ? 1 : 0;

    /// <summary>How many known spells of a spell level (beyond the sect's) must be of the preferred element at a class level.</summary>
    public static int Required(World w, int cls, int classLevel, int spellLevel)
    {
        var t = w.Resources.TwoDA("fork_elempref");
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Class", -1) == cls && t.GetInt(r, "Level", -1) == classLevel) return Math.Max(0, t.GetInt(r, "P" + spellLevel, 0));
        return 0;
    }

    /// <summary>How many more of the preferred element the known spells of a spell level still need. 0 when not restricted.</summary>
    public static int Shortfall(World w, Creature c, int cls, int classLevel, int spellLevel, IEnumerable<int> known)
    {
        if (w.SystemReplay != null || !Chosen(c, cls)) return 0;
        int need = Required(w, cls, classLevel, spellLevel);
        if (need == 0) return 0;
        string pref = Preferred(c, cls);
        int sect = SectSpell(w, c, cls, spellLevel);
        int have = known.Count(s => s != sect && ElementOf(w, s) == pref);
        return Math.Max(0, need - have);
    }
}
