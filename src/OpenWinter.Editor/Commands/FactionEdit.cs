using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// The module's factions (repute.fac): the list of them, and how each one feels about each
/// other, from 0 (hostile) to 100 (friendly). A creature, door or placeable names its faction
/// by the faction's place in the list, so a faction is only ever added after the others, and
/// only the last one can be taken away.
/// </summary>
public static class FactionEdit
{
    public const ushort Fac = 2038;
    public const string File = "repute";
    public const string Factions = "FactionList", Reps = "RepList";
    public const string Name = "FactionName", Global = "FactionGlobal", Parent = "FactionParentID";
    public const string Seen = "FactionID1", Seer = "FactionID2", Rep = "FactionRep";
    public const uint NoParent = 0xFFFFFFFF;
    /// <summary>The factions every module starts with: the player's, hostile, commoner, merchant, defender.</summary>
    public const int Standard = 5;

    public static bool IsFactions(GffStruct root) => root.Find(Factions) != null;

    public static List<GffStruct> FactionsOf(GffStruct root) => root.GetList(Factions);

    static GffStruct? Entry(GffStruct root, int seen, int seer) =>
        root.GetList(Reps).FirstOrDefault(r => r.GetUInt(Seen) == (uint)seen && r.GetUInt(Seer) == (uint)seer);

    /// <summary>How one faction (the seer) feels about another (the seen); null when the file does not say.</summary>
    public static int? Feeling(GffStruct root, int seen, int seer) => Entry(root, seen, seer) is { } e ? (int)e.GetUInt(Rep) : null;

    /// <summary>Sets how one faction feels about another; null when it is so already, or out of 0 to 100, or there is no such faction.</summary>
    public static IEditCommand? SetFeeling(GffStruct root, int seen, int seer, int value, string label)
    {
        int count = FactionsOf(root).Count;
        if (value is < 0 or > 100 || seen < 0 || seer < 0 || seen >= count || seer >= count) return null;
        if (Entry(root, seen, seer) is { } e)
            return e.GetUInt(Rep) == (uint)value && e.Find(Rep) != null ? null : new SetFieldCommand(e, Rep, GffType.Dword, (uint)value, label);
        var list = root.GetList(Reps);
        return new InsertStructCommand(root, Reps, list.Count, Line(list.Count, seen, seer, value), label);
    }

    static GffStruct Line(int id, int seen, int seer, int value)
    {
        var r = new GffStruct { Id = (uint)id };
        r.Set(Seen, GffType.Dword, (uint)seen);
        r.Set(Seer, GffType.Dword, (uint)seer);
        r.Set(Rep, GffType.Dword, (uint)value);
        return r;
    }

    /// <summary>
    /// Adds a faction after the others. It feels about everyone, and everyone about it, as
    /// its parent does (50 where the file does not say, or with no parent), and 100 about
    /// itself. Null when the name is empty or the parent is no faction of the list.
    /// </summary>
    public static (IEditCommand Command, int Faction)? Add(GffDocument doc, byte[] name, int parent, string label)
    {
        var root = doc.Root.Clone();
        var factions = root.GetList(Factions);
        if (name.Length == 0 || root.Find(Factions) == null || parent < -1 || parent >= factions.Count) return null;
        int at = factions.Count;
        var faction = new GffStruct { Id = (uint)at };
        faction.Set(Name, GffType.String, name);
        faction.Set(Global, GffType.Word, parent < 0 ? 0u : factions[parent].GetUInt(Global));
        faction.Set(Parent, GffType.Dword, parent < 0 ? NoParent : (uint)parent);
        factions.Add(faction);

        if (root.Find(Reps) == null) root.Set(Reps, GffType.List, new List<GffStruct>());
        var reps = root.GetList(Reps);
        // Files leave out how the player's faction feels about the others; a file that does so keeps doing so.
        bool players = reps.Any(r => r.GetUInt(Seer) == 0);
        int Like(int seen, int seer) => parent < 0 ? 50 : Feeling(doc.Root, seen, seer) ?? 50;
        for (int other = 0; other < at; other++)
        {
            if (other != 0 || players) reps.Add(Line(reps.Count, at, other, Like(parent, other)));
            reps.Add(Line(reps.Count, other, at, Like(other, parent)));
        }
        reps.Add(Line(reps.Count, at, at, 100));
        return (new SwapFieldsCommand(doc.Root, root.Fields, label), at);
    }

    /// <summary>Renames a faction; null when it has the name already, the name is empty, or there is no such faction.</summary>
    public static IEditCommand? Rename(GffStruct root, int faction, byte[] name, string label)
    {
        var factions = FactionsOf(root);
        if (faction < 0 || faction >= factions.Count || name.Length == 0) return null;
        return factions[faction].GetRaw(Name) is { } was && was.AsSpan().SequenceEqual(name) ? null
            : new SetFieldCommand(factions[faction], Name, GffType.String, name, label);
    }

    /// <summary>True when the faction can be taken away: it is the last, and not one every module starts with.</summary>
    public static bool CanRemove(GffStruct root, int faction) => faction >= Standard && faction == FactionsOf(root).Count - 1;

    /// <summary>Takes the last faction away, with what it feels and what is felt about it; null when it cannot be.</summary>
    public static IEditCommand? Remove(GffDocument doc, int faction, string label)
    {
        if (!CanRemove(doc.Root, faction)) return null;
        var root = doc.Root.Clone();
        root.GetList(Factions).RemoveAt(faction);
        var reps = root.GetList(Reps);
        reps.RemoveAll(r => r.GetUInt(Seen) == (uint)faction || r.GetUInt(Seer) == (uint)faction);
        for (int i = 0; i < reps.Count; i++) reps[i].Id = (uint)i;
        return new SwapFieldsCommand(doc.Root, root.Fields, label);
    }

    /// <summary>How many creatures, doors and placeables of the module's opened and unopened files name the faction.</summary>
    public static int Members(ModuleFile module, int faction)
    {
        int n = 0;
        foreach (var item in module.Archive.Items)
        {
            if (item.Type is not (2027 or 2042 or 2044 or 2023 or 2040)) continue; // utc, utd, utp, git, ute
            GffStruct root;
            try { root = (module.Opened(item) ?? GffDocument.Load(module.Archive.Read(item))).Root; }
            catch (GffFormatException) { continue; }
            if (item.Type == 2023)
            {
                foreach (var list in new[] { "Creature List", "Door List", "Placeable List", "Encounter List" })
                    n += root.GetList(list).Count(o => Of(o) == faction);
            }
            else if (Of(root) == faction) n++;
        }
        return n;
    }

    static int Of(GffStruct o) => o.Find("FactionID") is { Value: uint a } ? (int)a : o.Find("Faction") is { Value: uint b } ? (int)b : -1;
}
