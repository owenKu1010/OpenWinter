using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The monster table (a fork addition, request 200, fork_burrow's way widened): fork_monster.2da gives the stock, PRC and
/// module creatures what the fork's systems read from creature locals, without changing their blueprints. A creature the
/// rules play (not a player's), entering the world under the tabletop rules, takes its kind's row: by blueprint first
/// (ResRef), then by appearance (Appearance, on a row whose ResRef is ****). Each filled column becomes its local, unless
/// the creature has that local already (a blueprint's or a script's is kept). Classic rules fill nothing.
/// <para>Columns and the locals they fill: <see cref="IntColumns"/> (whole numbers; 0 and **** give nothing),
/// <see cref="StringColumns"/> (text), Vars (any further locals, "NAME=3;OTHER=fire": a whole number is an int local,
/// anything else a string). Reach left empty on a matched row of a Large or bigger creature takes the book's reach for
/// its size (MM p.314 / PHB p.149): tall 10, 15, 20, 30 feet for Large, Huge, Gargantuan, Colossal; with Long 1 (a long
/// creature: a horse, a dragon) 5, 10, 15, 20.</para>
/// fork_burrow.2da stays and fills what this table left unset.
/// </summary>
public static class ForkMonster
{
    public const string Table = "fork_monster";

    /// <summary>Whole-number columns and the creature locals they fill.</summary>
    public static readonly (string Column, string Local)[] IntColumns =
    {
        ("Speed", "OW_SPEED"), ("Fly", ForkFlight.SpeedLocal), ("FlyMan", ForkFlight.ManeuverLocal), ("Hover", ForkFlight.HoverLocal),
        ("Glide", ForkFlight.GlideLocal), ("Climb", "OW_CLIMB_SPEED"), ("Swim", "OW_SWIM"), ("Burrow", CreatureRules.BurrowSpeedLocal),
        ("Tremor", ForkBurrow.TremorLocal), ("Hunts", ForkBurrow.HuntsLocal), ("Reach", "OW_REACH"),
        ("Darkvision", "OW_DARKVISION"), ("LowLight", ForkSenses.LowLightName), ("Blindsense", ForkSenses.BlindsenseName),
        ("Blindsight", ForkSenses.BlindsightName), ("ColdSave", "OW_COLD_SAVE"), ("HeatSave", "OW_HEAT_SAVE"),
        ("ColdProt", "OW_COLD_PROT"), ("HeatProt", "OW_HEAT_PROT"), ("NoBreath", "OW_NO_BREATH"), ("WaterBreath", "OW_WATERBREATH"),
        ("NoHands", ForkNoHands.Local),
    };

    /// <summary>Text columns and the creature string locals they fill.</summary>
    public static readonly (string Column, string Local)[] StringColumns =
    {
        ("Type", "OW_TYPE"), ("Subtype", ForkRaceGaps.SubtypeLocal), ("Home", "OW_HOME_PLANE"),
    };

    /// <summary>The row for the creature: its blueprint's, else its appearance's (on a row without a blueprint); -1 for none.</summary>
    public static int Row(World w, Creature c)
    {
        var table = w.Resources.TwoDA(Table);
        int found = -1;
        for (int r = 0; r < table.RowCount; r++)
        {
            string blueprint = table.Get(r, "ResRef").Trim();
            if (blueprint.Length > 0 && c.ResRef.Length > 0 && blueprint.Equals(c.ResRef, StringComparison.OrdinalIgnoreCase)) return r;
            if (found < 0 && blueprint.Length == 0 && table.GetInt(r, "Appearance", -1) == c.AppearanceType) found = r;
        }
        return found;
    }

    /// <summary>The book's reach in feet for a size (CREATURE_SIZE_*: 4 Large to 7 Colossal), tall or long; 0 below Large.</summary>
    public static int SizeReach(int size, bool longBody) => size switch
    {
        4 => longBody ? 5 : 10,
        5 => longBody ? 10 : 15,
        6 => longBody ? 15 : 20,
        >= 7 => longBody ? 20 : 30,
        _ => 0,
    };

    /// <summary>Fills a creature's unset locals from its row (tabletop rules, a creature that isn't a player's).</summary>
    public static void FromTable(World w, Creature c)
    {
        if (c.Player != null || c.IsPC || !ForkRaceGaps.Tabletop(w)) return;
        int row = Row(w, c);
        if (row < 0) return;
        var table = w.Resources.TwoDA(Table);
        var ints = c.Locals.Ints;
        var strings = c.Locals.Strings;
        foreach (var (column, local) in IntColumns)
            if (Number(table.Get(row, column), out int v) && v != 0 && !ints.ContainsKey(local)) ints[local] = v;
        foreach (var (column, local) in StringColumns)
            if (table.Get(row, column).Trim() is { Length: > 0 } s && !strings.ContainsKey(local)) strings[local] = s;
        if (!ints.ContainsKey("OW_REACH") && table.Get(row, "Reach").Trim().Length == 0
            && SizeReach(c.Size, table.GetInt(row, "Long", 0) != 0) is > 0 and var reach)
            ints["OW_REACH"] = reach;
        foreach (var pair in table.Get(row, "Vars").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = pair.IndexOf('=');
            if (eq <= 0) continue;
            string name = pair[..eq].Trim(), value = pair[(eq + 1)..].Trim();
            if (name.Length == 0 || ints.ContainsKey(name) || strings.ContainsKey(name)) continue;
            if (Number(value, out int n)) ints[name] = n; else strings[name] = value;
        }
        TemplatesAndForm(w, c, table, row);
    }

    /// <summary>The creature's integer that says its row's Templates and Form were laid already (kept with the creature, so a load doesn't redo them).</summary>
    public const string LaidLocal = "OW_MONSTER_TEMPLATED";

    /// <summary>
    /// Request 372: the row's Templates (fork_template labels, ";") are laid on the creature with <see cref="ForkTemplates.Apply"/>
    /// (one it has already, or can't take for its race or type or beside another, is passed over), then its Form (a fork_form
    /// label) is taken with <see cref="ForkForms.Shift"/> (empty: none; already in it: left). Once per creature.
    /// </summary>
    static void TemplatesAndForm(World w, Creature c, OpenWinter.Aurora.Formats.TwoDA table, int row)
    {
        string templates = table.Get(row, "Templates").Trim(), form = table.Get(row, "Form").Trim();
        if ((templates.Length == 0 || templates == "****") && (form.Length == 0 || form == "****")) return;
        if (c.Locals.Ints.ContainsKey(LaidLocal)) return;
        c.Locals.Ints[LaidLocal] = 1;
        foreach (string label in templates.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (label != "****") ForkTemplates.Apply(w, c, label);
        if (form.Length > 0 && form != "****") ForkForms.Shift(w, c, form);
    }

    /// <summary>A 2DA whole number: decimal or 0x hex.</summary>
    static bool Number(string s, out int v)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(s.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out v);
        return int.TryParse(s, out v);
    }
}
