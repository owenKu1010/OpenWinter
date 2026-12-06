using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Inventory;

/// <summary>
/// Request 482: switches the players tick themselves in the bazaar (the modern and future weapons are for sale only to those who ask for them).
/// The table <see cref="Table"/> (Name = a module integer, Label = text or a strref, Default 0 or 1) says which module integers a player may
/// change; with no table of the module's own, one row is built in: OW_BAZAAR_TECH. The value is the module integer once it has been set,
/// else the row's Default; it is saved with the module. The request "bazaar-switch" {name, on} is answered like "bazaar-matmode"
/// (one player alone, or a DM among several; a name not in the table is refused) and the store-open of the bazaar carries
/// switches: [{name, label, on, canSet}].
/// </summary>
public static class ForkBazaarSwitch
{
    public const string Table = "fork_bazaar_switch", BuiltIn = "OW_BAZAAR_TECH";
    const string BuiltInLabel = "出售现代与未来科技武器";

    public sealed record Row(string Name, string Label, bool Default);

    public static List<Row> Rows(World w)
    {
        var rows = new List<Row>();
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0 || t.ColumnIndex("Name") < 0) return new() { new(BuiltIn, BuiltInLabel, false) };
        for (int r = 0; r < t.RowCount; r++)
        {
            string name = Clean(t.Get(r, "Name"));
            if (name.Length == 0 || rows.Any(x => x.Name == name)) continue;
            string label = t.ColumnIndex("Label") >= 0 ? Clean(t.Get(r, "Label")) : "";
            if (uint.TryParse(label, out uint strref)) label = w.Resources.Talk.Get(strref);
            rows.Add(new(name, label.Length > 0 ? label : name, t.ColumnIndex("Default") >= 0 && Clean(t.Get(r, "Default")) is not ("" or "0")));
        }
        return rows;
    }

    static string Clean(string? s) => s is null or "****" ? "" : s.Trim().Trim('"');

    /// <summary>Whether a module integer that the table lists is on: what was set, else the row's Default. False for a name not in the table.</summary>
    public static bool? On(World w, string name)
    {
        var row = Rows(w).FirstOrDefault(r => r.Name == name);
        if (row == null) return null;
        return w.Module.Locals.Ints.TryGetValue(name, out int v) ? v != 0 : row.Default;
    }

    public static bool Set(World w, string name, bool on)
    {
        if (On(w, name) == null) return false;
        w.Module.Locals.Ints[name] = on ? 1 : 0;
        w.Module.Locals.Touch(name);
        return true;
    }

    public static object[] Info(World w, Creature pc)
    {
        bool can = ForkMaterials.CanSet(w, pc);
        return Rows(w).Select(r => (object)new { name = r.Name, label = r.Label, on = On(w, r.Name) == true, canSet = can }).ToArray();
    }

    [ClientRequest("bazaar-switch")]
    static void Ask(Request r)
    {
        if (ForkMaterials.CanSet(r.World, r.Player)) Set(r.World, r.Str("name"), r.Bool("on"));
        ForkBazaar.Open(r.World, r.Player);
    }
}
