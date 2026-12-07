using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>A book the host can switch on or off (fork_books.2da: Book, NameStrRef, Default).</summary>
public sealed record ForkBook(string Code, string Name, bool Default, bool On);

/// <summary>
/// Spells and domains by the book they come from (request 547). fork_spellbook.2da (Kind = spell or domain, Row = a
/// spells.2da or domains.2da row, Book = a fork_books code, Page) says which books print a spell or domain, and
/// fork_books.2da (Book, NameStrRef, Default) names the books; Default 0 is a book that is off until the host turns it on.
/// A turned-off book keeps its spells off the lists a character learns new spells from and its domains out of the domain
/// choice. What a character already knows stays (a game's levels checked again judge by the books as they were: the
/// check skips this). A spell or domain a book table never lists, or one listed in a book that is on, is open. The host's
/// choices are the module string <see cref="Variable"/> ("+CODE;-CODE": a book turned on or off against its default).
/// Both rule sets use it: it is not a tabletop-only rule.
/// </summary>
public static class ForkBooks
{
    public const string BooksTable = "fork_books", ListTable = "fork_spellbook", Variable = "OW_BOOKS";

    sealed record Lists(Dictionary<int, List<string>> Spells, Dictionary<int, List<string>> Domains);
    static readonly ConditionalWeakTable<TwoDA, Lists> Cache = [];

    static Lists Read(World w)
    {
        var t = w.Resources.TwoDA(ListTable);
        return Cache.GetValue(t, table =>
        {
            var l = new Lists([], []);
            for (int r = 0; r < table.RowCount; r++)
            {
                string book = table.Get(r, "Book").Trim().ToUpperInvariant();
                int row = table.GetInt(r, "Row", -1);
                if (book.Length == 0 || row < 0) continue;
                var map = table.Get(r, "Kind").Trim().ToLowerInvariant() switch { "spell" => l.Spells, "domain" => l.Domains, _ => null };
                if (map == null) continue;
                if (!map.TryGetValue(row, out var list)) map[row] = list = [];
                if (!list.Contains(book)) list.Add(book);
            }
            return l;
        });
    }

    /// <summary>The host's override of a book (true on, false off), or null for the table's default.</summary>
    static bool? Override(World w, string code)
    {
        var s = w.Module.Locals.Strings.GetValueOrDefault(Variable);
        if (string.IsNullOrEmpty(s)) return null;
        foreach (var part in s.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (part.Length > 1 && part[1..].Equals(code, StringComparison.OrdinalIgnoreCase)) return part[0] == '+' ? true : part[0] == '-' ? false : null;
        return null;
    }

    /// <summary>Whether the book is on: the host's choice, else its Default (a book the table doesn't name is on).</summary>
    public static bool IsOn(World w, string code)
    {
        if (Override(w, code) is { } chosen) return chosen;
        var t = w.Resources.TwoDA(BooksTable);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Book").Trim().Equals(code, StringComparison.OrdinalIgnoreCase)) return t.GetInt(r, "Default", 1) != 0;
        return true;
    }

    /// <summary>Every book of fork_books.2da with its name and state, for the rules screen.</summary>
    public static List<ForkBook> All(World w)
    {
        var list = new List<ForkBook>();
        var t = w.Resources.TwoDA(BooksTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            string code = t.Get(r, "Book").Trim().ToUpperInvariant();
            if (code.Length == 0) continue;
            string cell = t.Get(r, "NameStrRef").Trim();
            string name = cell.Length == 0 ? code : int.TryParse(cell, out int strref) ? ProgressionRules.StripColors(w.Resources.TlkString(unchecked((uint)strref))) : cell.Replace('_', ' ');
            list.Add(new ForkBook(code, name.Length == 0 ? code : name, t.GetInt(r, "Default", 1) != 0, IsOn(w, code)));
        }
        return list;
    }

    static bool Open(World w, Dictionary<int, List<string>> map, int row) =>
        w.SystemReplay != null || !map.TryGetValue(row, out var books) || books.Any(b => IsOn(w, b));

    /// <summary>Whether a spell may be offered to learn: none of the books that print it is turned off, or one of them is on.</summary>
    public static bool SpellOpen(World w, int spell) => Open(w, Read(w).Spells, spell);

    /// <summary>Whether a domain may be chosen.</summary>
    public static bool DomainOpen(World w, int domain) => Open(w, Read(w).Domains, domain);

    /// <summary>The books that print a spell, for showing where it comes from.</summary>
    public static IReadOnlyList<string> BooksOfSpell(World w, int spell) => Read(w).Spells.TryGetValue(spell, out var l) ? l : [];
}
