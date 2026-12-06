namespace OpenWinter.Aurora.Formats;

/// <summary>
/// 2DA V2.0 text table. Empty cells ("****") read back as "". As in the original, a row's number is its place in the
/// file: the first column of a line is a label for people and is not read, so tables that repeat or skip labels (CCOH
/// marks every comment line "0") keep all their rows.
/// </summary>
public sealed class TwoDA
{
    public static readonly TwoDA Empty = new();

    public string[] Columns { get; private set; } = Array.Empty<string>();
    readonly Dictionary<string, int> _colIndex = new(StringComparer.OrdinalIgnoreCase);
    readonly List<string[]> _rows = new();

    public int RowCount => _rows.Count;

    public static TwoDA Parse(byte[] buf)
    {
        var t = new TwoDA();
        var lines = Bin.Text.GetString(buf).Replace("\r", "").Split('\n');
        bool header = false;
        for (int i = 1; i < lines.Length; i++)
        {
            var tokens = Tokenize(lines[i]);
            if (tokens.Count == 0) continue;
            if (!header)
            {
                if (tokens[0].StartsWith("DEFAULT", StringComparison.OrdinalIgnoreCase)) continue;
                t.Columns = tokens.ToArray();
                for (int c = 0; c < tokens.Count; c++) t._colIndex.TryAdd(tokens[c], c);
                header = true;
                continue;
            }
            var row = new string[t.Columns.Length];
            for (int c = 0; c < row.Length; c++)
            {
                var v = c + 1 < tokens.Count ? tokens[c + 1] : "";
                row[c] = v == "****" ? "" : v;
            }
            t._rows.Add(row);
        }
        return t;
    }

    /// <summary>
    /// <paramref name="ours"/> as text, with rows <paramref name="from"/>–<paramref name="to"/> of
    /// <paramref name="theirs"/> written into the rows that are blank here (matched column by name). A row we use is
    /// never replaced. The first column is the row's label: blank means unused. With <paramref name="toRow"/> the rows go
    /// to the blank rows from that number on instead of the same numbers (request 337); <paramref name="map"/> rewrites
    /// the values of the named columns on the way (progfx references); <paramref name="taken"/> lists (their row, our row)
    /// of what was written.
    /// </summary>
    public static byte[] Graft(TwoDA ours, TwoDA theirs, int from, int to, int toRow = -1, Dictionary<string, Func<string, string>>? map = null, List<(int From, int To)>? taken = null)
    {
        int shift = toRow < 0 ? 0 : toRow - from;
        var put = new Dictionary<int, string[]>();
        for (int src = from; src <= to && src < theirs.RowCount; src++)
        {
            int dst = src + shift;
            if (dst < 0 || (dst < ours.RowCount && ours.Get(dst, 0).Length > 0) || theirs.Get(src, ours.Columns[0]).Length == 0) continue;
            var cells = new string[ours.Columns.Length];
            for (int c = 0; c < cells.Length; c++)
            {
                var v = theirs.Get(src, ours.Columns[c]);
                cells[c] = map != null && map.TryGetValue(ours.Columns[c], out var f) ? f(v) : v;
            }
            put[dst] = cells;
            taken?.Add((src, dst));
        }
        return Write(ours, put);
    }

    /// <summary>
    /// <paramref name="ours"/> with the blank rows <paramref name="from"/>–<paramref name="to"/> made copies of its own row
    /// <paramref name="source"/> (request 337: what goes there when the pack is missing).
    /// </summary>
    public static byte[] Fill(TwoDA ours, int from, int to, int source)
    {
        var put = new Dictionary<int, string[]>();
        if (source >= 0 && source < ours.RowCount && ours.Get(source, 0).Length > 0)
            for (int r = from; r <= to; r++)
                if (r >= ours.RowCount || ours.Get(r, 0).Length == 0)
                    put[r] = Enumerable.Range(0, ours.Columns.Length).Select(c => ours.Get(source, c)).ToArray();
        return Write(ours, put);
    }

    /// <summary>The first row of <paramref name="ours"/> whose label is blank, or the row after the last.</summary>
    public int FreeRow(ISet<int> except)
    {
        for (int r = 0; r < RowCount; r++) if (Get(r, 0).Length == 0 && !except.Contains(r)) return r;
        int next = RowCount; while (except.Contains(next)) next++;
        return next;
    }

    static byte[] Write(TwoDA ours, Dictionary<int, string[]> put)
    {
        var text = new System.Text.StringBuilder("2DA V2.0\n\n").AppendJoin(' ', ours.Columns).Append('\n');
        int rows = Math.Max(ours.RowCount, put.Count == 0 ? 0 : put.Keys.Max() + 1);
        for (int r = 0; r < rows; r++)
        {
            text.Append(r);
            for (int c = 0; c < ours.Columns.Length; c++)
            {
                var v = put.TryGetValue(r, out var cells) ? cells[c] : ours.Get(r, c);
                text.Append(' ').Append(v.Length == 0 ? "****" : v.Any(char.IsWhiteSpace) ? "\"" + v + "\"" : v);
            }
            text.Append('\n');
        }
        return Bin.Text.GetBytes(text.ToString());
    }

    public int ColumnIndex(string column) => _colIndex.TryGetValue(column, out int c) ? c : -1;

    public string Get(int row, string column)
    {
        int c = ColumnIndex(column);
        return Get(row, c);
    }

    public string Get(int row, int column)
    {
        if (row < 0 || row >= _rows.Count || column < 0) return "";
        var r = _rows[row];
        return column < r.Length ? r[column] ?? "" : "";
    }

    public int GetInt(int row, string column, int fallback = 0)
    {
        var v = Get(row, column);
        if (v.Length == 0) return fallback;
        if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && int.TryParse(v[2..], System.Globalization.NumberStyles.HexNumber, null, out int h)) return h;
        return int.TryParse(v, out int i) ? i : float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? (int)f : fallback;
    }

    public float GetFloat(int row, string column, float fallback = 0f)
    {
        var v = Get(row, column);
        return float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : fallback;
    }

    public bool IsEmpty(int row, string column) => Get(row, column).Length == 0;

    /// <summary>First row whose column equals the value (case-insensitive), or -1.</summary>
    public int Find(string column, string value)
    {
        int c = ColumnIndex(column);
        if (c < 0) return -1;
        for (int r = 0; r < _rows.Count; r++)
            if (string.Equals(Get(r, c), value, StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    internal static List<string> Tokenize(string line)
    {
        var tokens = new List<string>();
        int i = 0, n = line.Length;
        while (i < n)
        {
            while (i < n && char.IsWhiteSpace(line[i])) i++;
            if (i >= n) break;
            if (line[i] == '"')
            {
                int end = line.IndexOf('"', i + 1);
                if (end < 0) end = n;
                tokens.Add(line.Substring(i + 1, end - i - 1));
                i = end + 1;
            }
            else
            {
                int start = i;
                while (i < n && !char.IsWhiteSpace(line[i])) i++;
                tokens.Add(line[start..i]);
            }
        }
        return tokens;
    }
}
