using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// Changes to the shape of a module's journal (<c>module.jrl</c>), per BioWare's published
/// journal format: a list of quests (Categories), each with a name, a tag that scripts and
/// conversations call it by, and a list of entries, each with a number and the text the
/// player's journal shows when the quest stands at that number. As with conversations, a
/// change is made on a copy of the file's tree and put in as one step.
/// </summary>
public static class JournalEdit
{
    public const ushort Jrl = 2056;
    /// <summary>The one journal file a module has.</summary>
    public const string File = "module";
    public const string Quests = "Categories", Entries = "EntryList";

    /// <summary>A journal with no quests yet.</summary>
    public static GffDocument New()
    {
        var doc = new GffDocument { FileType = "JRL " };
        doc.Root.Set(Quests, GffType.List, new List<GffStruct>());
        return doc;
    }

    static List<GffStruct> ListOf(GffStruct node, string field)
    {
        if (node.Find(field)?.Value is List<GffStruct> list) return list;
        list = [];
        node.Set(field, GffType.List, list);
        return list;
    }

    /// <summary>Struct numbers as the original files have them: each is its place in its list.</summary>
    static void Number(GffStruct root)
    {
        var quests = root.GetList(Quests);
        for (int q = 0; q < quests.Count; q++)
        {
            quests[q].Id = (uint)q;
            var entries = quests[q].GetList(Entries);
            for (int e = 0; e < entries.Count; e++) entries[e].Id = (uint)e;
        }
    }

    /// <summary>A tag no quest of the journal has yet: <paramref name="wanted"/>, or that with a number after it.</summary>
    public static string FreeTag(GffStruct root, string wanted)
    {
        var taken = root.GetList(Quests).Select(q => System.Text.Encoding.Latin1.GetString(q.GetRaw("Tag") ?? [])).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(wanted)) return wanted;
        for (int n = 2; ; n++)
            if (!taken.Contains(wanted + n)) return wanted + n;
    }

    /// <summary>Adds a quest after the others. The command, and the quest's place in the list.</summary>
    public static (IEditCommand Command, int Quest) AddQuest(GffDocument doc, GffLocString name, string tag, string label)
    {
        var root = doc.Root.Clone();
        var quests = ListOf(root, Quests);
        var quest = new GffStruct();
        quest.Set("Name", GffType.LocString, name);
        quest.Set("Tag", GffType.String, System.Text.Encoding.ASCII.GetBytes(tag));
        quest.Set("Priority", GffType.Dword, 2u);
        quest.Set("XP", GffType.Dword, 0u);
        quest.Set("Picture", GffType.Word, 0xFFFFu);
        quest.Set("Comment", GffType.String, Array.Empty<byte>());
        quest.Set(Entries, GffType.List, new List<GffStruct>());
        quests.Add(quest);
        Number(root);
        return (new SwapFieldsCommand(doc.Root, root.Fields, label), quests.Count - 1);
    }

    /// <summary>
    /// Adds an entry to a quest, after its others, numbered one more than the highest the
    /// quest has. Null when there is no such quest.
    /// </summary>
    public static (IEditCommand Command, int Entry)? AddEntry(GffDocument doc, int quest, GffLocString text, string label)
    {
        var root = doc.Root.Clone();
        var quests = root.GetList(Quests);
        if (quest < 0 || quest >= quests.Count) return null;
        var entries = ListOf(quests[quest], Entries);
        uint id = entries.Count == 0 ? 1 : entries.Max(e => e.GetUInt("ID")) + 1;
        var entry = new GffStruct();
        entry.Set("ID", GffType.Dword, id);
        entry.Set("Text", GffType.LocString, text);
        entry.Set("End", GffType.Word, 0u);
        entries.Add(entry);
        Number(root);
        return (new SwapFieldsCommand(doc.Root, root.Fields, label), entries.Count - 1);
    }

    /// <summary>Takes out an entry of a quest, or the quest with its entries when <paramref name="entry"/> is negative. Null when there is none such.</summary>
    public static IEditCommand? Remove(GffDocument doc, int quest, int entry, string label)
    {
        var root = doc.Root.Clone();
        var quests = root.GetList(Quests);
        if (quest < 0 || quest >= quests.Count) return null;
        if (entry < 0) quests.RemoveAt(quest);
        else
        {
            var entries = quests[quest].GetList(Entries);
            if (entry >= entries.Count) return null;
            entries.RemoveAt(entry);
        }
        Number(root);
        return new SwapFieldsCommand(doc.Root, root.Fields, label);
    }

    /// <summary>Moves a quest among the quests, or an entry among its quest's entries, earlier (negative) or later. The command and the new place; null when it would not move.</summary>
    public static (IEditCommand Command, int To)? Move(GffDocument doc, int quest, int entry, int by, string label)
    {
        var root = doc.Root.Clone();
        var quests = root.GetList(Quests);
        if (quest < 0 || quest >= quests.Count || by == 0) return null;
        var list = entry < 0 ? quests : quests[quest].GetList(Entries);
        int from = entry < 0 ? quest : entry, to = from + by;
        if (from >= list.Count || to < 0 || to >= list.Count) return null;
        var moved = list[from];
        list.RemoveAt(from);
        list.Insert(to, moved);
        Number(root);
        return (new SwapFieldsCommand(doc.Root, root.Fields, label), to);
    }

    /// <summary>The field of a conversation line that names a quest by its tag, and the one with the entry's number.</summary>
    public const string LineQuest = "Quest", LineEntry = "QuestEntry";

    /// <summary>
    /// The changes that make the module's conversation lines call a quest by another tag:
    /// every line whose Quest is the old tag (capitals and small letters alike) gets the
    /// new one. Only conversations whose bytes have the old tag are opened as trees.
    /// Scripts are not touched: a tag there is text like any other.
    /// </summary>
    public static (List<IEditCommand> Commands, int Lines, int Dialogs) Retag(ModuleFile module, byte[] from, byte[] to, string label)
    {
        var parts = new List<IEditCommand>();
        int lines = 0, dialogs = 0;
        if (from.Length == 0) return (parts, 0, 0);
        byte[] lower = from.Select(Lower).ToArray();
        foreach (var item in module.Archive.Items.ToList())
        {
            if (item.Type != DialogEdit.Dlg) continue;
            var doc = module.Opened(item);
            if (doc == null)
            {
                byte[] raw = module.Archive.Read(item);
                if (!ModuleFile.LooksLikeGff(raw) || !ScriptEdit.HasName(raw, lower)) continue;
                try { doc = module.Gff(item); }
                catch (GffFormatException) { continue; }
            }
            int before = lines;
            foreach (string list in new[] { DialogEdit.Entries, DialogEdit.Replies })
                foreach (var line in doc.Root.GetList(list))
                {
                    if (line.GetRaw(LineQuest) is not { } held || held.Length != lower.Length || !held.Select(Lower).SequenceEqual(lower)) continue;
                    parts.Add(new SetFieldCommand(line, LineQuest, GffType.String, to, label));
                    lines++;
                }
            if (lines > before) dialogs++;
        }
        return (parts, lines, dialogs);

        static byte Lower(byte b) => b is >= (byte)'A' and <= (byte)'Z' ? (byte)(b | 0x20) : b;
    }
}
