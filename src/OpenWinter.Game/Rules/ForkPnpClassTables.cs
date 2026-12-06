namespace OpenWinter.Game.Rules;

/// <summary>
/// A class's prerequisites, alignment and bonus feat table under each rule set (a fork addition, request 218, done as ForkPnpLA is for a
/// race's level adjustment). classes.2da keeps PRC8's PreReqTable, AlignRestrict and AlignRstrctType for classic rules;
/// under tabletop rules a row that fills ForkPnpPreReq has that cls_* table instead (level-up checks, the level-up
/// screen's list of requirements, recommendations and whether the class is a prestige class all follow it), and a row
/// that fills ForkPnpAlignRestrict has it and ForkPnpAlignRstrctType in place of the two (both together; an empty type
/// is 0, no restriction). InvertRestrict is the row's own under both. The script command Get2DAString answers the same
/// for those columns of classes.2da. A character already in a class whose tabletop prerequisites it doesn't meet
/// keeps its levels and is stopped at the next one, as with any prerequisite that changed.
/// </summary>
public static class ForkPnpClassTables
{
    public const string PreReqColumn = "ForkPnpPreReq", AlignColumn = "ForkPnpAlignRestrict", AlignTypeColumn = "ForkPnpAlignRstrctType",
        BonusColumn = "ForkPnpBonusFeats", ClassicBonusColumn = "ForkClassicBonusFeats";

    static string Cell(World w, int cls, string column) => cls < 0 ? "" : w.Resources.TwoDA("classes").Get(cls, column).Trim();

    /// <summary>Tabletop play, and the class not of a replaced system whose PRC8 version is played (request 285).</summary>
    static bool Tabletop(World w, int cls) => ForkRaceGaps.Tabletop(w) && ForkSystems.ClassOn(w, cls);

    /// <summary>The tabletop prerequisite table, if this is tabletop play and the row fills ForkPnpPreReq.</summary>
    static string? PnpTable(World w, int cls) =>
        Tabletop(w, cls) && Cell(w, cls, PreReqColumn) is { Length: > 0 } t ? t : null;

    /// <summary>The tabletop alignment pair, if this is tabletop play and the row fills ForkPnpAlignRestrict.</summary>
    static (int Restrict, int Type)? PnpAlign(World w, int cls)
    {
        if (!Tabletop(w, cls) || !TryInt(Cell(w, cls, AlignColumn), out int restrict)) return null;
        return (restrict, TryInt(Cell(w, cls, AlignTypeColumn), out int type) ? type : 0);
    }

    /// <summary>2DA numbers as the engine reads them: decimal or 0x hex.</summary>
    static bool TryInt(string s, out int v)
    {
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(s.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out v);
        return int.TryParse(s, out v);
    }

    /// <summary>The class's prerequisite table under the rules in play ("" for none).</summary>
    public static string PreReqTable(World w, int cls) => PnpTable(w, cls) ?? Cell(w, cls, "PreReqTable");

    static string? PnpBonus(World w, int cls) =>
        Tabletop(w, cls) && Cell(w, cls, BonusColumn) is { Length: > 0 } t ? t : null;

    /// <summary>
    /// The class's bonus feat table (cls_bfeat_*: the feats the player picks at each class level) under the rules in play
    /// ("" for none; request 270): under tabletop rules a row that fills ForkPnpBonusFeats has it in place of
    /// BonusFeatsTable.
    /// </summary>
    public static string BonusFeatsTable(World w, int cls) => PnpBonus(w, cls) ?? ClassicBonus(w, cls) ?? Cell(w, cls, "BonusFeatsTable");

    /// <summary>Request 461, 2: under the classic rules a row that fills ForkClassicBonusFeats has that bonus feat table in place of BonusFeatsTable (a man-at-arms's old numbers; the plain column is then the tabletop book's).</summary>
    static string? ClassicBonus(World w, int cls) =>
        !ForkRaceGaps.Tabletop(w) && Cell(w, cls, ClassicBonusColumn) is { Length: > 0 } t && t != "****" ? t : null;

    /// <summary>The class's AlignRestrict and AlignRstrctType under the rules in play.</summary>
    public static (int Restrict, int Type) Alignment(World w, int cls)
    {
        if (PnpAlign(w, cls) is { } pnp) return pnp;
        var t = w.Resources.TwoDA("classes");
        return (t.GetInt(cls, "AlignRestrict"), t.GetInt(cls, "AlignRstrctType"));
    }

    /// <summary>What Get2DAString answers in place of the file for those classes.2da columns under tabletop rules; null to read the file.</summary>
    public static string? TwoDAOverride(World w, string table, string column, int row)
    {
        if (!string.Equals(table, "classes", StringComparison.OrdinalIgnoreCase)) return null;
        if (string.Equals(column, "PreReqTable", StringComparison.OrdinalIgnoreCase)) return PnpTable(w, row);
        if (string.Equals(column, "BonusFeatsTable", StringComparison.OrdinalIgnoreCase)) return PnpBonus(w, row) ?? ClassicBonus(w, row);
        bool restrict = string.Equals(column, "AlignRestrict", StringComparison.OrdinalIgnoreCase);
        if (!restrict && !string.Equals(column, "AlignRstrctType", StringComparison.OrdinalIgnoreCase)) return null;
        if (PnpAlign(w, row) is not { } a) return null;
        int v = restrict ? a.Restrict : a.Type;
        return "0x" + v.ToString("X2");
    }
}
