using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Diseases by data (request 557, DMG p.292). A disease is a DISEASE effect whose integer 0 is the disease's id: a row of fork_disease.2da
/// when it has one, else the row of the original disease.2da (which stays as it was). fork_disease.2da: Id (any number; use 1000 and up so it
/// never meets a disease.2da row), Name, Dc (the first save, fixed; 0 = the DC the effect carries, which is the source's 10 + half its hit
/// dice + Constitution modifier when an attack gives it), DcSub (the daily save; empty = Dc), Incu (hours of incubation), Interval (hours
/// between saves, default 24), Cures (successful saves in a row's worth that end it, default 2; 0 = saves never cure it, only removal or
/// care does), Type_1..3 / Dam_1..3 / Dice_1..3 (the ability and dice of damage each failed save: the same columns as disease.2da), Script
/// (run on the creature at each failed daily save), ScriptIncu (run at the end of incubation if that save fails), Zero (a script run when
/// the damage leaves an ability at the minimum a score can have, 3 here: that is what zero is; the disease ends then, so the script can turn
/// the creature into something else, a wendigo or dust).
/// <para>The rest follows the original disease rules the engine already has: a Fortitude save each day after the incubation, a failed one
/// deals the damage (permanent, supernatural), two successful saves cure it, Remove Disease and the Heal skill cure it.</para>
/// <para><see cref="Care"/>: a healer's Heal check against the disease's DC. Until the next daily save the patient may use it in place of
/// the save (PHB, Heal: the patient takes the higher of the two).</para>
/// </summary>
public sealed record DiseaseDef(int Id, string Name, int Dc, int DcSub, int IncuHours, int IntervalHours, int Cures,
    (int Ability, int Count, int Sides)[] Damage, string Script, string ScriptIncu, string Zero)
{
    /// <summary>Request 767 item 6: a Dc cell like "10+HD/2+Cha", worked out from whoever gives the disease.</summary>
    public string DcFormula { get; init; } = "";
    /// <summary>An Incu cell like "1d3d" (days), "2d6h" (hours) or "1m" (minutes), rolled as it takes hold; empty: <see cref="IncuHours"/>.</summary>
    public string IncuRoll { get; init; } = "";
}

public static class ForkDisease
{
    public const string Table = "fork_disease", CareLocal = "OW_DISEASE_CARE";
    const int Floor = 3;

    /// <summary>The disease with this id, or null.</summary>
    public static DiseaseDef? Get(World w, int id)
    {
        if (id < 0) return null;
        var f = w.Resources.TwoDA(Table);
        for (int r = 0; r < f.RowCount; r++)
        {
            if (f.GetInt(r, "Id", -1) != id) continue;
            int dc = Math.Max(0, f.GetInt(r, "Dc", 0));
            string dcCell = f.Get(r, "Dc").Trim(), incu = f.Get(r, "Incu").Trim();
            return new DiseaseDef(id, f.Get(r, "Name"), dc, f.IsEmpty(r, "DcSub") ? dc : Math.Max(0, f.GetInt(r, "DcSub", 0)),
                Math.Max(0, f.GetInt(r, "Incu", 0)), Math.Max(1, f.IsEmpty(r, "Interval") ? 24 : f.GetInt(r, "Interval", 24)),
                f.IsEmpty(r, "Cures") ? 2 : Math.Max(0, f.GetInt(r, "Cures", 2)), Dice(f, r), f.Get(r, "Script"), f.Get(r, "ScriptIncu"), f.Get(r, "Zero"))
            {
                DcFormula = dcCell.Length > 0 && !int.TryParse(dcCell, out _) && dcCell != "****" ? dcCell : "",
                IncuRoll = incu.Length > 0 && !int.TryParse(incu, out _) && incu != "****" ? incu : "",
            };
        }
        var t = w.Resources.TwoDA("disease");
        if (id >= t.RowCount) return null;
        int first = t.GetInt(id, "First_Save", 10);
        return new DiseaseDef(id, t.Get(id, "Name"), first, t.GetInt(id, "Subs_Save", first), t.GetInt(id, "Incu_Hours", 1), 24, 2, Dice(t, id),
            t.Get(id, "24_Hour_Script"), t.Get(id, "End_Incu_Script"), "");
    }

    static (int, int, int)[] Dice(Aurora.Formats.TwoDA t, int r)
    {
        var list = new List<(int, int, int)>();
        for (int n = 1; n <= 3; n++)
            if (!t.IsEmpty(r, "Type_" + n) && t.GetInt(r, "Type_" + n, -1) is >= 0 and <= 5 and var ab)
                list.Add((ab, t.GetInt(r, "Dam_" + n, 0), t.GetInt(r, "Dice_" + n, 0)));
        return [.. list];
    }

    /// <summary>The DC of a formula for the one who gives the disease: numbers, HD, HD/2 and the ability modifiers Str..Cha, added.</summary>
    public static int SourceDc(World w, DiseaseDef d, Creature source)
    {
        int total = 0;
        foreach (var term in d.DcFormula.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int ability = Array.IndexOf(new[] { "STR", "DEX", "CON", "INT", "WIS", "CHA" }, term.ToUpperInvariant());
            total += term.ToUpperInvariant() switch
            {
                "HD" => source.TotalLevel,
                "HD/2" => source.TotalLevel / 2,
                _ when ability >= 0 => CreatureRules.AbilityModifier(w, source, ability),
                _ => int.TryParse(term, out int n) ? n : 0,
            };
        }
        return total;
    }

    /// <summary>The incubation in calendar milliseconds; <paramref name="random"/> gives 0..n-1.</summary>
    public static long IncuMs(World w, DiseaseDef d, Func<int, int> random)
    {
        string cell = d.IncuRoll.ToLowerInvariant();
        if (cell.Length == 0) return d.IncuHours * w.Clock.HourMs;
        long unit = w.Clock.HourMs;
        if (cell.EndsWith('d')) { unit *= 24; cell = cell[..^1]; }
        else if (cell.EndsWith('h')) cell = cell[..^1];
        else if (cell.EndsWith('m')) { unit = 60_000; cell = cell[..^1]; }
        int amount = 0;
        if (ForkAging.Dice(cell) is { } dice) for (int i = 0; i < dice.Count; i++) amount += random(dice.Faces) + 1;
        else int.TryParse(cell, out amount);
        return amount * unit;
    }

    /// <summary>The save DC a disease first asks for.</summary>
    public static int FirstDc(DiseaseDef d, int carried) => carried > 0 ? carried : d.Dc > 0 ? d.Dc : 10;

    /// <summary>Whether the damage has taken one of the disease's abilities down to the least a score can be.</summary>
    public static bool Zeroed(World w, Creature c, DiseaseDef d) =>
        d.Zero.Length > 0 && d.Damage.Any(x => CreatureRules.AbilityScore(w, c, x.Ability) <= Floor);

    /// <summary>The healer's Heal check the patient may use at the next daily save (kept if higher), or 0.</summary>
    public static int Care(Creature patient) => patient.Locals.Ints.GetValueOrDefault(CareLocal);

    public static void GiveCare(Creature patient, int total)
    {
        if (total > Care(patient)) { patient.Locals.Ints[CareLocal] = total; patient.Locals.Touch(CareLocal); }
    }

    public static int TakeCare(Creature patient)
    {
        int v = Care(patient);
        if (v != 0) patient.Locals.Ints.Remove(CareLocal);
        return v;
    }
}
