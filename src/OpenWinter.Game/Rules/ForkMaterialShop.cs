using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 444: when a spell is refused for want of its material components (a pouch or divine focus, or under the book rule material items
/// worth less than the spell's gold), the caster's player gets the notify "component-lack" {spell, name, items, short, tags, matmode}: what
/// to buy straight away (items: kind "pouch" or "symbol", name, price, canBuy; the pouch 5 gp and the holy symbol 1 gp, PHB 3.5 p.129)
/// and how many gold of material items are still short (the client offers the bazaar, request "bazaar"). The request "component-buy" {kind}
/// buys that item; "component-remind" {off: true|false} turns the notify off (creature integer <see cref="NoRemindLocal"/>, kept with the
/// character) or on again. The refusal and its messages stay as they were.
/// </summary>
public static class ForkMaterialShop
{
    public const string NotifyKind = "component-lack", NoRemindLocal = "OW_NO_COMP_REMIND";
    public const int PouchPrice = 5, SymbolPrice = 1;

    public static void Offer(World w, Creature c, int spell, int spellClass)
    {
        if (!c.IsPC || c.Locals.Ints.GetValueOrDefault(NoRemindLocal) != 0) return;
        var items = new List<object>();
        foreach (var name in ForkPreCast.PouchLacks(w, c, spell, spellClass))
        {
            bool pouch = name == "施法材料包";
            int price = pouch ? PouchPrice : SymbolPrice;
            items.Add(new { kind = pouch ? "pouch" : "symbol", name, price, canBuy = c.Gold >= price });
        }
        int shortBy = ForkMaterials.Short(w, c, spell);
        if (items.Count == 0 && shortBy <= 0) return;
        w.Output?.Notify(NotifyKind, c, new
        {
            spell, name = Progression.ProgressionRules.SpellName(w, spell), items, @short = shortBy,
            tags = shortBy > 0 ? ForkMaterials.Tags(w, spell) : new List<string>(), matmode = ForkMaterials.Mode(w), gold = c.Gold,
        }, c);
    }

    /// <summary>Buys the pouch or the holy symbol; true when the gold was paid and the item given.</summary>
    public static bool Buy(World w, Creature c, string kind)
    {
        (string tag, int price) = kind == "pouch" ? (ForkPreCast.PouchTag, PouchPrice) : kind == "symbol" ? (ForkPreCast.HolySymbolTag, SymbolPrice) : ("", 0);
        if (tag.Length == 0 || c.Gold < price || w.Inventory.FindByTag(c, tag) != null) return false;
        var item = (kind == "symbol" ? w.Items.FromBlueprint(ForkComponentPouch.SymbolBlueprint) : w.Items.FromBlueprint(ForkComponentPouch.PouchBlueprint)) ?? ForkComponentPouch.Make(w, tag);
        if (w.Inventory.CreateOn(item, c, 1, tag) is null) return false;
        w.Inventory.ChangeGold(c, -price);
        return true;
    }

    [ClientRequest("component-buy")]
    static void AskBuy(Request r)
    {
        bool ok = Buy(r.World, r.Player, r.Str("kind"));
        r.World.Output?.SendMessage(r.Player, ok ? "买下了。" : "买不了（金币不够，或已经带着）。");
    }

    [ClientRequest("component-remind")]
    static void AskRemind(Request r)
    {
        r.Player.Locals.Ints[NoRemindLocal] = r.Bool("off") ? 1 : 0;
        r.Player.Locals.Touch(NoRemindLocal);
    }
}
