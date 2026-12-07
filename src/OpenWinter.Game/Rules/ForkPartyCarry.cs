using OpenWinter.Game.Objects;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Not a tabletop rule (the book has every creature carry only its own load, by its own Strength): an opt-in option,
/// <see cref="PnpRule.PartyCarry"/> (wish W011). While it is played, a player's carrying capacity also counts a share of what each
/// henchman could carry for its Strength (encumbrance.2da), as if they took some of the pack. The share is
/// <see cref="DefaultPercent"/> per cent, or the module int <see cref="PercentVariable"/> when set. Only a player character
/// gains; henchmen, summons, companions and familiars are not counted beyond the henchmen, and a henchman gains nothing.
/// </summary>
public static class ForkPartyCarry
{
    public const int DefaultPercent = 50;
    /// <summary>Module local int: the share of each henchman's capacity (per cent) added to its master's.</summary>
    public const string PercentVariable = "OW_PARTY_CARRY_PCT";

    /// <summary>What the player's capacity grows by (tenths of a pound): the normal and the heavy limit.</summary>
    public static (int Normal, int Heavy) Extra(World w, Creature c)
    {
        if (!c.IsPC || !w.Pnp(PnpRule.PartyCarry)) return (0, 0);
        int percent = w.Module.Locals.Ints.TryGetValue(PercentVariable, out int p) ? Math.Clamp(p, 0, 1000) : DefaultPercent;
        if (percent == 0) return (0, 0);
        var t = w.Resources.TwoDA("encumbrance");
        long normal = 0, heavy = 0;
        foreach (var a in AssociateService.AllAssociates(w, c))
        {
            if (a.AssociateType != AssociateService.Henchman || a.IsDead) continue;
            int str = Math.Clamp(CreatureRules.AbilityScore(w, a, 0), 0, Math.Max(0, t.RowCount - 1));
            normal += t.GetInt(str, "Normal", 0);
            heavy += t.GetInt(str, "Heavy", 0);
        }
        return ((int)Math.Min(int.MaxValue / 2, normal * percent / 100), (int)Math.Min(int.MaxValue / 2, heavy * percent / 100));
    }
}
