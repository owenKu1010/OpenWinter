using System.Globalization;
using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 140: an EffectAreaOfEffect sized by the script instead of its fixed vfx_persistent.2da row (PHB 3.5 each
/// spell's Area: spike stones one 20-ft. square per level, mass invisibility's 180-ft. spread). The size rides on the
/// effect's fourth string, "OW_SHAPE:C|radius", "OW_SHAPE:R|length|width" or "OW_SHAPE:G|cell|x,y;x,y…" (a set of
/// cell-sized squares, x along the facing and y across it, in cells from the centre). Metres. The classic rules keep
/// the table's size.
/// </summary>
public static class ForkAreaShapes
{
    public const string Mark = "OW_SHAPE:";
    public const int Circle = 1, Rectangle = 2, Cells = 3;

    /// <summary>
    /// Marks the area-of-effect parts of <paramref name="e"/> with the size; null when the size is no good
    /// (no positive size, or no cell for a set of cells).
    /// </summary>
    public static Effect? Shape(Effect e, int shape, float a, float b, string cells)
    {
        string? spec = shape switch
        {
            Circle when a > 0 => $"C|{F(a)}",
            Rectangle when a > 0 && b > 0 => $"R|{F(a)}|{F(b)}",
            Cells when a > 0 && ParseCells(cells).Count > 0 => $"G|{F(a)}|{cells.Replace(" ", "")}",
            _ => null,
        };
        if (spec == null) return null;
        SetToken(e, Mark, spec);
        return e;
    }

    /// <summary>
    /// An area effect's fourth string holds the engine's marks, each "PREFIX:value", joined by '~' (OW_SHAPE, OW_HIDE).
    /// Puts or replaces one on every part of <paramref name="e"/>.
    /// </summary>
    public static void SetToken(Effect e, string prefix, string value)
    {
        foreach (var leaf in e.Linked.Count > 0 ? e.Linked.Append(e) : new[] { e })
        {
            var kept = leaf.Strings[3].Split('~', StringSplitOptions.RemoveEmptyEntries).Where(t => !t.StartsWith(prefix, StringComparison.Ordinal));
            leaf.Strings[3] = string.Join('~', kept.Append(prefix + value));
        }
    }

    /// <summary>The value of the mark <paramref name="prefix"/> in an area effect's fourth string, or null.</summary>
    public static string? Token(Effect e, string prefix)
    {
        foreach (string t in e.Strings[3].Split('~'))
            if (t.StartsWith(prefix, StringComparison.Ordinal)) return t[prefix.Length..];
        return null;
    }

    /// <summary>Gives a new area-of-effect object the size its effect carries (PnP rules only).</summary>
    public static void Apply(World w, Effect e, AreaOfEffect aoe)
    {
        if (Token(e, Mark) is not { } spec || !Combat.ForkClassRules.Pnp(w)) return;
        string[] p = spec.Split('|');
        if (p.Length < 2 || !float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float a) || a <= 0) return;
        switch (p[0])
        {
            case "C":
                aoe.Shape = 'C'; aoe.Radius = a;
                break;
            case "R" when p.Length >= 3 && float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float b) && b > 0:
                aoe.Shape = 'R'; aoe.Length = a; aoe.Width = b;
                break;
            case "G" when p.Length >= 3 && ParseCells(p[2]) is { Count: > 0 } cells:
                aoe.Shape = 'G'; aoe.Width = aoe.Length = a; aoe.Cells.Clear(); aoe.Cells.AddRange(cells);
                // The radius takes in every square (what a check by distance from the centre still sees).
                aoe.Radius = cells.Max(c => (c.Length() + MathF.Sqrt(.5f)) * a);
                break;
        }
    }

    /// <summary>"x,y;x,y" → the cells; a bad pair is skipped.</summary>
    public static List<Vector2> ParseCells(string cells)
    {
        var list = new List<Vector2>();
        foreach (string pair in cells.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] xy = pair.Split(',');
            if (xy.Length == 2 && float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                && float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
                list.Add(new Vector2(x, y));
        }
        return list;
    }

    static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
