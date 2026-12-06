namespace OpenWinter.Game.Rules;

/// <summary>
/// How the character sheet folds feats of one kind: feat.2da MASTERFEAT names the kind (masterfeats.2da: Weapon Focus,
/// Improved Critical, Weapon Specialization...), and a weapon's feats of that kind are told by the weapon's proficiency
/// (the base item's ReqFeat columns: Simple, Martial, Exotic), so a new weapon's Weapon Focus lands with the others.
/// </summary>
public static class FeatFamilies
{
    static readonly string[] WeaponFeatColumns =
    [
        "WeaponFocusFeat", "EpicWeaponFocusFeat", "WeaponSpecializationFeat", "EpicWeaponSpecializationFeat",
        "WeaponImprovedCriticalFeat", "EpicWeaponOverwhelmingCriticalFeat", "EpicWeaponDevastatingCriticalFeat", "WeaponOfChoiceFeat",
    ];

    /// <summary>The kind's name from masterfeats.2da; empty without one.</summary>
    public static string MasterName(World w, int master)
    {
        if (master < 0) return "";
        var t = w.Resources.TwoDA("masterfeats");
        return master < t.RowCount && t.GetInt(master, "STRREF", -1) is >= 0 and var strref ? w.Resources.TlkString((uint)strref) : "";
    }

    /// <summary>"Simple", "Martial" or "Exotic" for a feat of a weapon (it is one of a base item's focus, specialization, critical... feats); "" otherwise.</summary>
    public static string Tier(World w, int feat)
    {
        var items = w.Resources.TwoDA("baseitems");
        var feats = w.Resources.TwoDA("feat");
        for (int row = 0; row < items.RowCount; row++)
        {
            bool owns = false;
            foreach (var column in WeaponFeatColumns)
                if (items.ColumnIndex(column) >= 0 && !items.IsEmpty(row, column) && items.GetInt(row, column, -1) == feat) { owns = true; break; }
            if (!owns) continue;
            for (int i = 0; i < 5; i++)
            {
                string column = "ReqFeat" + i;
                if (items.ColumnIndex(column) < 0 || items.IsEmpty(row, column)) continue;
                int req = items.GetInt(row, column, -1);
                if (req < 0 || req >= feats.RowCount) continue;
                string label = feats.Get(req, "LABEL");
                if (label.StartsWith("WeapProfSim", StringComparison.OrdinalIgnoreCase)) return "Simple";
                if (label.StartsWith("WeapProfMar", StringComparison.OrdinalIgnoreCase)) return "Martial";
                if (label.StartsWith("WeapProfEx", StringComparison.OrdinalIgnoreCase)) return "Exotic";
            }
            return "";
        }
        return "";
    }
}
