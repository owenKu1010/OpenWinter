using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Inventory;

/// <summary>
/// The bazaar (request 435, 奇珍集市): one store, kept in limbo (no area), whose goods come from a table and from PRC8's own shops, with
/// unending stock. The client opens it with the request "bazaar"; the store-open it gets carries bazaar: true and, for each item, its
/// shelf and source. Buying and selling are the usual store requests.
/// <para>
/// fork_bazaar.2da: ResRef (a blueprint, or an engine generator: @focus every row of fork_focus, @focus:Label one row, @rod every row of fork_rod, @rod:Key one (request 521: priced by the row unless Price says), @pouch the
/// component pouch, @holysymbol, @unholy, @nature), Shelf (SYSTEM, WEAPON, ARMOR, MATERIAL, COMPONENT, SCROLL, EPIC, MISC), Price (**** the
/// item's own value, else gold for one), Source (a short name for the line that added it), Rules (**** both, PNP or CLASSIC: on sale
/// under that rule set only), MinLevel (**** none; the buyer's character level before it is shown), Switch (optional; **** or missing: always; else a module integer's name, request 443: on sale only while it is not 0; or matmode:book, matmode:gold, matmode:prc: on sale only under that material rule, see ForkMaterials).
/// </para>
/// <para>PRC8's shops prc_magiccraft (MATERIAL), prc_scrolls (SCROLL) and prc_epicspells (EPIC) are folded in; the epic books are shown only to a caster of level 21 or more.</para>
/// </summary>
public static class ForkBazaar
{
    public const string Table = "fork_bazaar", StoreTag = "ow_bazaar";
    public const string ShelfLocal = "OW_BAZAAR_SHELF", SourceLocal = "OW_BAZAAR_SOURCE", RulesLocal = "OW_BAZAAR_RULES", MinLevelLocal = "OW_BAZAAR_MINLEVEL", SwitchLocal = "OW_BAZAAR_SWITCH";
    public const string EpicShelf = "EPIC";
    static readonly (string ResRef, string Shelf, string Source)[] Prc =
    {
        ("prc_magiccraft", "MATERIAL", "PRC"), ("prc_scrolls", "SCROLL", "PRC"), ("prc_epicspells", EpicShelf, "PRC"),
    };

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World, StoreBox> Boxes = new();
    sealed class StoreBox { public Store? Store; }

    /// <summary>Whether the table has anything: the bazaar exists for this game.</summary>
    public static bool Available(World w) => w.Resources.TwoDA(Table).RowCount > 0;

    public static bool IsBazaar(Store s) => s.Tag == StoreTag;

    /// <summary>The bazaar's store, made on first use (and again if it was destroyed).</summary>
    public static Store? Of(World w)
    {
        if (!Available(w)) return null;
        var box = Boxes.GetOrCreateValue(w);
        if (box.Store is { IsDestroyed: false } made) return made;
        var store = new Store
        {
            ResRef = StoreTag, Tag = StoreTag, Name = new LocString("奇珍集市"), InventoryLoaded = true,
            MarkUp = 100, MarkDown = 50, IdentifyPrice = -1,
        };
        w.Register(store);
        box.Store = store;
        Fill(w, store);
        return store;
    }

    static void Fill(World w, Store store)
    {
        var inv = w.System<InventorySystem>();
        void Put(Item item, string shelf, string source, int price, string rules, int minLevel, string sw = "")
        {
            w.Register(item);
            item.Infinite = true;
            item.Locals.Strings[ShelfLocal] = shelf;
            item.Locals.Strings[SourceLocal] = source;
            if (rules.Length > 0) item.Locals.Strings[RulesLocal] = rules;
            if (minLevel > 0) item.Locals.Ints[MinLevelLocal] = minLevel;
            if (sw.Length > 0) item.Locals.Strings[SwitchLocal] = sw;
            if (price >= 0) item.AddCost = price - (int)inv.Rules.UnitValue(item, true);
            if (inv.MoveTo(item, store, force: true) == null) w.Destroy(item);
        }
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
        {
            string resref = t.Get(r, "ResRef"), shelf = Clean(t.Get(r, "Shelf")), source = Clean(t.Get(r, "Source"));
            string rules = Clean(t.Get(r, "Rules")).ToUpperInvariant();
            if (resref.Length == 0 || resref == "****") continue;
            int price = t.GetInt(r, "Price", -1), min = t.GetInt(r, "MinLevel", 0);
            string sw = t.ColumnIndex("Switch") >= 0 ? Clean(t.Get(r, "Switch")) : "";
            foreach (var item in Make(w, resref))
            {
                int cost = price;     // a rod with no price of its own costs the table's (request 521)
                if (cost < 0 && item.Locals.Ints.GetValueOrDefault(RodMaking.Local) is > 0 and var row
                    && RodMaking.All(w).FirstOrDefault(x => x.Row == row - 1) is { } rod) cost = rod.Price;
                Put(item, shelf.Length == 0 ? "MISC" : shelf.ToUpperInvariant(), source, cost, rules, min, sw);
            }
        }
        foreach (var (resref, shelf, source) in Prc)
        {
            var utm = w.Resources.ReadGff(resref, Aurora.Resources.ResType.Utm);
            if (utm == null) continue;
            var shop = new Store { ResRef = resref, Tag = utm.GetString("Tag"), Name = utm.GetLocString("LocName"), Template = utm };
            w.Register(shop);
            inv.Load(shop);
            foreach (var item in shop.Inventory.ToList())
            {
                shop.Inventory.Remove(item);
                item.Possessor = GameObject.InvalidId;
                Put(item, shelf, source, -1, "", 0);
            }
            w.Destroy(shop);
        }
    }

    static string Clean(string cell) => cell == "****" ? "" : cell.Trim();

    /// <summary>What a ResRef cell makes: a generator's items, or the blueprint's one item.</summary>
    static IEnumerable<Item> Make(World w, string cell)
    {
        if (!cell.StartsWith('@'))
        {
            if (w.Items.FromBlueprint(cell) is { } item) yield return item;
            yield break;
        }
        string name = cell[1..], arg = "";
        int colon = name.IndexOf(':');
        if (colon >= 0) { arg = name[(colon + 1)..]; name = name[..colon]; }
        switch (name.ToLowerInvariant())
        {
            case "focus":
                var t = w.Resources.TwoDA(ForkFocus.Table);
                for (int row = 0; row < t.RowCount; row++)
                {
                    if (arg.Length > 0 && !t.Get(row, "Label").Equals(arg, StringComparison.OrdinalIgnoreCase)) continue;
                    if (ForkFocus.Make(w, row) is { } f) yield return f;
                }
                break;
            case "rod":
                foreach (var rod in RodMaking.All(w))
                    if ((arg.Length == 0 || rod.Key.Equals(arg, StringComparison.OrdinalIgnoreCase)) && RodMaking.Make(w, rod) is { } made)
                    {
                        made.Tag = "rod:" + rod.Key;      // rods of one base item with no properties would merge into one stack
                        made.Identified = true;               // priced by its own value (AddCost counts only for identified items)
                        yield return made;
                    }
                break;
            case "pouch": yield return ForkComponentPouch.Make(w, ForkPreCast.PouchTag); break;
            case "holysymbol": yield return ForkComponentPouch.Make(w, ForkPreCast.HolySymbolTag); break;
            case "unholy": yield return ForkComponentPouch.Make(w, ForkFocus.UnholyTag); break;
            case "nature": yield return ForkComponentPouch.Make(w, ForkFocus.NatureTag); break;
        }
    }

    /// <summary>Whether the player doesn't get to see (or buy) this item: the wrong rules, too low a level, or epic books for no epic caster.</summary>
    public static bool Hides(World w, Item item, Creature pc)
    {
        string rules = item.Locals.Strings.GetValueOrDefault(RulesLocal) ?? "";
        bool pnp = Combat.ForkClassRules.Pnp(w);
        if (rules == "PNP" && !pnp || rules == "CLASSIC" && pnp) return true;
        if (item.Locals.Ints.GetValueOrDefault(MinLevelLocal) is > 0 and var min && pc.TotalLevel < min) return true;
        if (item.Locals.Strings.GetValueOrDefault(SwitchLocal) is { Length: > 0 } sw
            && (sw.StartsWith("matmode:", StringComparison.OrdinalIgnoreCase) ? !ForkMaterials.Mode(w).Equals(sw[8..].Trim(), StringComparison.OrdinalIgnoreCase)
                : !(ForkBazaarSwitch.On(w, sw) ?? w.Module.Locals.Ints.GetValueOrDefault(sw) != 0))) return true;
        return item.Locals.Strings.GetValueOrDefault(ShelfLocal) == EpicShelf && !EpicCaster(w, pc);
    }

    static bool EpicCaster(World w, Creature c) =>
        c.Classes.Any(x => CreatureRules.IsSpellCaster(w, x.Class) && CreatureRules.CasterLevel(w, c, x.Class) >= 21);

    /// <summary>Opens the bazaar for the player (ends the conversation the book's shop card was in). False when there is none.</summary>
    public static bool Open(World w, Creature pc)
    {
        if (Of(w) is not { } store) return false;
        w.System<InventorySystem>().OpenStore(store, pc, 0, 0);
        return true;
    }

    [ClientRequest("bazaar")]
    static void Ask(Request r) => Open(r.World, r.Player);
}
