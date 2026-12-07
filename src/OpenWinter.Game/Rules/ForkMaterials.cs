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

    /// <summary>The item tags of the spell's materials: its row of prc_spells.2da (by spell number, Component1 to Component4, as PRC8's own spell hook reads them), else the materialcomp.2da row whose SpellId is the spell. Empty: none.</summary>
    public static List<string> Tags(World w, int spell)
    {
        var list = new List<string>();
        if (spell < 0) return list;
        var ps = w.Resources.TwoDA("prc_spells");
        var t = ps.ColumnIndex("Component1") >= 0 && spell < ps.RowCount ? ps : w.Resources.TwoDA("materialcomp");
        int row = t == ps ? spell : t.Find("SpellId", spell.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (row < 0 || row >= t.RowCount) return list;
        for (int i = 1; i <= 4; i++)
            if (t.ColumnIndex("Component" + i) >= 0 && t.Get(row, "Component" + i) is { Length: > 0 } tag && tag != "****") list.Add(tag.Trim('"'));
        return list;
    }

    /// <summary>Whether the engine takes no gold for the spell: its items pay (book, the spell has materials) or PRC8 does (prc).</summary>
    public static bool NoGold(World w, int spell) => Mode(w) != Gold && Tags(w, spell).Count > 0;

    static IEnumerable<Item> Held(World w, Creature c, List<string> tags) =>
        w.Inventory.AllItems(c).Where(i => !i.IsDestroyed && tags.Any(t => i.Tag.Equals(t, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Request 706: an item int: made by a creation power or spell (a temporary item counts too).</summary>
    public const string CreatedLocal = "OW_CREATED";

    /// <summary>Under book: one of the items that would be used up for the spell was created (XPH, the creation powers: the spell then fails).</summary>
    public static bool UsesCreated(World w, Creature c, int spell, uint target = GameObject.InvalidId)
    {
        int need = ForkPreCast.MaterialGold(w, spell, c, target);
        if (Mode(w) != Book || need <= 0 || Tags(w, spell) is not { Count: > 0 } tags) return false;
        double paid = 0;
        foreach (var item in Held(w, c, tags).OrderBy(i => w.Inventory.Rules.UnitValue(i, true)))
        {
            if (item.Locals.Ints.GetValueOrDefault(CreatedLocal) != 0 || ForkTempItems.IsTemporary(item)) return true;
            if ((paid += Worth(w, item)) >= need) break;
        }
        return false;
    }

    static double Worth(World w, Item i) => w.Inventory.Rules.UnitValue(i, true) * Math.Max(1, i.StackSize);

    /// <summary>Under book: the gold the caster's material items still fall short of (0 when none are needed or they are worth enough). fork_spellcomp's gold is the price; any item with one of the spell's tags counts for what it is worth.</summary>
    public static int Short(World w, Creature c, int spell, uint target = GameObject.InvalidId)
    {
        int need = ForkPreCast.MaterialGold(w, spell, c, target);
        if (Mode(w) != Book || need <= 0) return 0;
        var tags = Tags(w, spell);
        if (tags.Count == 0) return 0;
        return Math.Max(0, need - (int)Math.Floor(Held(w, c, tags).Sum(i => Worth(w, i))));
    }

    /// <summary>The tags of the spell's materials the caster should get (for a message), when <see cref="Short"/> is above 0.</summary>
    public static List<string> Lacking(World w, Creature c, int spell, uint target = GameObject.InvalidId) => Short(w, c, spell, target) > 0 ? Tags(w, spell) : new();

    /// <summary>Under book: uses the material items up, one at a time (a stack one by one), until what was used is worth the spell's gold.</summary>
    public static void Spend(World w, Creature c, int spell, uint target = GameObject.InvalidId)
    {
        int need = ForkPreCast.MaterialGold(w, spell, c, target);
        if (Mode(w) != Book || need <= 0 || Tags(w, spell) is not { Count: > 0 } tags) return;
        double paid = 0;
        foreach (var item in Held(w, c, tags).OrderBy(i => w.Inventory.Rules.UnitValue(i, true)).ToList())
        {
            double unit = w.Inventory.Rules.UnitValue(item, true);
            while (paid < need && !item.IsDestroyed)
            {
                paid += unit;
                if (item.StackSize > 1) { item.StackSize--; w.MarkChanged(item); }
                else w.Inventory.DestroyItem(item);
            }
            if (paid >= need) break;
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
