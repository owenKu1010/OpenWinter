using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Which proficiency a weapon asks for under the tabletop rules (request 509; PHB p.113-114): simple, martial or exotic
/// weapon proficiency, and -4 on attacks with it for anyone who has none of the feats that count. The original game's
/// baseitems rows name them in ReqFeat0-4, and where nothing here names the weapon those still decide
/// (<see cref="CreatureCombatRules.Attack"/>); the shipped 507 data leaves them empty. This answers from the module's tables
/// and wins over ReqFeat: a weapon of fork_weapons.2da by its own Prof column (Simple, Martial, Exotic), any other by its
/// base item's row in fork_weaponprof.2da.
/// <para>
/// fork_weaponprof.2da: <c>BaseItem</c>, <c>Category</c> (Simple, Martial, Exotic, or 1, 2, 3), <c>Feat</c> (the feat that
/// category asks for instead of the usual 46 simple, 45 martial, 44 exotic; empty for the usual), <c>Also</c> (more feats,
/// separated by spaces or commas, that do as well: the wizard's, the elf's, the monk's proficiency in a few weapons).
/// A weapon the tables don't name, and the classic rules, are as they were. Only the attack roll is affected; nothing
/// keeps a creature from wielding a weapon it isn't proficient with.
/// </para>
/// </summary>
public static class ForkWeaponProf
{
    public const string Table = "fork_weaponprof";
    public const int FeatExotic = 44, FeatMartial = 45, FeatSimple = 46;

    static int CategoryFeat(string category) => category.Trim().ToLowerInvariant() switch
    {
        "simple" or "1" => FeatSimple,
        "martial" or "2" => FeatMartial,
        "exotic" or "3" => FeatExotic,
        _ => -1,
    };

    static string Cell(OpenWinter.Aurora.Formats.TwoDA t, int row, string column) => Array.IndexOf(t.Columns, column) >= 0 ? t.Get(row, column).Trim() : "";

    static bool Familiar(OpenWinter.Aurora.Formats.TwoDA t, int row, Creature c)
    {
        foreach (string part in Cell(t, row, "MartialRace").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(part, out int race) && c.CountsAsRace(race)) return true;
        return int.TryParse(Cell(t, row, "FamiliarFeat"), out int feat) && c.Feats.Contains(feat);
    }

    /// <summary>Request 698: the attack penalty (row column GroundPenalty) of a weapon used by one not in flight (the footbow), as a positive number.</summary>
    public static int GroundPenalty(World w, Creature c, Item? weapon)
    {
        if (weapon == null || !ForkClassRules.Pnp(w) || ForkWeaponKind.Sheet(w) is not { } kinds || ForkWeaponKind.Row(w, weapon) is not (>= 0 and var row)) return 0;
        return int.TryParse(Cell(kinds, row, "GroundPenalty"), out int p) && !ForkFlightClips.Aloft(c) ? Math.Abs(p) : 0;
    }

    /// <summary>The feats any one of which makes the creature proficient with this weapon; empty when none is asked (or the rules are classic).</summary>
    /// <param name="wielder">Request 698: one familiar with this exotic weapon (row columns MartialRace, FamiliarFeat) needs only martial proficiency.</param>
    public static int[] Feats(World w, Item? weapon, Creature? wielder = null)
    {
        if (weapon == null || !ForkClassRules.Pnp(w)) return Array.Empty<int>();
        if (ForkWeaponKind.Sheet(w) is { } kinds && ForkWeaponKind.Row(w, weapon) is var row and >= 0 && Array.IndexOf(kinds.Columns, "Prof") >= 0
            && CategoryFeat(kinds.Get(row, "Prof")) is >= 0 and var own)
            return own == FeatExotic && wielder != null && Familiar(kinds, row, wielder) ? new[] { FeatMartial, FeatExotic } : new[] { own };
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
        {
            if (t.GetInt(i, "BaseItem", -1) != weapon.BaseItem) continue;
            int feat = t.GetInt(i, "Feat", -1) is >= 0 and var over ? over : CategoryFeat(t.Get(i, "Category"));
            var feats = new List<int>();
            if (feat >= 0) feats.Add(feat);
            foreach (string part in (t.ColumnIndex("Also") >= 0 ? t.Get(i, "Also") : "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(part, out int also)) feats.Add(also);
            return feats.ToArray();
        }
        return Array.Empty<int>();
    }
}
