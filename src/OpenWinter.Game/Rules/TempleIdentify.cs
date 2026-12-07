using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A temple NPC that identifies relics for a fee (神殿代鉴定圣物), an optional service (PnpRule.TempleRelicIdentify, off unless chosen).
/// Not a book rule for relics: the books only give the character's own check (here Lore DC 20, five less for a worshipper), which stays as it is.
/// The fee of 110 gp is this project's own figure, after the Player's Handbook spellcasting service for Identify (10 gp) plus its 100 gp pearl.
/// A module makes an NPC offer it with the local int <c>OW_TEMPLE_IDENTIFY</c> = 1; talking to that NPC opens the page.
/// </summary>
public static class TempleIdentify
{
    public const string Marker = "OW_TEMPLE_IDENTIFY";
    public const int Fee = 110;
    public const float Reach = 10f;

    public static bool Offers(World w, GameObject? npc) =>
        npc is Creature { IsDead: false } && npc.Locals.Ints.GetValueOrDefault(Marker) != 0 && w.Pnp(PnpRule.TempleRelicIdentify);

    /// <summary>The unidentified relics the character carries or wears.</summary>
    public static List<Item> Relics(World w, Creature pc) =>
        w.Inventory.AllItems(pc).Where(i => !i.IsDestroyed && !i.Identified && ForkRelic.IsRelic(i)).ToList();

    static bool Near(Creature pc, Creature npc) => npc.Area != null && npc.Area == pc.Area && System.Numerics.Vector3.Distance(npc.Position, pc.Position) <= Reach;

    public static bool Identify(World w, Creature pc, Creature? npc, Item? item)
    {
        if (npc == null || !Offers(w, npc) || item == null || !Relics(w, pc).Contains(item)) return false;
        if (!Near(pc, npc)) { w.Output?.SendMessage(pc, "You are too far from the temple servant."); return false; }
        if (pc.Gold < Fee) { w.Output?.SendMessage(pc, $"You need {Fee} gold."); return false; }
        w.Inventory.ChangeGold(pc, -Fee);
        item.Identified = true;
        w.MarkChanged(item);
        w.Output?.Notify("item-identified", item, new { item = item.Id, by = npc.Id }, pc);
        w.Output?.SendMessage(pc, "The relic is identified.");
        return true;
    }
}
