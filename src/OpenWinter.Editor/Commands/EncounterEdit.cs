using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// An encounter's creatures and numbers, as the public description of the encounter format
/// gives them. The fields are the same in an encounter blueprint (.ute) and in an encounter
/// placed in an area; the placed one has its outline and spawn points besides.
/// </summary>
public static class EncounterEdit
{
    public const ushort Ute = 2040, Utc = 2027;
    public const string Creatures = "CreatureList", Single = "SingleSpawn";

    /// <summary>What DifficultyIndex 0 to 4 are called.</summary>
    public static readonly string[] Difficulties = ["Very easy", "Easy", "Normal", "Hard", "Impossible"];

    /// <summary>What an encounter's strip of boxes holds.</summary>
    /// <param name="Difficulty">DifficultyIndex, 0 to 4.</param>
    /// <param name="Least">RecCreatures: the fewest creatures it makes.</param>
    /// <param name="Most">MaxCreatures: the most it makes.</param>
    /// <param name="Respawns">How often it makes its creatures again; -1 for always.</param>
    /// <param name="ResetTime">Seconds until it can be set off again.</param>
    /// <param name="Active">It makes creatures at all.</param>
    /// <param name="Reset">It can be set off again after its time.</param>
    /// <param name="PlayerOnly">Only player characters set it off.</param>
    /// <param name="Continuous">SpawnOption 0: it keeps its creatures filled up; false is 1, once per setting off.</param>
    public readonly record struct Settings(int Difficulty, int Least, int Most, int Respawns, int ResetTime, bool Active, bool Reset, bool PlayerOnly, bool Continuous);

    /// <summary>True for the fields of an encounter: a blueprint's, or a placed one's.</summary>
    public static bool IsEncounter(GffStruct node) =>
        node.Find(Creatures) != null || node.Find("MaxCreatures") != null && node.Find("RecCreatures") != null;

    public static List<GffStruct> CreaturesOf(GffStruct encounter) => encounter.GetList(Creatures);

    static int Int(GffStruct node, string field, int fallback) => node.Find(field) == null ? fallback : unchecked((int)node.GetUInt(field));

    /// <summary>The encounter's settings; what the file leaves out reads as the game takes it.</summary>
    public static Settings Read(GffStruct e) => new(
        Int(e, "DifficultyIndex", 2), Int(e, "RecCreatures", 1), Int(e, "MaxCreatures", 8), Int(e, "Respawns", -1), Int(e, "ResetTime", 60),
        Int(e, "Active", 1) != 0, Int(e, "Reset", 1) != 0, Int(e, "PlayerOnly", 1) != 0, Int(e, "SpawnOption", 0) == 0);

    /// <summary>The challenge rating an entry has.</summary>
    public static float Cr(GffStruct entry) =>
        entry.Find("CR") is { } f ? f.Type == GffType.Float && f.Value is uint bits ? BitConverter.UInt32BitsToSingle(bits) : unchecked((int)entry.GetUInt("CR")) : 0;

    /// <summary>
    /// Why these settings cannot be stored (English, with {0} for a number), or null: the
    /// fewest is at least one, the most not less than the fewest, the time not negative.
    /// </summary>
    public static string? Refused(Settings s) =>
        s.Difficulty < 0 || s.Difficulty >= Difficulties.Length ? "There is no such difficulty."
        : s.Least < 1 ? "An encounter makes at least one creature."
        : s.Most < s.Least ? "The most creatures cannot be fewer than the fewest."
        : s.Respawns < -1 ? "Respawns: a whole number, or -1 for always."
        : s.ResetTime < 0 ? "The reset time cannot be negative."
        : null;

    /// <summary>The changes that give an encounter these settings; empty when it has them already.</summary>
    public static List<IEditCommand> Set(GffStruct e, Settings to, string label)
    {
        var parts = new List<IEditCommand>();
        var had = Read(e);
        void Number(string field, int was, int now)
        {
            if (was != now) parts.Add(new SetFieldCommand(e, field, GffType.Int, unchecked((uint)now), label));
        }
        void Mark(string field, bool was, bool now)
        {
            if (was != now) parts.Add(new SetFieldCommand(e, field, GffType.Byte, now ? 1u : 0u, label));
        }
        Number("DifficultyIndex", had.Difficulty, to.Difficulty);
        Number("RecCreatures", had.Least, to.Least);
        Number("MaxCreatures", had.Most, to.Most);
        Number("Respawns", had.Respawns, to.Respawns);
        Number("ResetTime", had.ResetTime, to.ResetTime);
        Mark("Active", had.Active, to.Active);
        Mark("Reset", had.Reset, to.Reset);
        Mark("PlayerOnly", had.PlayerOnly, to.PlayerOnly);
        if (had.Continuous != to.Continuous) parts.Add(new SetFieldCommand(e, "SpawnOption", GffType.Int, to.Continuous ? 0u : 1u, label));
        return parts;
    }

    /// <summary>An entry of the creature list: a creature blueprint by name, with its challenge rating and appearance.</summary>
    public static GffStruct Entry(byte[] resRef, float cr, int appearance, bool single)
    {
        var entry = new GffStruct();
        entry.Set("Appearance", GffType.Int, unchecked((uint)appearance));
        entry.Set("CR", GffType.Float, BitConverter.SingleToUInt32Bits(cr));
        entry.Set("ResRef", GffType.ResRef, resRef);
        entry.Set(Single, GffType.Byte, single ? 1u : 0u);
        return entry;
    }

    /// <summary>Puts an entry at the end of the creature list.</summary>
    public static IEditCommand Add(GffStruct encounter, GffStruct entry, string label) =>
        new InsertStructCommand(encounter, Creatures, CreaturesOf(encounter).Count, entry, label);

    /// <summary>Takes an entry out of the creature list; null when there is no such entry.</summary>
    public static IEditCommand? Remove(GffStruct encounter, int index, string label)
    {
        var list = CreaturesOf(encounter);
        return index < 0 || index >= list.Count ? null : new RemoveStructCommand(encounter, Creatures, list[index], label);
    }

    /// <summary>Marks an entry as made once only per spawn, or not; null when it is so already or there is no such entry.</summary>
    public static IEditCommand? SetSingle(GffStruct encounter, int index, bool on, string label)
    {
        var list = CreaturesOf(encounter);
        if (index < 0 || index >= list.Count || (list[index].GetUInt(Single) != 0) == on) return null;
        return new SetFieldCommand(list[index], Single, GffType.Byte, on ? 1u : 0u, label);
    }

    /// <summary>Moves an entry of the creature list up (-1) or down (1); null when it cannot go there.</summary>
    public static IEditCommand? Move(GffStruct encounter, int index, int by, string label)
    {
        var list = CreaturesOf(encounter);
        if (by is not (1 or -1) || index < 0 || index >= list.Count || index + by < 0 || index + by >= list.Count) return null;
        return new CompositeCommand(label,
        [
            new RemoveStructCommand(encounter, Creatures, list[index], label),
            new InsertStructCommand(encounter, Creatures, index + by, list[index], label),
        ]);
    }

    /// <summary>Gives an entry another challenge rating; null when it has it already, there is no such entry, or the rating is negative or no number.</summary>
    public static IEditCommand? SetCr(GffStruct encounter, int index, float cr, string label)
    {
        var list = CreaturesOf(encounter);
        if (index < 0 || index >= list.Count || !float.IsFinite(cr) || cr < 0 || Cr(list[index]) == cr) return null;
        return new SetFieldCommand(list[index], "CR", GffType.Float, BitConverter.SingleToUInt32Bits(cr), label);
    }
}
