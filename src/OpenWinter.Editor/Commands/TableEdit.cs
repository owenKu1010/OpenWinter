using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// A 2DA table as text (the "2DA V2.0" format its public description gives): column names,
/// and rows of cells in row order. A cell the file leaves blank ("****") is "". A row's
/// label is its place in the list.
/// </summary>
public sealed class TableText
{
    public const string Blank = "****";
    public string Default = "";
    public List<string> Columns = [];
    public List<string[]> Rows = [];

    public static TableText Parse(byte[] data)
    {
        var t = new TableText();
        var lines = Encoding.Latin1.GetString(data).Replace("\r", "").Split('\n');
        bool header = false;
        for (int i = 1; i < lines.Length; i++)
        {
            var tokens = Tokens(lines[i]);
            if (tokens.Count == 0) continue;
            if (!header)
            {
                if (tokens[0].StartsWith("DEFAULT", StringComparison.OrdinalIgnoreCase)) { t.Default = lines[i].Trim(); continue; }
                t.Columns = tokens;
                header = true;
                continue;
            }
            if (!int.TryParse(tokens[0], out int index) || index < 0 || index > 1 << 20) index = t.Rows.Count;
            var row = new string[t.Columns.Count];
            for (int c = 0; c < row.Length; c++)
            {
                string v = c + 1 < tokens.Count ? tokens[c + 1] : "";
                row[c] = v == Blank ? "" : v;
            }
            while (t.Rows.Count < index) t.Rows.Add(new string[t.Columns.Count].Select(_ => "").ToArray());
            if (index == t.Rows.Count) t.Rows.Add(row);
            else t.Rows[index] = row;
        }
        return t;
    }

    static List<string> Tokens(string line)
    {
        var list = new List<string>();
        int i = 0;
        while (i < line.Length)
        {
            if (char.IsWhiteSpace(line[i])) { i++; continue; }
            if (line[i] == '"')
            {
                int end = line.IndexOf('"', i + 1);
                if (end < 0) end = line.Length;
                list.Add(line[(i + 1)..end]);
                i = end + 1;
                continue;
            }
            int start = i;
            while (i < line.Length && !char.IsWhiteSpace(line[i])) i++;
            list.Add(line[start..i]);
        }
        return list;
    }

    static string Cell(string v) => v.Length == 0 ? Blank : v.Any(char.IsWhiteSpace) ? "\"" + v + "\"" : v;

    /// <summary>The table as a file: columns lined up, blank cells as "****", cells with spaces quoted.</summary>
    public byte[] Write()
    {
        int cols = Columns.Count;
        var widths = new int[cols + 1];
        widths[0] = Rows.Count.ToString().Length;
        for (int c = 0; c < cols; c++) widths[c + 1] = Columns[c].Length;
        foreach (var row in Rows)
            for (int c = 0; c < cols; c++) widths[c + 1] = Math.Max(widths[c + 1], Cell(c < row.Length ? row[c] : "").Length);
        var sb = new StringBuilder("2DA V2.0\r\n").Append(Default).Append("\r\n");
        sb.Append(new string(' ', widths[0]));
        for (int c = 0; c < cols; c++) sb.Append(' ').Append(Columns[c].PadRight(widths[c + 1]));
        sb.Length = sb.ToString().TrimEnd().Length;
        sb.Append("\r\n");
        for (int r = 0; r < Rows.Count; r++)
        {
            var line = new StringBuilder(r.ToString().PadRight(widths[0]));
            for (int c = 0; c < cols; c++) line.Append(' ').Append(Cell(c < Rows[r].Length ? Rows[r][c] : "").PadRight(widths[c + 1]));
            sb.Append(line.ToString().TrimEnd()).Append("\r\n");
        }
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    public TableText Clone() => new() { Default = Default, Columns = [.. Columns], Rows = Rows.Select(r => (string[])r.Clone()).ToList() };
}

/// <summary>Changes of a 2DA kept in the module. Each change writes the whole table anew, so Undo gives the file of before back.</summary>
public static class TableEdit
{
    public const ushort TwoDa = 2017;

    /// <summary>A cell text the file can hold: no quote and no line break; spaces are kept by quoting.</summary>
    public static bool Fits(string text) => !text.Contains('"') && !text.Contains('\n') && !text.Contains('\r') && text.All(c => c < 0x100);

    static IEditCommand Write(ModuleFile module, string name, TableText t, string label) => new SetResourceCommand(module, name, TwoDa, t.Write(), label);

    /// <summary>Null when the cell holds this already. Throws <see cref="ArgumentException"/> for a text the file cannot hold.</summary>
    public static IEditCommand? SetCell(ModuleFile module, string name, TableText table, int row, int column, string text, string label)
    {
        text = text.Trim();
        if (text == TableText.Blank) text = "";
        if (!Fits(text)) throw new ArgumentException(text);
        if (table.Rows[row][column] == text) return null;
        var t = table.Clone();
        t.Rows[row][column] = text;
        return Write(module, name, t, label);
    }

    /// <summary>A row after the others: a copy of row <paramref name="like"/>, or blank when it is -1.</summary>
    public static IEditCommand AddRow(ModuleFile module, string name, TableText table, int like, string label)
    {
        var t = table.Clone();
        t.Rows.Add(like >= 0 && like < t.Rows.Count ? (string[])t.Rows[like].Clone() : t.Columns.Select(_ => "").ToArray());
        return Write(module, name, t, label);
    }

    /// <summary>Takes the last row away; other rows cannot go, as files name rows by their place. Null when the table has no rows.</summary>
    public static IEditCommand? RemoveLastRow(ModuleFile module, string name, TableText table, string label)
    {
        if (table.Rows.Count == 0) return null;
        var t = table.Clone();
        t.Rows.RemoveAt(t.Rows.Count - 1);
        return Write(module, name, t, label);
    }

    /// <summary>A column after the others, blank in every row. Null when the name is taken or not one word.</summary>
    public static IEditCommand? AddColumn(ModuleFile module, string name, TableText table, string column, string label)
    {
        if (column.Length == 0 || column.Any(char.IsWhiteSpace) || !Fits(column) || table.Columns.Any(c => c.Equals(column, StringComparison.OrdinalIgnoreCase))) return null;
        var t = table.Clone();
        t.Columns.Add(column);
        for (int r = 0; r < t.Rows.Count; r++) t.Rows[r] = [.. t.Rows[r], ""];
        return Write(module, name, t, label);
    }

    /// <summary>Takes a column away from every row. Null when there is no such column, or it is the last one.</summary>
    public static IEditCommand? RemoveColumn(ModuleFile module, string name, TableText table, int column, string label)
    {
        if (column < 0 || column >= table.Columns.Count || table.Columns.Count < 2) return null;
        var t = table.Clone();
        t.Columns.RemoveAt(column);
        for (int r = 0; r < t.Rows.Count; r++) t.Rows[r] = t.Rows[r].Where((_, c) => c != column).ToArray();
        return Write(module, name, t, label);
    }

    /// <summary>Another name for a column. Null when the name is taken, not one word, or the same.</summary>
    public static IEditCommand? RenameColumn(ModuleFile module, string name, TableText table, int column, string newName, string label)
    {
        if (column < 0 || column >= table.Columns.Count || newName.Length == 0 || newName.Any(char.IsWhiteSpace) || !Fits(newName)) return null;
        if (table.Columns.Where((_, c) => c != column).Any(c => c.Equals(newName, StringComparison.OrdinalIgnoreCase)) || table.Columns[column] == newName) return null;
        var t = table.Clone();
        t.Columns[column] = newName;
        return Write(module, name, t, label);
    }
}
