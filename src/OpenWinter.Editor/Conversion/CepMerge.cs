using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Conversion;

/// <summary>A file the conversion makes for the user's <paramref name="Folder"/> ("tlk" or "hak"); the caller writes it before saving the module.</summary>
public sealed record MergedFile(string Folder, string Name, Func<byte[]> Data);

/// <summary>The hak of merged tables for one module.</summary>
/// <param name="Conflicts">Cells both sides changed in a row of the original game; the rules' value was kept.</param>
/// <param name="LostRows">Rows both sides added at the same number; the rules' row was kept and the module's is gone.</param>
public sealed record MergedHak(string Name, byte[] Data, IReadOnlyList<string> Tables, int Conflicts, int LostRows);

/// <summary>
/// Lets a module built on CEP take PRC8: its talk table and PRC8's become one, and the tables that
/// both its haks and PRC8's carry are merged into a hak that goes on top.
/// CEP and PRC8 keep to their own talk table lines (they share only 0 and 30000-30070), so the talk
/// tables merge by taking each line from whoever owns it and no reference has to be renumbered.
/// </summary>
public static class CepMerge
{
    const string TlkPlain = "owp_", TlkPack = "owx_", HakPrefix = "owm_", TlkWithPack = "owr_", TopPrefix = "owk_";
    const ushort TwoDa = 2017;
    /// <summary>The lines CEP's table has text on but PRC8 owns: the first, and the weapon descriptions the two projects share.</summary>
    const int SharedFrom = 30000, SharedTo = 30070;
    /// <summary>The same for Project Q's table: the fighting style names both carry. PRC8's own merge takes Project Q's everywhere else.</summary>
    const int PqSharedFrom = 20400, PqSharedTo = 20412;
    const string PqTlk = "projectq";

    /// <summary>The hak of CEP's tables PRC8's own merge hak stands in for.</summary>
    static readonly (string CepHak, string ReadyHak)[] Ready = [("cep2_top_2_71", "prc8_cep271_mrg")];

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>A talk table of CEP's or Project Q's, by its name; the merged table's name has room for twelve characters of it.</summary>
    public static bool IsCepTlk(string name) => Same(name, PqTlk) || (name.StartsWith("cep", StringComparison.OrdinalIgnoreCase) && name.Length <= 12);

    /// <summary>The name of the merged talk table for a CEP table, with or without the class and race pack.</summary>
    public static string TlkName(string cepTlk, bool pack) => (pack ? TlkPack : TlkPlain) + cepTlk.ToLowerInvariant();

    /// <summary>The CEP table a merged talk table was made from, or null when the name is not one of ours.</summary>
    public static string? CepOf(string tlk)
    {
        foreach (var prefix in new[] { TlkPlain, TlkPack })
            if (tlk.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && IsCepTlk(tlk[prefix.Length..])) return tlk[prefix.Length..];
        return null;
    }

    /// <summary>A hak the converter made: merged tables of a CEP module (owm_), or the pack under a PRC8 module's own tables (owk_).</summary>
    public static bool IsMergedHak(string name) =>
        name.StartsWith(HakPrefix, StringComparison.OrdinalIgnoreCase) || IsTopHak(name);

    /// <summary>The hak <see cref="BuildTopHak"/> makes.</summary>
    public static bool IsTopHak(string name) => name.StartsWith(TopPrefix, StringComparison.OrdinalIgnoreCase);

    // ---- a PRC8 module's own talk table, with the pack under it ----

    /// <summary>The name the module's own talk table takes with the pack under it, or null when the name has no room.</summary>
    public static string? WithPackName(string tlk)
    {
        string core = tlk.StartsWith("prc8_", StringComparison.OrdinalIgnoreCase) ? tlk[5..] : tlk;
        return core.Length is > 0 and <= 12 ? TlkWithPack + core.ToLowerInvariant() : null;
    }

    public static bool IsWithPack(string tlk) => tlk.StartsWith(TlkWithPack, StringComparison.OrdinalIgnoreCase);

    /// <summary>The talk table one of <see cref="WithPackName"/> was made from, if it is installed.</summary>
    public static string? WithPackOf(string tlk, Func<string, string?> findTlk)
    {
        if (!IsWithPack(tlk)) return null;
        string core = tlk[TlkWithPack.Length..];
        return new[] { "prc8_" + core, core }.FirstOrDefault(n => findTlk(n) != null);
    }

    /// <summary>
    /// The pack's talk table with every line a module's own table (<paramref name="own"/>, built on PRC8's) changed
    /// from <paramref name="prc8"/>. Where the pack changed the line too, the pack's stays (<paramref name="lost"/>).
    /// </summary>
    public static byte[] MergeUnder(byte[] pack, byte[] own, byte[] prc8, out int lost)
    {
        if (!IsTlk(pack) || !IsTlk(own) || !IsTlk(prc8)) throw new InvalidDataException("not a talk table");
        long nPack = Count(pack), nOwn = Count(own), nPrc8 = Count(prc8);
        int dropped = 0;
        var result = Build(pack, Math.Max(nPack, nOwn), i =>
        {
            bool packChanged = !SameLine(pack, nPack, prc8, nPrc8, i);
            bool ownChanged = i < nOwn && Used(own, i) && !SameLine(own, nOwn, prc8, nPrc8, i);
            if (packChanged && ownChanged && !SameLine(own, nOwn, pack, nPack, i)) dropped++;
            return ownChanged && !packChanged ? own : i < nPack ? pack : null;
        });
        lost = dropped;
        return result;
    }

    static long Count(byte[] t) => Math.Min(U32(t, 12), (t.Length - TlkHeader) / TlkEntry);

    /// <summary>The line's text and sound, empty past the end.</summary>
    static (ReadOnlyMemory<byte> Sound, ReadOnlyMemory<byte> Text) Line(byte[] t, long count, long i)
    {
        if (i >= count) return (default, default);
        long e = TlkHeader + i * TlkEntry;
        long at = U32(t, 16) + U32(t, e + 28), size = U32(t, e + 32);
        if (at + size > t.Length) size = 0;
        var sound = t.AsMemory((int)e + 4, 16);
        int end = sound.Span.IndexOf((byte)0);
        return (end < 0 ? sound : sound[..end], t.AsMemory((int)at, (int)size));
    }

    static bool SameLine(byte[] a, long na, byte[] b, long nb, long i)
    {
        var (sa, ta) = Line(a, na, i);
        var (sb, tb) = Line(b, nb, i);
        return sa.Span.SequenceEqual(sb.Span) && ta.Span.SequenceEqual(tb.Span);
    }

    // ---- talk table ----

    const int TlkHeader = 20, TlkEntry = 40;

    static bool IsTlk(byte[] t) => t.Length >= TlkHeader && t[0] == 'T' && t[1] == 'L' && t[2] == 'K';
    static uint U32(byte[] b, long at) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan((int)at, 4));

    /// <summary>
    /// <paramref name="ours"/> (PRC8's table, or the pack's) with every line CEP's (or, by <paramref name="name"/>, Project Q's) table has text or a sound on,
    /// except the lines PRC8 owns. Entries are copied as they are, bytes and all.
    /// </summary>
    public static byte[] MergeTlk(byte[] ours, byte[] cep, string name = "cep")
    {
        var (from, to) = Same(name, PqTlk) ? (PqSharedFrom, PqSharedTo) : (SharedFrom, SharedTo);
        if (!IsTlk(ours) || !IsTlk(cep)) throw new InvalidDataException("not a talk table");
        long oursCount = Count(ours), cepCount = Count(cep);
        return Build(ours, Math.Max(oursCount, cepCount), i =>
            i < cepCount && i != 0 && (i < from || i > to) && Used(cep, i) ? cep
            : i < oursCount ? ours
            : i < cepCount && Used(cep, i) ? cep : null);
    }

    /// <summary>A talk table of <paramref name="count"/> lines, each copied whole from the table <paramref name="pick"/> gives (null: empty).</summary>
    static byte[] Build(byte[] header, long count, Func<long, byte[]?> pick)
    {
        var entries = new byte[count * TlkEntry];
        using var strings = new MemoryStream(header.Length);
        for (long i = 0; i < count; i++)
        {
            byte[]? from = pick(i);
            if (from == null) continue;
            var entry = entries.AsSpan((int)(i * TlkEntry), TlkEntry);
            from.AsSpan((int)(TlkHeader + i * TlkEntry), TlkEntry).CopyTo(entry);
            long at = U32(from, 16) + U32(from, TlkHeader + i * TlkEntry + 28), size = U32(from, TlkHeader + i * TlkEntry + 32);
            if (size == 0 || at + size > from.Length) size = 0;
            BinaryPrimitives.WriteUInt32LittleEndian(entry[28..], size == 0 ? 0 : (uint)strings.Position);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[32..], (uint)size);
            if (size > 0) strings.Write(from, (int)at, (int)size);
        }
        var result = new byte[TlkHeader + entries.Length + strings.Length];
        header.AsSpan(0, 12).CopyTo(result);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(12), (uint)count);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(16), (uint)(TlkHeader + entries.Length));
        entries.CopyTo(result, TlkHeader);
        strings.GetBuffer().AsSpan(0, (int)strings.Length).CopyTo(result.AsSpan(TlkHeader + entries.Length));
        return result;
    }

    /// <summary>The line has text or names a sound.</summary>
    static bool Used(byte[] t, long index)
    {
        long e = TlkHeader + index * TlkEntry;
        return U32(t, e + 32) > 0 || t[e + 4] != 0;
    }

    // ---- tables ----

    const string Blank = "****";

    sealed class Table
    {
        public string? Default;
        public List<string> Columns = new();
        /// <summary>One array per row, a cell per column; the row number is not kept.</summary>
        public List<string[]> Rows = new();
        Dictionary<string, int>? _index;

        public int Column(string name)
        {
            if (_index == null)
            {
                _index = new(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < Columns.Count; i++) _index.TryAdd(Columns[i], i);
            }
            return _index.TryGetValue(name, out int at) ? at : -1;
        }
    }

    static List<string> Tokens(string line)
    {
        var tokens = new List<string>();
        int i = 0;
        while (i < line.Length)
        {
            if (char.IsWhiteSpace(line[i])) { i++; continue; }
            int start;
            if (line[i] == '"')
            {
                start = ++i;
                while (i < line.Length && line[i] != '"') i++;
                tokens.Add(line[start..i]);
                i++;
                continue;
            }
            start = i;
            while (i < line.Length && !char.IsWhiteSpace(line[i])) i++;
            tokens.Add(line[start..i]);
        }
        return tokens;
    }

    static Table Parse(byte[] data)
    {
        var table = new Table();
        var lines = Encoding.Latin1.GetString(data).Split('\n');
        int at = 1;
        for (; at < lines.Length; at++)
        {
            string line = lines[at].Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("DEFAULT:", StringComparison.OrdinalIgnoreCase)) { table.Default = line; continue; }
            break;
        }
        if (at >= lines.Length) return table;
        table.Columns = Tokens(lines[at]);
        for (at++; at < lines.Length; at++)
        {
            var cells = Tokens(lines[at]);
            if (cells.Count == 0) continue;
            var row = new string[table.Columns.Count];
            for (int c = 0; c < row.Length; c++)
                row[c] = c + 1 < cells.Count && cells[c + 1].Length > 0 ? cells[c + 1] : Blank;
            table.Rows.Add(row);
        }
        return table;
    }

    static byte[] Write(Table table)
    {
        var text = new StringBuilder("2DA V2.0\r\n");
        text.Append(table.Default).Append("\r\n");
        static string Cell(string s) => s.Length == 0 ? Blank : s.Any(char.IsWhiteSpace) ? "\"" + s + "\"" : s;
        text.Append("   ");
        foreach (var c in table.Columns) text.Append(' ').Append(Cell(c));
        text.Append("\r\n");
        for (int i = 0; i < table.Rows.Count; i++)
        {
            text.Append(i);
            foreach (var cell in table.Rows[i]) text.Append(' ').Append(Cell(cell));
            text.Append("\r\n");
        }
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>
    /// Nothing but the label is filled in (a lone 0 counts as nothing): a row kept only to hold its number.
    /// With no label either, flags left at 1 count as nothing too (PRC8's reserved feats keep ReqAction at 1).
    /// </summary>
    static bool Placeholder(string[] row, int label, bool labelled)
    {
        bool unnamed = labelled && row[label] == Blank;
        for (int i = 0; i < row.Length; i++)
            if (i != label && row[i] != Blank && row[i] != "0" && !(unnamed && row[i] == "1")) return false;
        return true;
    }

    /// <summary>A list whose row numbers nobody refers to: the feats a class or race has, what a class requires.</summary>
    public static bool IsList(string table) =>
        new[] { "cls_feat_", "race_feat_", "cls_pres_" }.Any(p => table.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A list (<see cref="IsList"/>) of both sides: the rules' rows as they are, then what the module added to
    /// the game's list and the rules do not have, wherever it stood. A feat (or requirement) both have is the
    /// rules' row, unless only the module changed it.
    /// </summary>
    public static byte[] MergeList(byte[] baseTable, byte[] module, byte[] rules, out int conflicts)
    {
        conflicts = 0;
        Table b = Parse(baseTable), m = Parse(module), r = Parse(rules);
        int width = r.Columns.Count, feat = r.Column("FeatIndex");
        bool Label(int c) => c == r.Column("FeatLabel") || c == r.Column("Label");
        string[] Wide(Table t, string[] row) => r.Columns.Select(c => t.Column(c) is >= 0 and var at ? row[at] : Blank).ToArray();
        string Data(string[] row) => string.Join('\t', row.Where((_, c) => !Label(c)));
        string Key(string[] row) => feat >= 0 ? row[feat] : Data(row);
        Dictionary<string, (string[] Row, int At)> Index(Table t)
        {
            var index = new Dictionary<string, (string[], int)>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < t.Rows.Count; i++)
            {
                var row = Wide(t, t.Rows[i]);
                index.TryAdd(Key(row), (row, i));
            }
            return index;
        }
        var start = Index(b);
        var ours = Index(r);
        var merged = new Table { Default = r.Default ?? m.Default };
        merged.Columns.AddRange(r.Columns);
        merged.Rows.AddRange(r.Rows);
        foreach (var (key, (row, _)) in Index(m))
        {
            if (row.Where((_, c) => !Label(c)).All(c => c == Blank) || (feat >= 0 && row[feat] == Blank)) continue;
            bool was = start.TryGetValue(key, out var before);
            if (was && Data(before.Row) == Data(row)) continue;
            if (!ours.TryGetValue(key, out var own))
            {
                // One the game has and the rules took out stays out.
                if (!was) merged.Rows.Add(row);
                continue;
            }
            if (Data(own.Row) == Data(row)) continue;
            if (was && Data(before.Row) == Data(own.Row)) merged.Rows[own.At] = row;
            else conflicts++;
        }
        return Write(merged);
    }

    /// <summary>
    /// The module's table and the rules' table as one, both having started from <paramref name="baseTable"/>
    /// (null: the table is not in what they started from). In a row the base has, each cell is whoever changed it;
    /// where both did, the rules' value stays. A row past the base that both filled differently is the rules' row.
    /// </summary>
    public static byte[] MergeTable(byte[]? baseTable, byte[] module, byte[] rules, out int conflicts, out int lostRows)
    {
        conflicts = lostRows = 0;
        Table? b = baseTable == null ? null : Parse(baseTable);
        Table m = Parse(module), r = Parse(rules);
        var merged = new Table { Default = r.Default ?? m.Default };
        merged.Columns.AddRange(r.Columns);
        foreach (var c in m.Columns)
            if (r.Column(c) < 0 && !merged.Columns.Contains(c, StringComparer.OrdinalIgnoreCase)) merged.Columns.Add(c);
        int width = merged.Columns.Count;
        int[] inM = new int[width], inR = new int[width], inB = new int[width];
        for (int c = 0; c < width; c++)
        {
            inM[c] = m.Column(merged.Columns[c]);
            inR[c] = r.Column(merged.Columns[c]);
            inB[c] = b?.Column(merged.Columns[c]) ?? -1;
        }
        string[] Spread(string[] row, int[] map)
        {
            var wide = new string[width];
            for (int c = 0; c < width; c++) wide[c] = map[c] >= 0 ? row[map[c]] : Blank;
            return wide;
        }

        int label = merged.Columns.FindIndex(c => c.Equals("Label", StringComparison.OrdinalIgnoreCase));
        bool labelled = label >= 0;
        if (label < 0) label = 0;
        int count = Math.Max(m.Rows.Count, r.Rows.Count);
        for (int i = 0; i < count; i++)
        {
            if (i >= m.Rows.Count) { merged.Rows.Add(Spread(r.Rows[i], inR)); continue; }
            if (i >= r.Rows.Count) { merged.Rows.Add(Spread(m.Rows[i], inM)); continue; }
            string[] mine = m.Rows[i], theirs = r.Rows[i];
            if (b != null && i < b.Rows.Count)
            {
                var row = new string[width];
                for (int c = 0; c < width; c++)
                {
                    string z = inB[c] >= 0 ? b.Rows[i][inB[c]] : Blank;
                    string? x = inM[c] >= 0 ? mine[inM[c]] : null, y = inR[c] >= 0 ? theirs[inR[c]] : null;
                    if (x == null) row[c] = y ?? Blank;
                    else if (y == null || x == y || y == z) row[c] = x;
                    else
                    {
                        row[c] = y;
                        if (x != z) conflicts++;
                    }
                }
                merged.Rows.Add(row);
                continue;
            }
            string[] wideM = Spread(mine, inM), wideR = Spread(theirs, inR);
            if (Placeholder(wideR, label, labelled) && !Placeholder(wideM, label, labelled)) merged.Rows.Add(wideM);
            else
            {
                if (!Placeholder(wideM, label, labelled) && !wideM.AsSpan().SequenceEqual(wideR)) lostRows++;
                merged.Rows.Add(wideR);
            }
        }
        return Write(merged);
    }

    /// <summary>How many different rows the first table has that the second has nowhere.</summary>
    static int OnlyIn(byte[] table, byte[] other)
    {
        HashSet<string> Rows(byte[] t)
        {
            var parsed = Parse(t);
            int feat = parsed.Column("FeatIndex");
            return parsed.Rows.Select(r => feat >= 0 ? r[feat] : string.Join('\t', r)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        var rows = Rows(table);
        rows.ExceptWith(Rows(other));
        rows.Remove(Blank);
        return rows.Count;
    }

    // ---- the hak of merged tables ----

    /// <summary>The module's haks that are its own: not PRC8's, not the pack's, not a hak of merged tables.</summary>
    public static List<string> OwnHaks(IEnumerable<string> haks) => haks
        .Where(h => !Prc8Install.Haks.Contains(h, StringComparer.OrdinalIgnoreCase) && !Same(h, PackSwap.PackHak) && !IsMergedHak(h))
        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// Merges every table that one of the module's own haks and the rules (PRC8's haks, with the pack's in place
    /// of the rules hak when <paramref name="pack"/>) both carry. Null when there is none, or when a table needs
    /// the original game's version and <paramref name="baseTable"/> cannot give any (<paramref name="lacking"/>).
    /// Where PRC8 ships its own merge for the module's CEP haks, that merge is the module's side and PRC8's table
    /// the starting point; the CEP tables PRC8's merge leaves out stay PRC8's.
    /// </summary>
    public static MergedHak? BuildHak(IReadOnlyList<string> ownHaks, bool pack, Func<string, string?> findHak, Func<string, byte[]?>? baseTable, out bool lacking)
    {
        lacking = false;
        var open = new Dictionary<string, ErfArchive?>(StringComparer.OrdinalIgnoreCase);
        ErfArchive? Hak(string name)
        {
            if (!open.TryGetValue(name, out var hak)) open[name] = hak = findHak(name) is { } path ? ErfArchive.Open(path) : null;
            return hak;
        }
        byte[]? From(IEnumerable<string> haks, string table)
        {
            foreach (var h in haks)
                if (Hak(h) is { } hak && hak.Find(table, TwoDa) is { } item) return hak.Read(item);
            return null;
        }
        try
        {
            var plain = Prc8Install.Haks;
            var rules = pack ? plain.Select(h => Same(h, PackSwap.BaseHak) ? PackSwap.PackHak : h).ToArray() : plain;
            string? ready = null, readyFor = null;
            foreach (var (cepHak, readyHak) in Ready)
                if (ownHaks.Contains(cepHak, StringComparer.OrdinalIgnoreCase) && Hak(readyHak) != null) (readyFor, ready) = (cepHak, readyHak);

            // Each table the module's haks carry, from the first hak that has it.
            var theirs = new List<(string Table, string Hak)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in ownHaks)
            {
                if (Hak(h) is not { } hak) continue;
                foreach (var item in hak.Items.Where(i => i.Type == TwoDa))
                    if (seen.Add(item.Name)) theirs.Add((item.Name.ToLowerInvariant(), h));
            }

            var result = ErfArchive.FromBytes(EmptyHak());
            var tables = new List<string>();
            int conflicts = 0, lost = 0;
            foreach (var (table, from) in theirs.OrderBy(t => t.Table, StringComparer.Ordinal))
            {
                if (From(rules, table) is not { } rule) continue;
                byte[]? start, module;
                if (ready != null && from.StartsWith("cep", StringComparison.OrdinalIgnoreCase))
                {
                    if (Hak(ready)!.Find(table, TwoDa) is not { } item) continue;
                    module = Hak(ready)!.Read(item);
                    start = From(plain, table);
                }
                else
                {
                    module = From([from], table);
                    if (baseTable == null) { lacking = true; return null; }
                    start = baseTable(table);
                }
                if (module == null || module.AsSpan().SequenceEqual(rule)) continue;
                int c, l = 0;
                if (!IsList(table)) result.Add(table, TwoDa, MergeTable(start, module, rule, out c, out l));
                else if (start != null) result.Add(table, TwoDa, MergeList(start, module, rule, out c));
                else
                {
                    // Not a list of the game's: both made a race or class of this name, and the rules' is the one in play.
                    lost += OnlyIn(module, rule);
                    continue;
                }
                tables.Add(table);
                conflicts += c;
                lost += l;
            }
            if (tables.Count == 0) return null;
            using var bytes = new MemoryStream();
            result.WriteTo(bytes, rebuild: true);
            string key = (pack ? "pack|" : "prc8|") + string.Join("|", ownHaks.Select(h => h.ToLowerInvariant()));
            string name = HakPrefix + System.Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)), 0, 6).ToLowerInvariant();
            return new MergedHak(name, bytes.ToArray(), tables, conflicts, lost);
        }
        finally
        {
            foreach (var hak in open.Values) hak?.Dispose();
        }
    }

    /// <summary>
    /// Turning the pack on in a PRC8 module whose haks <paramref name="above"/> its rules hak carry tables the pack
    /// changed: each such table as the game shows it now (from the first of those haks) merged with the pack's,
    /// PRC8's own table being where both started. Null when none of them carries such a table.
    /// </summary>
    public static MergedHak? BuildTopHak(IReadOnlyList<string> above, Func<string, string?> findHak)
    {
        var open = new Dictionary<string, ErfArchive?>(StringComparer.OrdinalIgnoreCase);
        ErfArchive? Hak(string name)
        {
            if (!open.TryGetValue(name, out var hak)) open[name] = hak = findHak(name) is { } path ? ErfArchive.Open(path) : null;
            return hak;
        }
        byte[]? From(IEnumerable<string> haks, string table)
        {
            foreach (var h in haks)
                if (Hak(h) is { } hak && hak.Find(table, TwoDa) is { } item) return hak.Read(item);
            return null;
        }
        try
        {
            var plain = Prc8Install.Haks;
            var rules = plain.Select(h => Same(h, PackSwap.BaseHak) ? PackSwap.PackHak : h).ToArray();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = ErfArchive.FromBytes(EmptyHak());
            var tables = new List<string>();
            int conflicts = 0, lost = 0;
            foreach (var h in above)
            {
                if (Hak(h) is not { } hak) continue;
                foreach (var item in hak.Items.Where(i => i.Type == TwoDa).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
                {
                    string table = item.Name.ToLowerInvariant();
                    if (!seen.Add(table) || From(rules, table) is not { } rule) continue;
                    byte[]? start = From(plain, table);
                    if (start != null && start.AsSpan().SequenceEqual(rule)) continue;
                    byte[] now = hak.Read(item);
                    if (now.AsSpan().SequenceEqual(rule)) continue;
                    int c, l = 0;
                    if (IsList(table) && start != null) result.Add(table, TwoDa, MergeList(start, now, rule, out c));
                    else result.Add(table, TwoDa, MergeTable(start, now, rule, out c, out l));
                    tables.Add(table);
                    conflicts += c;
                    lost += l;
                }
            }
            if (tables.Count == 0) return null;
            using var bytes = new MemoryStream();
            result.WriteTo(bytes, rebuild: true);
            string key = "top|" + string.Join("|", above.Select(h => h.ToLowerInvariant()));
            string name = TopPrefix + System.Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)), 0, 6).ToLowerInvariant();
            tables.Sort(StringComparer.Ordinal);
            return new MergedHak(name, bytes.ToArray(), tables, conflicts, lost);
        }
        finally
        {
            foreach (var hak in open.Values) hak?.Dispose();
        }
    }

    static byte[] EmptyHak()
    {
        var header = new byte[160];
        Encoding.Latin1.GetBytes("HAK V1.0").CopyTo(header, 0);
        foreach (int at in new[] { 20, 24, 28 }) BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(at), 160);
        return header;
    }

    // ---- into the module ----

    /// <summary>
    /// Points the module at the merged talk table and puts the hak of merged tables on top of its hak list,
    /// in place of an earlier one (<paramref name="haks"/> false leaves the hak list alone). Returns what changed, one line each; the caller saves.
    /// </summary>
    public static List<string> Apply(ModuleFile module, string? tlk, string? hak, bool haks = true)
    {
        var root = Prc8Install.Root(module);
        var changes = new List<string>();
        if (tlk != null)
        {
            string now = Encoding.Latin1.GetString(root.GetRaw("Mod_CustomTlk") ?? []).TrimEnd('\0', ' ');
            if (!Same(now, tlk))
            {
                root.Set("Mod_CustomTlk", GffType.String, Encoding.Latin1.GetBytes(tlk));
                changes.Add($"{(now.Length == 0 ? "(none)" : now + ".tlk")} -> {tlk}.tlk");
            }
        }
        if (!haks) return changes;
        var old = Prc8Install.HakNames(root);
        var names = old.Where(h => !IsMergedHak(h)).ToList();
        if (hak != null) names.Insert(0, hak);
        if (!names.SequenceEqual(old, StringComparer.OrdinalIgnoreCase))
        {
            var list = new List<GffStruct>();
            foreach (var h in names)
            {
                var entry = new GffStruct { Id = 8 };
                entry.Set("Mod_Hak", GffType.String, Encoding.Latin1.GetBytes(h));
                list.Add(entry);
            }
            root.Set("Mod_HakList", GffType.List, list);
            if (root.Find("Mod_Hak") is { } single) root.Fields.Remove(single);
            foreach (var gone in old.Where(IsMergedHak).Where(h => !Same(h, hak ?? ""))) changes.Add($"hak: -{gone}");
            if (hak != null && !old.Contains(hak, StringComparer.OrdinalIgnoreCase)) changes.Add($"hak: +{hak}");
        }
        return changes;
    }
}
