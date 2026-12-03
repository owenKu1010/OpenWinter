using System.Globalization;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;

namespace OpenWinter.Tests;

/// <summary>
/// Hand-written 2DA fixtures name rows by the number in the first column and leave the rows between out. The game
/// numbers rows by their place in the file, so a fixture is written out in full before it is read: a numbered line
/// goes to that row, empty lines fill the gap before it, and a repeated number replaces the earlier line.
/// </summary>
static class SparseRows
{
    public static byte[] Dense(byte[] bytes)
    {
        var lines = Encoding.Latin1.GetString(bytes).Replace("\r", "").Split('\n');
        var head = new List<string> { lines[0] };
        var rows = new List<string>();
        bool header = false;
        for (int i = 1; i < lines.Length; i++)
        {
            var tokens = lines[i].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (!header)
            {
                head.Add(lines[i]);
                header = tokens.Length > 0 && !tokens[0].StartsWith("DEFAULT", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (tokens.Length == 0) continue;
            if (!int.TryParse(tokens[0], out int at) || at < 0) at = rows.Count;
            while (rows.Count < at) rows.Add(rows.Count.ToString(CultureInfo.InvariantCulture));
            if (at == rows.Count) rows.Add(lines[i]);
            else rows[at] = lines[i];
        }
        return Encoding.Latin1.GetBytes(string.Join("\r\n", head.Concat(rows)) + "\r\n");
    }

    /// <summary>Writes every 2DA in a fixture source out in full.</summary>
    public static void Densify(MemorySource source)
    {
        foreach (var key in source.Keys.Where(k => k.Type == ResType.TwoDA))
            source.Set(key, Dense(source.Read(key)!));
    }
}
