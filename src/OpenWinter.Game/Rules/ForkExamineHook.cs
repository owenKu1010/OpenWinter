using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 641, tabletop rules only: when a player examines a creature, the scripts named by the creature's local string
/// <see cref="ScriptLocal"/> and by the module's (several split by ';') run with the examiner as OBJECT_SELF, before the
/// card is sent. The examiner's local object <see cref="Examinee"/> is the creature examined; what the scripts leave in the
/// examiner's local string <see cref="NoteLocal"/> is added above the card's description, for this examiner only.
/// </summary>
public static class ForkExamineHook
{
    public const string ScriptLocal = "OW_EXAMINE_SCRIPT", Examinee = "OW_EXAMINEE", NoteLocal = "OW_EXAMINE_NOTE";

    /// <summary>The scripts to run, in order, without repeats.</summary>
    public static List<string> Scripts(World w, Creature examined)
    {
        var names = new List<string>();
        foreach (var list in new[] { examined.Locals.Strings.GetValueOrDefault(ScriptLocal), w.Module.Locals.Strings.GetValueOrDefault(ScriptLocal) })
            foreach (var n in (list ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (!names.Contains(n, StringComparer.OrdinalIgnoreCase)) names.Add(n);
        return names;
    }

    /// <summary>The note the examiner's scripts have for this card; "" when there is none.</summary>
    public static string Note(World w, Creature viewer, GameObject o)
    {
        if (o is not Creature examined || w.Scripts is not { } scripts || !ForkRaceGaps.Tabletop(w)) return "";
        var names = Scripts(w, examined);
        if (names.Count == 0) return "";
        viewer.Locals.Strings.Remove(NoteLocal);
        viewer.Locals.Objects[Examinee] = examined.Id;
        foreach (var name in names) scripts.Run(name, viewer.Id);
        viewer.Locals.Objects.Remove(Examinee);
        return viewer.Locals.Strings.Remove(NoteLocal, out var note) ? note : "";
    }
}
