using System.Text.RegularExpressions;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 480: a weapon that says what it is in <see cref="ForkWeaponKind.KindField"/> (xWeaponType, a row of
/// fork_weapons.2da) fights with that row's damage dice, critical range and multiplier, and damage type; the range
/// increment is <see cref="ForkWeaponRange"/>'s. Tabletop rules only (OW_RULES_CLASSIC off). A cell that is **** (the book
/// gives no figure) or cannot be read leaves what the borrowed base item says. Feats (proficiency, Weapon Focus, Improved
/// Critical ...) stay those of the base item the weapon is made as (<see cref="ForkWeaponKind.Borrow"/>), a known trade-off.
/// <para>
/// DmgS / DmgM are for a Small (or smaller) and a Medium (or larger) wielder, "1d6", a flat "1", or "1d8/1d6" for the two
/// ends of a double weapon. CritMult may also give each end ("2/3"); CritRange is the lowest threatening roll ("19", or
/// "18/20" read as 18-20). Type is B, P or S, or two of them: for a double weapon with two damage figures one for each end
/// ("S/P"), else both at once (P and S: <see cref="CombatK.DamagePiercing"/> | <see cref="CombatK.DamageSlashing"/>,
/// B and P, and B and S, which baseitems has no code for: 6). Anything else (fire ...) is left to the base item.
/// The Special column is not applied.
/// </para>
/// </summary>
public static class ForkWeaponStats
{
    /// <summary>baseitems WeaponType codes are 1 piercing, 2 bludgeoning, 3 slashing, 4 piercing and slashing, 5 bludgeoning and piercing; 6 (here) bludgeoning and slashing.</summary>
    public const int BludgeoningSlashing = 6;

    /// <summary>The item int that picks one of a weapon's "a或b" choices (a hook sword's hook or blade, a poleaxe's piercing or slashing): 0 the first, 1 the second; unset the last.</summary>
    public const string ModeLocal = "OW_WEAPON_MODE";

    /// <summary>The statistics of this item: the base item's with its kind's figures for a Medium wielder and the main end; <paramref name="s"/> itself when the item has no kind (or the rules are classic).</summary>
    public static WeaponStats Of(World w, Item item, WeaponStats s)
    {
        if (s.Unarmed || s.Creature || s.BaseItem < 0) return s;
        if (ForkWeaponKind.Sheet(w) is null || !ForkClassRules.Pnp(w)) return s;
        int row = ForkWeaponKind.Row(w, item);
        int mode = item.Locals.Ints.TryGetValue(ModeLocal, out int m) ? m : -1;
        return row < 0 ? s : ForEnd(w, s with { KindRow = row, Mode = mode }, 3, false);
    }

    /// <summary>The figures of one end of a kind's weapon for a wielder of this size (CREATURE_SIZE_*).</summary>
    public static WeaponStats ForEnd(World w, WeaponStats s, int size, bool otherEnd)
    {
        if (s.KindRow < 0 || ForkWeaponKind.Sheet(w) is not { } t) return s;
        int row = s.KindRow;
        int end = otherEnd && s.IsDouble ? 1 : 0;
        string damage = Cell(t, row, size <= 2 ? "DmgS" : "DmgM");
        string typeText = Cell(t, row, "Type");
        // "1d4或1d6", "P或S": the wielder uses one of them. The damage's choices decide, the typeText goes with them when it names as many ("P/S").
        int choice = -1;
        if (damage.Contains('或')) { var options = damage.Split('或', StringSplitOptions.TrimEntries); choice = PickOf(s.Mode, options.Length); damage = options[choice]; if (!typeText.Contains('或') && Regex.Matches(typeText, "[BPS]").Count == options.Length) typeText = Regex.Matches(typeText, "[BPS]")[choice].Value; }
        if (typeText.Contains('或')) { var options = typeText.Split('或', StringSplitOptions.TrimEntries); typeText = options[PickOf(s.Mode, options.Length)]; }
        var parts = Split(damage);
        if (Dice(parts.Count > end ? parts[end] : parts.Count > 0 ? parts[0] : "") is var (n, die))
            s = s with { NumDice = n, Die = die };
        if (Lowest(Cell(t, row, "CritRange")) is > 0 and var low)
            s = s with { CritThreat = Math.Clamp(21 - low, 1, 20) };
        var mults = Split(Cell(t, row, "CritMult"));
        if (mults.Count > 0 && int.TryParse(mults[Math.Min(end, mults.Count - 1)], out int mult) && mult >= 1)
            s = s with { CritMult = mult };
        if (TypeOf(typeText, s.IsDouble && parts.Count > 1, end) is > 0 and var type)
            s = s with { Type = type };
        return s;
    }

    static int PickOf(int mode, int count) => mode < 0 || mode >= count ? count - 1 : mode;

    static string Cell(OpenWinter.Aurora.Formats.TwoDA t, int row, string column)
    {
        if (Array.IndexOf(t.Columns, column) < 0) return "";
        string cell = t.Get(row, column).Trim();
        return cell == "****" ? "" : cell;
    }

    static List<string> Split(string text) =>
        text.Length == 0 ? [] : text.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    static readonly Regex DiceText = new(@"^(\d+)\s*d\s*(\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"2d6" is (2, 6); a flat "3" is (3, 1); anything else (1d4 or 1d6 ...) null.</summary>
    static (int, int)? Dice(string text)
    {
        if (DiceText.Match(text) is { Success: true } m && int.Parse(m.Groups[1].Value) is var n && int.Parse(m.Groups[2].Value) is var die && n > 0 && die > 0) return (n, die);
        return int.TryParse(text, out int flat) && flat > 0 ? (flat, 1) : null;
    }

    /// <summary>The lowest number in "19" or "18/20" (a threat range written 18-20), or 0.</summary>
    static int Lowest(string text)
    {
        int lowest = 0;
        foreach (Match m in Regex.Matches(text, @"\d+"))
            if (int.Parse(m.Value) is > 1 and <= 20 and var v && (lowest == 0 || v < lowest)) lowest = v;
        return lowest;
    }

    /// <summary>A baseitems WeaponType from the table's B, P, S letters; 0 when the cell has none or says something else.</summary>
    static int TypeOf(string text, bool perEnd, int end)
    {
        var letters = Regex.Matches(text, "[BPS]").Select(m => m.Value[0]).ToList();
        if (letters.Count == 0) return 0;
        if (perEnd && letters.Count == 2) letters = [letters[end]];
        var set = new HashSet<char>(letters);
        return set.Count switch
        {
            1 => set.Contains('P') ? 1 : set.Contains('B') ? 2 : 3,
            2 when set.Contains('P') && set.Contains('S') => 4,
            2 when set.Contains('B') && set.Contains('P') => 5,
            2 => BludgeoningSlashing,
            _ => 0,
        };
    }
}
