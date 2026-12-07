using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Requests;

/// <summary>
/// What the spellbook shows of a spontaneous caster's pseudo-domains (request 552, <see cref="ForkPseudoDomain"/>): the domain spells by level,
/// the domain slots left at each spell level, and the domains the player may pick (the "pseudodomain-choose" request writes the choice).
/// Pick count: the optional column Pick of fork_pseudodomain.2da (default 2, the cleric's number of domains).
/// </summary>
public static class PseudoDomainPanel
{
    public const int DefaultPick = 2;

    static int PickCount(World w, int cls)
    {
        var t = w.Resources.TwoDA(ForkPseudoDomain.Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Class", -1) == cls) return Math.Max(0, t.GetInt(r, "Pick", DefaultPick));
        return 0;
    }

    static string Name(World w, int domain) =>
        ProgressionRules.Tlk(w, "domains", domain, "Name") is { Length: > 0 } n ? n : w.Resources.TwoDA("domains").Get(domain, "Label");

    /// <summary>The class's pseudo-domain block of the spellbook payload, or null when the class has none; the spells shown are added to <paramref name="used"/> so their names and icons are sent.</summary>
    public static object? State(World w, Creature c, int cls, ISet<int> used)
    {
        if (ForkPseudoDomain.Pool(w, c, cls, 1) == 0 && ForkPseudoDomain.Domains(w, c, cls).Count == 0 && PickCount(w, cls) == 0) return null;
        var domains = ForkPseudoDomain.Domains(w, c, cls);
        var chosen = Chosen(c, cls);
        int pick = PickCount(w, cls);
        var shown = domains.Select(d => new
        {
            row = d, name = Name(w, d), picked = chosen.Contains(d),
            spells = Enumerable.Range(1, 9).Select(l => (Level: l, Spell: Spells.ForkDomainSpells.Raw(w, d, l))).Where(x => x.Spell >= 0)
                .Select(x => { used.Add(x.Spell); return new { level = x.Level, spell = x.Spell }; }).ToArray(),
        }).ToArray();
        var levels = Enumerable.Range(1, 9).Where(l => ForkPseudoDomain.Pool(w, c, cls, l) > 0)
            .Select(l => new { level = l, left = ForkPseudoDomain.Left(w, c, cls, l), pool = ForkPseudoDomain.Pool(w, c, cls, l) }).ToArray();
        var options = pick > 0 && c.IsPC ? ForkVariantPick.Options(w, c, cls, "DOMAIN")
            .Where(d => !domains.Contains(d) || chosen.Contains(d)).Select(d => new { row = d, name = Name(w, d), chosen = chosen.Contains(d) }).ToArray() : [];
        return new { levels, domains = shown, pick, options };
    }

    static List<int> Chosen(Creature c, int cls) =>
        (c.Locals.Strings.GetValueOrDefault(ForkPseudoDomain.ChosenLocal + cls) ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => int.TryParse(s, out int n) ? n : -1).Where(n => n >= 0).ToList();

    /// <summary>The player's own pseudo-domains of a class: {class, domains: [domains.2da rows]}; the client asks for the book again.</summary>
    [ClientRequest("pseudodomain-choose")]
    static void Choose(Request r)
    {
        if (r.Element("domains") is not { ValueKind: System.Text.Json.JsonValueKind.Array } arr) return;
        var rows = new List<int>();
        foreach (var e in arr.EnumerateArray()) if (e.TryGetInt32(out int d)) rows.Add(d);
        Apply(r.World, r.Player, r.Int("class", -1), rows);
    }

    /// <summary>Writes the choice: only domains the class offers (not its own or a variant's), no more than its pick count; returns the rows kept.</summary>
    public static List<int> Apply(World w, Creature c, int cls, IEnumerable<int> wanted)
    {
        int pick = PickCount(w, cls);
        var kept = new List<int>();
        if (pick <= 0 || !c.Classes.Any(x => x.Class == cls)) return kept;
        var options = ForkVariantPick.Options(w, c, cls, "DOMAIN");
        var fixedOnes = ForkPseudoDomain.Domains(w, c, cls).Except(Chosen(c, cls)).ToList();   // the class's own and a variant's: not a pick
        foreach (int d in wanted)
            if (options.Contains(d) && !fixedOnes.Contains(d) && !kept.Contains(d)) kept.Add(d);
        kept = kept.Take(pick).ToList();
        if (kept.Count == 0) c.Locals.Strings.Remove(ForkPseudoDomain.ChosenLocal + cls);
        else c.Locals.Strings[ForkPseudoDomain.ChosenLocal + cls] = string.Join(";", kept);
        c.Locals.Touch(ForkPseudoDomain.ChosenLocal + cls);
        return kept;
    }
}
