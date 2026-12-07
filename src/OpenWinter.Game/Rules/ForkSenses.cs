using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Senses a class, a feat or a passing effect gives (tabletop rules). fork_darkvision.2da (Feat, Class, MinLevel, Feet,
/// Extra): darkvision of Feet to one who has none, Extra more feet to one who has. And senses by name: the creature
/// local, or an effect on it tagged with the name ("OW_LOWLIGHT") or the name, an underscore and a number (blindsight of 60 feet), which
/// goes when the effect does: OW_LOWLIGHT low-light vision, OW_AUTOSEARCH searching as if looking, OW_BLINDSENSE feet
/// within which it knows where a creature is (either rules), OW_BLINDSIGHT feet within which nothing hides from it.
/// </summary>
public static class ForkSenses
{
    public const string DarkvisionTable = "fork_darkvision";
    public const string LowLightName = "OW_LOWLIGHT", AutoSearchName = "OW_AUTOSEARCH", BlindsenseName = "OW_BLINDSENSE", BlindsightName = "OW_BLINDSIGHT";

    /// <summary>The largest number the creature has under the name: its local, or its effects' tags (a bare tag counts 1).</summary>
    public static int Named(Creature c, string name)
    {
        int best = c.Locals.Ints.GetValueOrDefault(name);
        foreach (var e in c.Effects)
        {
            if (!e.Tag.StartsWith(name, StringComparison.Ordinal)) continue;
            if (e.Tag.Length == name.Length) best = Math.Max(best, 1);
            else if (e.Tag[name.Length] == '_' && int.TryParse(e.Tag.AsSpan(name.Length + 1), out int n)) best = Math.Max(best, n);
        }
        return best;
    }

    public const string StageTable = "fork_visionhd";

    /// <summary>
    /// What fork_visionhd.2da (Feat, MinHD, DarkVision, LowLightMult, BlindSense; request 426) gives the creature at its Hit Dice: for
    /// each feat it has, the row with the largest MinHD it reaches; the farthest darkvision and blindsense (feet) and the largest
    /// low-light multiple (2 and up) of those rows. Tabletop vision rules only.
    /// </summary>
    public static (int Dark, int LowLight, int Blind) Stage(World w, Creature c)
    {
        if (!w.Pnp(PnpRule.Vision)) return default;
        var t = w.Resources.TwoDA(StageTable);
        if (t.RowCount == 0) return default;
        int hd = Math.Max(c.TotalLevel, ForkMonsterClass.HitDice(w, c));
        var best = new Dictionary<int, int>();   // feat -> the row with the most MinHD that fits
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1), min = t.GetInt(r, "MinHD", 0);
            if (feat < 0 || hd < min || !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (!best.TryGetValue(feat, out int at) || min >= t.GetInt(at, "MinHD", 0)) best[feat] = r;
        }
        int dark = 0, low = 0, blind = 0;
        foreach (int r in best.Values)
        {
            dark = Math.Max(dark, t.GetInt(r, "DarkVision", 0));
            low = Math.Max(low, t.GetInt(r, "LowLightMult", 0));
            blind = Math.Max(blind, t.GetInt(r, "BlindSense", 0));
        }
        return (dark, low >= 2 ? low : 0, blind);
    }

    public static bool LowLight(World w, Creature c) => w.Pnp(PnpRule.Vision) && (Named(c, LowLightName) > 0 || Stage(w, c).LowLight >= 2);

    public static bool AutoSearch(World w, Creature c) => ForkRaceGaps.Tabletop(w) && Named(c, AutoSearchName) > 0;

    public static int BlindsightFeet(World w, Creature c) => w.Pnp(PnpRule.Vision) ? Math.Max(Math.Max(0, Named(c, BlindsightName)), Combat.ForkCombatFocus.Blindsight(w, c)) : 0;

    /// <summary>Feet within which the creature knows where another is without seeing or hearing it: its blindsense, or its blindsight by name.</summary>
    public static int PinpointFeet(World w, Creature c) =>
        Math.Max(Math.Max(Math.Max(Math.Max(0, Named(c, BlindsenseName)), BlindsightFeet(w, c)), Stage(w, c).Blind), ForkDeadFeats.Blindsense(w, c));

    /// <summary>
    /// Request 456, 14: whether a fork_darkvision row that fits the creature names <paramref name="feat"/> in its optional Replaces column
    /// (feat numbers split by , or |): the feat a class's feat table gives (228) then doesn't count as the creature's own darkvision,
    /// unless its race gives it too, and the row's Feet and Extra work as for one that had none.
    /// </summary>
    public static bool ReplacesFeat(World w, Creature c, int feat)
    {
        var t = w.Resources.TwoDA(DarkvisionTable);
        if (t.RowCount == 0 || !w.Pnp(PnpRule.Vision) || t.ColumnIndex("Replaces") < 0) return false;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.Get(r, "Replaces") is not { Length: > 0 } list || list == "****") continue;
            if (!list.Split(',', '|', ' ').Any(x => int.TryParse(x, out int n) && n == feat)) continue;
            int rf = t.GetInt(r, "Feat", -1), cls = t.GetInt(r, "Class", -1);
            if (rf < 0 && cls < 0) continue;
            if (rf >= 0 && !CreatureRules.HasFeat(w, c, rf, ignoreUses: true)) continue;
            if (cls >= 0 && CreatureRules.EffectiveClassLevel(c, cls) < Math.Max(1, t.GetInt(r, "MinLevel", 1))) continue;
            return true;
        }
        return false;
    }

    /// <summary>The darkvision in feet once the table's rows are counted, given what the creature has without them.</summary>
    public static int Darkvision(World w, Creature c, int has)
    {
        if (has == int.MaxValue || !w.Pnp(PnpRule.Vision)) return has;
        has = Math.Max(has, Stage(w, c).Dark);
        var t = w.Resources.TwoDA(DarkvisionTable);
        if (t.RowCount == 0) return has;
        var rows = new List<(int Feet, int Extra)>();
        for (int r = 0; r < t.RowCount; r++)
        {
            int feat = t.GetInt(r, "Feat", -1), cls = t.GetInt(r, "Class", -1);
            if (feat < 0 && cls < 0) continue;
            if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
            if (cls >= 0 && CreatureRules.EffectiveClassLevel(c, cls) < Math.Max(1, t.GetInt(r, "MinLevel", 1))) continue;
            rows.Add((t.GetInt(r, "Feet", 0), t.GetInt(r, "Extra", 0)));
        }
        if (rows.Count == 0) return has;
        // one that has none takes the farthest a row gives; every other row finds it already there and adds its Extra
        int giver = -1;
        if (has <= 0)
        {
            for (int i = 0; i < rows.Count; i++) if (rows[i].Feet > 0 && (giver < 0 || rows[i].Feet > rows[giver].Feet)) giver = i;
            if (giver < 0) return has;
            has = rows[giver].Feet;
        }
        for (int i = 0; i < rows.Count; i++) if (i != giver) has += rows[i].Extra;
        return has;
    }
}
