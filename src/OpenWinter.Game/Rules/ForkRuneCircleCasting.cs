using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The rune circles that change how magic works (request 534; Races of Stone p.168), beside the bonus kinds. It knows a circle by what
/// stands in the area: a placeable tagged OW_RUNECIRCLE with the label and radius in its locals, and who gets it by the Races cell of
/// fork_runecircle.2da (empty: everyone). In a <c>healing</c> circle conjuration (healing) spells go off maximized; in a <c>dwarfhome</c>
/// circle spells are quickened (the once-a-round limit as ever); a <c>gnomesong</c> circle gives its casters' illusions +1 to the save DC;
/// in a <c>deepcavern</c> circle a dwarf's or gnome's summonings are augmented; in a <c>goliathrage</c> circle a rage leaves no fatigue
/// (an effect tagged OW_RAGE_FATIGUE doesn't take). What a circle lets a creature do (gnomecharm, goliathword) is for scripts, with
/// OW_InRuneCircle. Tabletop rules.
/// </summary>
public static class ForkRuneCircleCasting
{
    const string CircleTag = "OW_RUNECIRCLE", LabelLocal = "OW_RUNECIRCLE_LABEL", RadiusLocal = "OW_RUNECIRCLE_RADIUS", Table = "fork_runecircle";
    const float FeetToMetres = 0.3048f;
    const int SubschoolHealing = 0x40, RaceDwarf = 0, RaceGnome = 2;

    /// <summary>Whether the creature stands in a circle of that label and is one it works for.</summary>
    public static bool Stands(World w, Creature c, string label)
    {
        if (w.ClassicRules || !Combat.ForkClassRules.Pnp(w) || c.Area is not { } area || c.IsDead) return false;
        foreach (var o in area.Objects)
        {
            if (o is not Placeable { IsDestroyed: false, Tag: CircleTag, CurrentHitPoints: > 0 } p
                || !p.Locals.Strings.TryGetValue(LabelLocal, out var said) || !said.Equals(label, StringComparison.OrdinalIgnoreCase)) continue;
            float reach = Math.Max(0, p.Locals.Ints.GetValueOrDefault(RadiusLocal)) * FeetToMetres;
            if (Vector2.Distance(new(p.Position.X, p.Position.Y), new(c.Position.X, c.Position.Y)) <= reach && WorksFor(w, c, label)) return true;
        }
        return false;
    }

    static bool WorksFor(World w, Creature c, string label)
    {
        var t = w.Resources.TwoDA(Table);
        var races = w.Resources.TwoDA("racialtypes");
        for (int r = 0; r < t.RowCount; r++)
        {
            if (!t.Get(r, "Label").Trim().Equals(label, StringComparison.OrdinalIgnoreCase)) continue;
            string cell = t.Get(r, "Races").Trim();
            if (cell.Length == 0 || cell == "****") return true;
            foreach (var part in cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(part, out int n)) { if (c.IsRace(n)) return true; continue; }
                for (int i = 0; i < races.RowCount; i++)
                    if (races.Get(i, "Label").Equals(part, StringComparison.OrdinalIgnoreCase) && c.IsRace(i)) return true;
            }
            return false;
        }
        return true;
    }

    /// <summary>Quicken, free, for a spell cast in a dwarf-home circle.</summary>
    public static int Quicken(World w, Creature c) => Stands(w, c, "dwarfhome") ? NwRules.MetaQuicken : 0;

    /// <summary>Maximize, free, for a conjuration (healing) spell cast in a healing circle.</summary>
    public static int Maximize(World w, Creature c, int spell)
    {
        var spells = w.Resources.TwoDA("prc_spells");
        if (spell < 0 || spell >= spells.RowCount || (CreatureRules.Hex(spells.Get(spell, "Subschool")) & SubschoolHealing) == 0) return 0;
        return Stands(w, c, "healing") ? NwRules.MetaMaximize : 0;
    }

    public static int SaveDc(World w, Creature c, int spell) =>
        Spells.SpellTable.SchoolLetter(w, spell, c).Equals("I", StringComparison.OrdinalIgnoreCase) && Stands(w, c, "gnomesong") ? 1 : 0;

    public static bool AugmentsSummons(World w, Creature master) => (master.IsRace(RaceDwarf) || master.IsRace(RaceGnome)) && Stands(w, master, "deepcavern");

    [Nwnx.NwnxFunc("OpenWinter", "InRuneCircle")]
    static void InCircle(Nwnx.NwnxCall n)
    {
        string label = n.PopString();
        n.Push(n.PopObject<Creature>() is { } c && Stands(n.World, c, label.Trim()) ? 1 : 0);
    }
}
