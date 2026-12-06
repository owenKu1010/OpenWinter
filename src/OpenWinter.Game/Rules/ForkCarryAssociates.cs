using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Henchmen that go with their master to another module (request 454: the golem a player made). A henchman with the creature
/// int <see cref="Flag"/> set (ConstructMaking sets it on what it makes; scripts may on any henchman the player made or won) is
/// written whole (its locals, items, effects: <see cref="ObjectSerializer"/>) into the master's string local <see cref="Data"/>
/// as the character crosses to the next module, and made again beside the character there and given back as its henchman; with no
/// room (Mod_MaxHenchmen) it stands free and the player is told. Both rule sets alike. The module's own henchmen (no flag) stay.
/// A character without the string is as before.
/// </summary>
public static class ForkCarryAssociates
{
    /// <summary>Henchman creature int: it follows its master to the next module.</summary>
    public const string Flag = "OW_CARRY_ASSOC";
    /// <summary>Master string local: the carried henchmen, base64 GFF each, joined by '|' (only between modules).</summary>
    public const string Data = "OW_CARRIED_ASSOCS";

    /// <summary>The VarTable entry that takes the carried henchmen with the character, or none.</summary>
    public static List<GffStruct> Pack(World w, Creature master)
    {
        var parts = new List<string>();
        foreach (var a in AssociateService.AllAssociates(w, master))
        {
            if (a.AssociateType != AssociateService.Henchman || a.IsDead || a.Locals.Ints.GetValueOrDefault(Flag) == 0) continue;
            if (Nwnx.Plugins.ObjectPlugin.Bytes(w, a) is { } bytes) parts.Add(Convert.ToBase64String(bytes));
        }
        var list = new List<GffStruct>();
        if (parts.Count > 0) list.Add(new GffStruct(0).SetString("Name", Data).SetDWord("Type", 3).SetString("Value", string.Join('|', parts)));
        return list;
    }

    /// <summary>In the new module, once the master stands in an area: makes them again beside it. How many came back.</summary>
    public static int Restore(World w, Creature master)
    {
        if (!master.Locals.Strings.Remove(Data, out string? text) || string.IsNullOrEmpty(text) || master.Area == null) return 0;
        int back = 0, step = 0;
        foreach (var part in text.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var gff = Gff.Read(Convert.FromBase64String(part), out string type);
                var at = new Location(master.Area.Id, master.Position + new System.Numerics.Vector3(1.5f + 1.0f * step++, 0, 0), 0f);
                if (ObjectSerializer.Deserialize(w, gff, type, at, owner: null, loadObjectState: true) is not Creature c) continue;
                back++;
                if (AssociateService.Count(w, master, AssociateService.Henchman) < SocietyService.Of(w).MaxHenchmen)
                    AssociateService.Add(w, master, c, AssociateService.Henchman);
                else w.Output?.SendMessage(master, "You have no room for another henchman: the construct stands free.");
            }
            catch (Exception e) when (e is FormatException or ArgumentException or IndexOutOfRangeException or InvalidDataException or EndOfStreamException) { }
        }
        w.MarkChanged(master);
        return back;
    }
}
