using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Energy immunity and vulnerability that a race has (request 403; Monster Manual 3.5 p.70 on, true dragons: a red dragon
/// is immune to fire and takes half as much again from cold). fork_race_energy.2da, one row for each race and energy:
/// Race (racialtypes row), Type (DAMAGE_TYPE bits: 16 acid, 32 cold, 128 electrical, 256 fire, 2048 sonic; a sum for more
/// than one), Immune (1 = immune: 100 percent), Vulnerable (percent more damage taken, 50 for the books' vulnerability).
/// Read as an item's immunity is, so it counts everywhere damage does. The row is chosen by the creature's race, or the one
/// laid over it (<see cref="ForkRaceOverlay"/>), or <see cref="ForkDragons.KinLocal"/>; it counts for all of them that apply.
/// Without the table, or under the classic rules, nothing changes.
/// </summary>
public static class ForkRaceEnergy
{
    public const string Table = "fork_race_energy";

    /// <summary>The percent of a damage type the creature's race takes off (positive) or adds (negative).</summary>
    public static int Percent(World w, GameObject? o, int damageType)
    {
        if (o is not Creature c || !Combat.ForkClassRules.Pnp(w)) return 0;
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) return 0;
        int race = c.Race, overlay = ForkRaceOverlay.TraitRace(c), kin = c.Locals.Ints.GetValueOrDefault(ForkDragons.KinLocal, -1), pct = 0;
        for (int i = 0; i < t.RowCount; i++)
        {
            int row = t.GetInt(i, "Race", -1);
            if (row < 0 || row != race && row != overlay && row != kin || (t.GetInt(i, "Type", 0) & damageType) == 0) continue;
            if (t.GetInt(i, "Immune", 0) != 0) pct += 100;
            pct -= t.GetInt(i, "Vulnerable", 0);
        }
        return pct;
    }
}
