using System.Text.RegularExpressions;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>Weapons that strike as touch attacks: an item integer, tabletop rules only.</summary>
public static partial class ForkTouchWeapon
{
    /// <summary>Request 456 item 33: it strikes as a touch attack and deals its usual damage.</summary>
    public const string Local = "OW_NATURAL_TOUCH";

    /// <summary>
    /// Request 684 (flame blade, PHB): item int 1, its melee blows are touch attacks that deal only what the item string
    /// <see cref="DamageLocal"/> says ("fire:1d8+5", ";" between several): no weapon damage, no Strength.
    /// </summary>
    public const string BladeLocal = "OW_TOUCH_WEAPON", DamageLocal = "OW_TOUCH_DMG";

    [GeneratedRegex(@"^\s*([a-z]+)\s*:\s*(?:(\d+)d(\d+))?\s*\+?\s*(\d+)?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Entry();

    public static bool IsBlade(World w, Item? weapon) => weapon != null && ForkClassRules.Pnp(w) && weapon.Locals.Ints.GetValueOrDefault(BladeLocal) == 1;

    /// <summary>The energy a blade deals: damage type, dice, faces, flat. Empty when the string says nothing usable.</summary>
    public static List<(int Type, int Count, int Faces, int Flat)> Damage(Item weapon)
    {
        var list = new List<(int, int, int, int)>();
        foreach (var part in (weapon.Locals.Strings.GetValueOrDefault(DamageLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var m = Entry().Match(part);
            if (!m.Success) continue;
            string name = m.Groups[1].Value.Equals("electric", StringComparison.OrdinalIgnoreCase) ? "Electrical" : m.Groups[1].Value;
            int type = ForkBonuses.DamageTypes.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Type;
            int Number(int group) => int.TryParse(m.Groups[group].Value, out int n) ? n : 0;
            if (type != 0 && (Number(2) > 0 && Number(3) > 0 || Number(4) > 0)) list.Add((type, Number(2), Number(3), Number(4)));
        }
        return list;
    }
}
