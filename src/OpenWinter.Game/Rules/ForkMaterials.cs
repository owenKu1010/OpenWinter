using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 443 (revised): the three rules for a spell's costly materials, one setting kept on the module (saved with it) and changed in the
/// bazaar. book (the tabletop default): the caster carries the material items the spell's materialcomp.2da row names (Component1 to
/// Component4, item tags; PRC8's mc_* items) and uses them up when casting, no gold; without them the cast fails ("matitems"). A spell with
/// no row keeps the gold. gold: fork_spellcomp's gold is taken from the purse (the simplified way). prc: PRC8's old system
/// (module integer PRC_MATERIAL_COMPONENTS) does the paying, so the engine takes no gold. Classic rules: ForkPreCast is not on, nothing here.
/// Request "bazaar-matmode" {mode}: one player alone may set it, in a game of several only a DM; rules-info and store-open say
/// matmode and canSetMatmode.
/// </summary>
public static class ForkMaterials
{
    public const string Local = "OW_MATMODE", PrcSwitch = "PRC_MATERIAL_COMPONENTS", Book = "book", Gold = "gold", Prc = "prc";

    /// <summary>The mode now: the module's own choice, else prc when its PRC8 switch is on, else book (the tabletop way).</summary>
    public static string Mode(World w)
    {
        string set = w.Module.Locals.Strings.GetValueOrDefault(Local) ?? "";
        if (set is Book or Gold or Prc) return set;
        return w.Module.Locals.Ints.GetValueOrDefault(PrcSwitch) != 0 ? Prc : Book;
    }

    public static bool Set(World w, string mode)
    {
        if (mode is not (Book or Gold or Prc)) return false;
        w.Module.Locals.Strings[Local] = mode;
        w.Module.Locals.Touch(Local);
        return true;
    }

    /// <summary>The item tags the spell's materialcomp.2da row names (empty: none).</summary>
    public static List<string> Tags(World w, int spell)
    {
        var t = w.Resources.TwoDA("materialcomp");
        var list = new List<string>();
        if (spell < 0 || spell >= t.RowCount) return list;
        for (int i = 1; i <= 4; i++)
            if (t.ColumnIndex("Component" + i) >= 0 && t.Get(spell, "Component" + i) is { Length: > 0 } tag && tag != "****") list.Add(tag);
        return list;
    }

    /// <summary>Whether the engine takes no gold for the spell: its items pay (book, a row exists) or PRC8 does (prc, a row exists).</summary>
    public static bool NoGold(World w, int spell) => Mode(w) != Gold && Tags(w, spell).Count > 0;

    /// <summary>Under book: the spell's material items the caster lacks (tags); empty when none are needed or all are held.</summary>
    public static List<string> Lacking(World w, Creature c, int spell)
    {
        if (Mode(w) != Book || SpellTable.ComponentGold(w, spell) <= 0) return new();
        return Tags(w, spell).Where(tag => w.Inventory.FindByTag(c, tag) == null).ToList();
    }

    /// <summary>Under book: uses up one of each of the spell's material items.</summary>
    public static void Spend(World w, Creature c, int spell)
    {
        if (Mode(w) != Book || SpellTable.ComponentGold(w, spell) <= 0) return;
        foreach (var tag in Tags(w, spell))
        {
            if (w.Inventory.FindByTag(c, tag) is not { } item) continue;
            if (item.StackSize > 1) { item.StackSize--; w.MarkChanged(item); }
            else w.Inventory.DestroyItem(item);
        }
    }

    public static bool CanSet(World w, Creature pc) => w.ConnectedPCs.Count(p => !p.IsDMAvatar) <= 1 || pc.Player?.IsDM == true;

    public static object Info(World w, Creature pc) => new { matmode = Mode(w), canSetMatmode = CanSet(w, pc) };

    [ClientRequest("bazaar-matmode")]
    static void Ask(Request r)
    {
        if (CanSet(r.World, r.Player)) Set(r.World, r.Str("mode"));
        r.World.System<ForkRulesInfo>().Send(r.Player, true);
        Inventory.ForkBazaar.Open(r.World, r.Player);
    }
}
