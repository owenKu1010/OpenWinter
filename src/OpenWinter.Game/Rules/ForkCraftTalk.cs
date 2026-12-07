using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// PRC8's crafting power (spells.2da ImpactScript <see cref="Script"/>, which opens its conversation of the same name) played
/// by the game's own windows (docs/CRAFTING-NATIVE.md): used on yourself it opens the craftsman's window, used on an item you
/// carry it opens that item's enchanting page. Off (system <see cref="System"/>, and under the classic rules): PRC8's own.
/// </summary>
public static class ForkCraftTalk
{
    public const string System = "CRAFTING", Script = "prc_craft";

    /// <summary>True when the window took the script's place.</summary>
    public static bool Take(World w, GameObject caster, SpellCastInfo info, string script)
    {
        if (!script.Equals(Script, StringComparison.OrdinalIgnoreCase) || caster is not Creature { HasPlayer: true } pc || !ForkSystems.On(w, System)) return false;
        if (ForkCraftSwitches.Refusal(w, pc) is { } refused) w.Output?.SendMessage(pc, refused);
        else if (w.Get(info.Target) is Item item)
        {
            if (w.Inventory.Owner(item) == pc) EnchantRequests.ShowItem(w, pc, item);
            else w.Output?.SendMessage(pc, "You can only work on an item you carry.");
        }
        else w.Output?.Notify("mcraft-show", pc, new { }, pc);
        return true;
    }
}
