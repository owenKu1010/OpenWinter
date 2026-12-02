using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What a master's classes and feats change about its familiar (a fork addition, request 108; tabletop rules only - under
/// the classic ones a familiar is the original's). fork_familiar.2da, one change a row:
///
/// Feat, Class, MinLevel - who gets the row: a master with the feat (when filled in) and with MinLevel levels of the
/// class (when filled in; at least one).
/// Kind and Value -
///   LEVELS      the class's levels count for the familiar's level as wizard and sorcerer levels do (Class is needed);
///   RACE        the familiar's racial type becomes Value (an aberration);
///   SIZE        its size goes up Value steps (down for a negative one);
///   APPEARANCE  it looks like appearance.2da row Value;
///   SCRIPT      nothing by itself: only the Script runs (a template, an ability);
///   MASTERSAVE  the master's saves against spells go up by Value while the familiar is alive and within Range feet
///               (5 without it) - against every spell, or with Param only those of the descriptors there
///               (prc_spells.2da Descriptor bits, hexadecimal: 0x10000 mind-affecting);
///   PICKS       the master may choose Value of the rows of this Group (the highest such row it meets counts).
/// Script - run on the familiar once it has appeared, after its own spawn script, with the row in OW_FAMILIAR_ROW.
/// Group - a row with a group number is a choice: it counts only once the master has picked it (FamiliarPick; kept
/// with the master in OW_FAMILIAR_PICKS and read at each summoning, so summoning again takes a new choice).
/// </summary>
public static class ForkFamiliar
{
    public const string Table = "fork_familiar", PicksLocal = "OW_FAMILIAR_PICKS", RowLocal = "OW_FAMILIAR_ROW";
    public const int Done = 1, Classic = 2, NotOffered = 3, GroupFull = 4, NotCreature = -1;
    const float FeetToMetres = 0.3048f;

    static bool On(World w) => ForkRaceGaps.Tabletop(w) && w.Resources.TwoDA(Table).RowCount > 0;

    static bool Meets(World w, Creature master, Aurora.Formats.TwoDA t, int r)
    {
        if (t.Get(r, "Kind").Length == 0) return false;
        if (t.GetInt(r, "Feat", -1) is >= 0 and var feat && !master.Feats.Contains(feat)) return false;
        if (t.GetInt(r, "Class", -1) is >= 0 and var cls && CreatureRules.ClassLevel(master, cls) < Math.Max(1, t.GetInt(r, "MinLevel", 1))) return false;
        return true;
    }

    /// <summary>The rows the master has picked, whether or not they still count.</summary>
    public static List<int> Picked(Creature master) =>
        master.Locals.Strings.GetValueOrDefault(PicksLocal, "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out int r) ? r : -1).Where(r => r >= 0).Distinct().ToList();

    /// <summary>How many rows of a group the master may pick.</summary>
    public static int Allowed(World w, Creature master, int group)
    {
        if (!On(w) || group <= 0) return 0;
        var t = w.Resources.TwoDA(Table);
        int best = 0;
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Kind") == "PICKS" && t.GetInt(r, "Group", 0) == group && Meets(w, master, t, r))
                best = Math.Max(best, t.GetInt(r, "Value", 1));
        return best;
    }

    /// <summary>The rows the master may pick from now: choices it meets, of groups it has picks in.</summary>
    public static List<int> Options(World w, Creature master)
    {
        var found = new List<int>();
        if (!On(w)) return found;
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Kind") != "PICKS" && t.GetInt(r, "Group", 0) is > 0 and var group && Meets(w, master, t, r) && Allowed(w, master, group) > 0)
                found.Add(r);
        return found;
    }

    /// <summary>Picks a row for the master's familiar, or takes the pick back. It counts from the next summoning.</summary>
    public static int Pick(World w, Creature master, int row, bool on)
    {
        if (!ForkRaceGaps.Tabletop(w)) return Classic;
        var picked = Picked(master);
        if (!on) picked.Remove(row);
        else
        {
            if (!Options(w, master).Contains(row)) return NotOffered;
            if (!picked.Contains(row))
            {
                var t = w.Resources.TwoDA(Table);
                int group = t.GetInt(row, "Group", 0);
                var live = Options(w, master);
                if (picked.Count(p => live.Contains(p) && t.GetInt(p, "Group", 0) == group) >= Allowed(w, master, group)) return GroupFull;
                picked.Add(row);
            }
        }
        if (picked.Count == 0) master.Locals.Strings.Remove(PicksLocal);
        else master.Locals.Strings[PicksLocal] = string.Join(",", picked);
        master.Locals.Touch(PicksLocal);
        return Done;
    }

    /// <summary>
    /// The rows that count for the master's familiar: those it meets, and of the choices those it picked - no more of a
    /// group than it may now pick (the earliest picks stay).
    /// </summary>
    public static List<int> Rows(World w, Creature master)
    {
        var found = new List<int>();
        if (!On(w)) return found;
        var t = w.Resources.TwoDA(Table);
        var picked = Picked(master);
        var used = new Dictionary<int, int>();
        var chosen = new HashSet<int>();
        foreach (int p in picked)
        {
            if (p >= t.RowCount || t.Get(p, "Kind") == "PICKS" || !Meets(w, master, t, p)) continue;
            int group = t.GetInt(p, "Group", 0);
            if (group <= 0 || used.GetValueOrDefault(group) >= Allowed(w, master, group)) continue;
            used[group] = used.GetValueOrDefault(group) + 1;
            chosen.Add(p);
        }
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.Get(r, "Kind") == "PICKS") continue;
            if (t.GetInt(r, "Group", 0) > 0 ? chosen.Contains(r) : Meets(w, master, t, r)) found.Add(r);
        }
        return found;
    }

    /// <summary>
    /// The familiar's level: the engine's own (the tabletop familiar's classes, <see cref="FamiliarStats.Level"/>, or
    /// wizard and sorcerer levels), and by the table the levels of other classes not counted already.
    /// </summary>
    public static int Level(World w, Creature master)
    {
        bool engine = FamiliarTables.PnpAvailable(w);
        int level = engine ? FamiliarStats.Level(w, master) : CreatureRules.AssociateLevel(w, master, NwRules.AssociateFamiliar);
        if (!On(w)) return level;
        var t = w.Resources.TwoDA(Table);
        var counted = engine ? new HashSet<int>(FamiliarStats.CountedClasses(w, master)) : new HashSet<int> { NwRules.ClassWizard, NwRules.ClassSorcerer };
        foreach (int r in Rows(w, master))
            if (t.Get(r, "Kind") == "LEVELS" && t.GetInt(r, "Class", -1) is >= 0 and var cls && counted.Add(cls))
                level += CreatureRules.ClassLevel(master, cls);
        return level;
    }

    /// <summary>Changes a familiar just made, before it enters the area: its racial type, size and look.</summary>
    public static void Shape(World w, Creature master, Creature familiar)
    {
        if (!On(w)) return;
        var t = w.Resources.TwoDA(Table);
        foreach (int r in Rows(w, master))
        {
            int value = t.GetInt(r, "Value", 0);
            switch (t.Get(r, "Kind"))
            {
                case "RACE": if (value >= 0) familiar.Race = (ushort)value; break;
                case "SIZE": familiar.Size = Math.Clamp(familiar.Size + value, 1, 7); break;
                case "APPEARANCE": if (value >= 0) familiar.AppearanceType = value; break;
            }
        }
    }

    /// <summary>Runs the rows' scripts on a familiar that has appeared.</summary>
    public static void Arrived(World w, Creature master, Creature familiar)
    {
        if (!On(w)) return;
        var t = w.Resources.TwoDA(Table);
        foreach (int r in Rows(w, master))
        {
            if (t.Get(r, "Script") is not { Length: > 0 } script) continue;
            familiar.Locals.Ints[RowLocal] = r;
            try { w.Scripts?.Run(script.ToLowerInvariant(), familiar.Id); }
            finally { familiar.Locals.Ints.Remove(RowLocal); }
        }
    }

    /// <summary>What the master's saves against a spell gain from its familiar being near (MASTERSAVE rows; the best one).</summary>
    public static int MasterSaveBonus(World w, Creature master, int spell)
    {
        if (spell < 0 || !On(w)) return 0;
        var t = w.Resources.TwoDA(Table);
        int best = 0;
        Creature? familiar = null;
        foreach (int r in Rows(w, master))
        {
            if (t.Get(r, "Kind") != "MASTERSAVE") continue;
            if (t.Get(r, "Param") is { Length: > 0 } bits)
            {
                var spells = w.Resources.TwoDA("prc_spells");
                if (spell >= spells.RowCount || (CreatureRules.Hex(spells.Get(spell, "Descriptor")) & CreatureRules.Hex(bits)) == 0) continue;
            }
            familiar ??= w.AllObjects.OfType<Creature>().FirstOrDefault(f =>
                f.Master == master.Id && f.AssociateType == NwRules.AssociateFamiliar && !f.IsDestroyed && !f.IsDead);
            if (familiar == null) return 0;
            float range = t.GetFloat(r, "Range", 5f) * FeetToMetres;
            if (familiar.Area != master.Area || Vector3.Distance(familiar.Position, master.Position) > range + 0.01f) continue;
            best = Math.Max(best, t.GetInt(r, "Value", 0));
        }
        return best;
    }
}
