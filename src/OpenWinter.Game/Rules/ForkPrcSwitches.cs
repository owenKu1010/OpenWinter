using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Game.Rules;

/// <summary>
/// PRC's module switches read by the book under the tabletop rules (a fork addition, request 136). PRC scripts ask
/// <c>GetLocalInt(GetModule(), "PRC_PNP_...")</c>; a module rarely sets them, so its spells run as the computer game's.
/// <c>fork_prcsw_pnp.2da</c> (Switch, PnP, Rules30) gives the value such a read returns while the tabletop rules are
/// on: PnP for 3.5, Rules30 under OW_RULES_30 (<c>****</c> there = the PnP value; <c>****</c> in PnP = leave the switch
/// alone). The module's own variable isn't changed, and stands again under OW_RULES_CLASSIC. A module that wants its own
/// value for one switch sets the module local int <c>OW_PRCSWITCH_KEEP_&lt;Switch&gt;</c> to 1. A value the host chose in the
/// options (<see cref="World.PrcSwitchChoices"/>) stands over the book's too.
/// </summary>
public static class ForkPrcSwitches
{
    public const string Table = "fork_prcsw_pnp", KeepPrefix = "OW_PRCSWITCH_KEEP_";

    static readonly ConditionalWeakTable<TwoDA, Dictionary<string, (int? Pnp, int? Old, string System)>> Cache = [];

    /// <summary>The value a read of that module variable gives under the rules in force, when the table has one.</summary>
    public static bool TryRead(World w, string name, out int value)
    {
        value = 0;
        if (w.ClassicRules) return false;
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return false;
        var map = Cache.GetValue(t, table =>
        {
            var rows = new Dictionary<string, (int?, int?, string)>(StringComparer.Ordinal);
            for (int row = 0; row < table.RowCount; row++)
            {
                var key = table.Get(row, "Switch");
                if (key.Length == 0) continue;
                int? pnp = int.TryParse(table.Get(row, "PnP"), out int a) ? a : null;
                rows[key] = (pnp, int.TryParse(table.Get(row, "Rules30"), out int b) ? b : pnp, table.Get(row, "System"));
            }
            return rows;
        });
        if (!map.TryGetValue(name, out var entry) || !ForkSystems.Allows(w, entry.System)) return false;
        if ((ForkEdition.Is30(w) ? entry.Old : entry.Pnp) is not { } by) return false;
        if (w.Module.Locals.Ints.GetValueOrDefault(KeepPrefix + name) != 0) return false;
        if (w.PrcSwitchByHost(name)) return false;   // the host's own value (World.PrcSwitchChoices) stands over the book's
        value = by;
        return true;
    }
}
