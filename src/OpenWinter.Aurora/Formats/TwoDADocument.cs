namespace OpenWinter.Aurora.Formats;

/// <summary>One line of a <see cref="TwoDADocument"/>: its label as written and its cells ("" is an empty cell).</summary>
public sealed class TwoDARow
{
    public string Label = "";
    public List<string> Cells = new();

    public TwoDARow() { }
    public TwoDARow(string label, IEnumerable<string> cells) { Label = label; Cells = cells.ToList(); }
}

/// <summary>
/// A 2DA V2.0 table for editing: the DEFAULT line, the row labels and the order of the lines are kept, which
/// <see cref="TwoDA"/> (the table the game reads) drops. <see cref="Rows"/> is one entry per line of the file, not
/// the row number the game uses: where labels skip or repeat the two differ, and <see cref="ToTable"/> gives the
/// game's view. Not kept: spacing, and whether an empty cell was written **** or "".
/// </summary>
public sealed class TwoDADocument
{
    /// <summary>The value of the DEFAULT: line; null when the file has none.</summary>
    public string? Default;
    public List<string> Columns = new();
    public List<TwoDARow> Rows = new();
    /// <summary>The line ending <see cref="Save"/> writes: the file's own, CR LF for a new document.</summary>
    public string NewLine = "\r\n";

    /// <summary>Reads a text 2DA the way <see cref="TwoDA.Parse"/> does. A binary (V2.b) table throws.</summary>
    public static TwoDADocument Load(byte[] bytes)
    {
        var text = Bin.Text.GetString(bytes);
        if (text.StartsWith("2DA V2.b", StringComparison.Ordinal)) throw new InvalidDataException("Binary 2DA (V2.b) is not supported.");
        var d = new TwoDADocument { NewLine = text.Contains("\r\n") || !text.Contains('\n') ? "\r\n" : "\n" };
        var lines = text.Replace("\r", "").Split('\n');
        bool header = false;
        for (int i = 1; i < lines.Length; i++)
        {
            var tokens = TwoDA.Tokenize(lines[i]);
            if (tokens.Count == 0) continue;
            if (!header)
            {
                if (tokens[0].StartsWith("DEFAULT", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = lines[i].TrimStart()[7..].TrimStart();
                    if (rest.StartsWith(':')) rest = rest[1..];
                    var value = TwoDA.Tokenize(rest);
                    d.Default = value.Count > 0 ? value[0] : "";
                    continue;
                }
                d.Columns = tokens;
                header = true;
                continue;
            }
            d.Rows.Add(new TwoDARow(tokens[0], tokens.Skip(1).Select(v => v == "****" ? "" : v)));
        }
        return d;
    }

    /// <summary>
    /// The table as text, columns lined up with spaces. An empty cell is written ****, a cell with white space in
    /// quotes; a row short of cells is filled out with ****, and a row without a label gets its line number.
    /// A cell cannot hold a double quote: the format has no way to write one.
    /// </summary>
    public byte[] Save()
    {
        static string Cell(string v) => v.Length == 0 ? "****" : v.Any(char.IsWhiteSpace) ? "\"" + v + "\"" : v;
        var grid = new List<string[]>(Rows.Count + 1);
        int width = Columns.Count;
        var head = new string[width + 1];
        head[0] = "";
        for (int c = 0; c < width; c++) head[c + 1] = Cell(Columns[c]);
        grid.Add(head);
        for (int r = 0; r < Rows.Count; r++)
        {
            var row = Rows[r];
            var line = new string[Math.Max(width, row.Cells.Count) + 1];
            line[0] = row.Label.Length == 0 ? r.ToString(System.Globalization.CultureInfo.InvariantCulture) : Cell(row.Label);
            for (int c = 1; c < line.Length; c++) line[c] = Cell(c - 1 < row.Cells.Count ? row.Cells[c - 1] : "");
            grid.Add(line);
        }
        var widths = new int[grid.Max(l => l.Length)];
        foreach (var line in grid)
            for (int c = 0; c < line.Length; c++) widths[c] = Math.Max(widths[c], line[c].Length);

        var text = new System.Text.StringBuilder("2DA V2.0").Append(NewLine);
        if (Default != null) text.Append("DEFAULT: ").Append(Default.Length == 0 ? "" : Cell(Default));
        text.Append(NewLine);
        foreach (var line in grid)
        {
            for (int c = 0; c < line.Length; c++)
            {
                text.Append(line[c]);
                if (c + 1 < line.Length) text.Append(' ', widths[c] - line[c].Length + 2);
            }
            text.Append(NewLine);
        }
        return Bin.Text.GetBytes(text.ToString());
    }

    /// <summary>The table the game reads from this document: <c>TwoDA.Parse(Save())</c>.</summary>
    public TwoDA ToTable() => TwoDA.Parse(Save());

    /// <summary>Index of a column by name, case-insensitive; -1 for none.</summary>
    public int ColumnIndex(string name) => Columns.FindIndex(c => c.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds a column at <paramref name="index"/> (the end by default); every row gets <paramref name="fill"/> there.</summary>
    public void AddColumn(string name, int index = -1, string fill = "")
    {
        if (index < 0 || index > Columns.Count) index = Columns.Count;
        Columns.Insert(index, name);
        foreach (var row in Rows)
        {
            while (row.Cells.Count < index) row.Cells.Add("");
            row.Cells.Insert(index, fill);
        }
    }

    /// <summary>Removes a column and its cell in every row. False when there is no such column.</summary>
    public bool RemoveColumn(int index)
    {
        if (index < 0 || index >= Columns.Count) return false;
        Columns.RemoveAt(index);
        foreach (var row in Rows)
            if (index < row.Cells.Count) row.Cells.RemoveAt(index);
        return true;
    }

    /// <summary>Renames a column. False when there is no such column.</summary>
    public bool RenameColumn(int index, string name)
    {
        if (index < 0 || index >= Columns.Count) return false;
        Columns[index] = name;
        return true;
    }
}
