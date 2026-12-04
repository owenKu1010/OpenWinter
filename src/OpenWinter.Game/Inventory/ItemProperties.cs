using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Inventory;

/// <summary>
/// Request 360: what properties a base item may be given (the enchanting page). One <see cref="Choice"/> per itempropdef
/// row that itemprops.2da lets the base item carry (its PropColumn), with the values that row takes: SubTypeResRef table
/// rows, cost table (iprp_costtable, itempropdef CostTableResRef) rows and Param1 table rows, each a list of row numbers
/// (-1 alone when the property has none of that kind). The price is not here (ItemPricing).
/// </summary>
public static class ItemProperties
{
    public sealed record Choice(int Type, int[] SubTypes, int CostTable, int[] CostValues, int ParamTable, int[] ParamValues);

    static readonly int[] None = [-1];

    /// <summary>
    /// The choices for <paramref name="baseItem"/>. Given <paramref name="item"/>, what it already has is taken out: a
    /// property without subtypes it carries is dropped, a subtype it carries under that property is dropped from the list.
    /// </summary>
    public static List<Choice> Choices(World w, int baseItem, Item? item = null)
    {
        var res = w.Resources;
        var def = res.TwoDA("itempropdef");
        var costTables = res.TwoDA("iprp_costtable");
        var paramTables = res.TwoDA("iprp_paramtable");
        var rules = w.Inventory.Rules;
        var list = new List<Choice>();
        for (int type = 0; type < def.RowCount; type++)
        {
            if (def.IsEmpty(type, "Name") && def.IsEmpty(type, "GameStrRef")) continue; // padding and deleted rows
            if (!rules.AllowsProperty(baseItem, type)) continue;
            int[] subs = None;
            if (def.Get(type, "SubTypeResRef") is { Length: > 0 } sub) subs = Rows(w, sub);
            if (item != null)
            {
                var have = item.Properties.Where(p => p.Type == type).ToList();
                if (have.Count > 0)
                {
                    if (subs.Length == 1 && subs[0] == -1) continue;
                    subs = subs.Where(s => !have.Any(p => p.SubType == s)).ToArray();
                }
            }
            if (subs.Length == 0) continue;
            int cost = def.GetInt(type, "CostTableResRef", 0);
            int[] costs = cost > 0 && cost < costTables.RowCount ? Rows(w, costTables.Get(cost, "Name")) : None;
            int pt = def.IsEmpty(type, "Param1ResRef") ? -1 : def.GetInt(type, "Param1ResRef", -1);
            int[] ps = pt >= 0 && pt < paramTables.RowCount && paramTables.Get(pt, "TableResRef") is { Length: > 0 } pn ? Rows(w, pn) : None;
            list.Add(new Choice(type, subs, cost > 0 ? cost : -1, costs, pt, ps));
        }
        return list;
    }

    /// <summary>The usable row numbers of a property value table (rows with a name or a label).</summary>
    static int[] Rows(World w, string table)
    {
        var t = w.Resources.TwoDA(table.ToLowerInvariant());
        var rows = new List<int>();
        for (int r = 0; r < t.RowCount; r++)
            if (!t.IsEmpty(r, "Name") || (t.ColumnIndex("Label") >= 0 && !t.IsEmpty(r, "Label"))) rows.Add(r);
        return rows.Count > 0 ? rows.ToArray() : None;
    }
}
