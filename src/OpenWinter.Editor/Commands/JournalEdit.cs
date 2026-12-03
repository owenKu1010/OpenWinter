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
    /// Script sources follow where the tag is written out in a journal call
    /// (Add/RemoveJournalQuestEntry("tag", …)) or in the journal's local variable name
    /// "NW_JOURNAL_ENTRYtag"; a script with typed text not stored yet is named in <c>Skipped</c>.
    /// </summary>
    public static (List<IEditCommand> Commands, int Lines, int Dialogs, List<string> Scripts, List<string> Skipped) Retag(
        ModuleFile module, byte[] from, byte[] to, string label, Func<string, bool>? typed = null)
    {
        var parts = new List<IEditCommand>();
        var dialogs = new HashSet<ErfItem>();
        foreach (var (item, _, _, line) in Calling(module, from))
        {
            parts.Add(new SetFieldCommand(line, LineQuest, GffType.String, to, label));
            dialogs.Add(item);
        }
        int lines = parts.Count;
        var scripts = new List<string>();
        var skipped = new List<string>();
        if (from.Length > 0 && !from.SequenceEqual(to))
        {
            string old = System.Text.RegularExpressions.Regex.Escape(module.Text(from)), now = module.Text(to);
            var call = new System.Text.RegularExpressions.Regex(
                "((?:Add|Remove)JournalQuestEntry\\s*\\(\\s*\"|\"NW_JOURNAL_ENTRY)" + old + "\"",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            Follow(module, from, call, m => m.Groups[1].Value + now + "\"", typed, label, parts, scripts, skipped);
        }
        return (parts, lines, dialogs.Count, scripts, skipped);
    }

    /// <summary>Script sources that name <paramref name="tag"/> and match <paramref name="call"/> get it replaced, one change each.</summary>
    static void Follow(ModuleFile module, byte[] tag, System.Text.RegularExpressions.Regex call, System.Text.RegularExpressions.MatchEvaluator with,
        Func<string, bool>? typed, string label, List<IEditCommand> parts, List<string> scripts, List<string> skipped)
    {
        byte[] lower = tag.Select(Lower).ToArray();
        foreach (var item in module.Archive.Items.Where(i => i.Type == ScriptEdit.Nss).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList())
        {
            byte[] raw;
            try { raw = module.Archive.Read(item); }
            catch (IOException) { continue; }
            if (!ScriptEdit.HasName(raw, lower)) continue;
            var source = ScriptEdit.Read(module, raw);
            if (!call.IsMatch(source.Text)) continue;
            if (typed?.Invoke(item.Name) == true) { skipped.Add(item.Name); continue; }
            string changed = call.Replace(source.Text, with);
            if (ScriptEdit.Write(module, changed, source.CrLf, source.Kind) is not { } bytes) { skipped.Add(item.Name); continue; }
            parts.Add(new SetResourceCommand(module, item.Name, ScriptEdit.Nss, bytes, label));
            scripts.Add(item.Name);
        }
    }

    /// <summary>
    /// The changes that make the module follow an entry's new number: conversation lines that
    /// set the quest to the old number get the new one, and script sources that call
    /// AddJournalQuestEntry("tag", old…) with the number written out get it too. A script with
    /// typed text not stored yet is left alone and named in <c>Skipped</c>; its compiled file
    /// is not made again here.
    /// </summary>
    public static (List<IEditCommand> Commands, int Lines, int Dialogs, List<string> Scripts, List<string> Skipped) Renumber(
        ModuleFile module, byte[] tag, uint from, uint to, Func<string, bool>? typed, string label)
    {
        var parts = new List<IEditCommand>();
        var dialogs = new HashSet<ErfItem>();
        int lines = 0;
        var scripts = new List<string>();
        var skipped = new List<string>();
        if (tag.Length == 0 || from == to) return (parts, 0, 0, scripts, skipped);
        foreach (var (item, _, _, line) in Calling(module, tag))
            if (line.GetUInt(LineEntry, uint.MaxValue) == from)
            {
                parts.Add(new SetFieldCommand(line, LineEntry, GffType.Dword, to, label));
                dialogs.Add(item);
                lines++;
            }
        var call = new System.Text.RegularExpressions.Regex(
            "(AddJournalQuestEntry\\s*\\(\\s*\"" + System.Text.RegularExpressions.Regex.Escape(module.Text(tag)) + "\"\\s*,\\s*)" + from + "(?![0-9])",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Follow(module, tag, call, m => m.Groups[1].Value + to, typed, label, parts, scripts, skipped);
        return (parts, lines, dialogs.Count, scripts, skipped);
    }

    /// <summary>
    /// Brings the quests of another journal into this one, as one change: a quest whose tag
    /// this journal lacks goes after the others; one it has is put in place of its own when
    /// <paramref name="replace"/>, else left. Command null when nothing comes in.
    /// </summary>
    public static (IEditCommand? Command, int Added, int Replaced, int Kept) Merge(GffDocument mine, GffStruct theirs, bool replace, string label)
    {
        var root = mine.Root.Clone();
        var quests = ListOf(root, Quests);
        int added = 0, replaced = 0, kept = 0;
        foreach (var quest in theirs.GetList(Quests))
        {
            byte[] tag = (quest.GetRaw("Tag") ?? []).Select(Lower).ToArray();
            int at = quests.FindIndex(q => (q.GetRaw("Tag") ?? []).Select(Lower).SequenceEqual(tag));
            if (at < 0) { quests.Add(quest.Clone()); added++; }
            else if (replace) { quests[at] = quest.Clone(); replaced++; }
            else kept++;
        }
        if (added + replaced == 0) return (null, 0, 0, kept);
        Number(root);
        return (new SwapFieldsCommand(mine.Root, root.Fields, label), added, replaced, kept);
    }

    static byte Lower(byte b) => b is >= (byte)'A' and <= (byte)'Z' ? (byte)(b | 0x20) : b;

    /// <summary>
    /// Every conversation line of the module whose Quest is the tag (capitals and small
    /// letters alike): its conversation, whether it is an answer of the player, its place in
    /// the list of such lines, and the line. Only conversations whose bytes have the tag
    /// are opened as trees.
    /// </summary>
    static IEnumerable<(ErfItem Item, bool Reply, int Index, GffStruct Line)> Calling(ModuleFile module, byte[] tag)
    {
        if (tag.Length == 0) yield break;
        byte[] lower = tag.Select(Lower).ToArray();
        foreach (var item in module.Archive.Items.Where(i => i.Type == DialogEdit.Dlg).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList())
        {
            var doc = module.Opened(item);
            if (doc == null)
            {
                byte[] raw = module.Archive.Read(item);
                if (!ModuleFile.LooksLikeGff(raw) || !ScriptEdit.HasName(raw, lower)) continue;
                try { doc = module.Gff(item); }
                catch (GffFormatException) { continue; }
            }
            foreach (string list in new[] { DialogEdit.Entries, DialogEdit.Replies })
            {
                var lines = doc.Root.GetList(list);
                for (int i = 0; i < lines.Count; i++)
                    if (lines[i].GetRaw(LineQuest) is { } held && held.Length == lower.Length && held.Select(Lower).SequenceEqual(lower))
                        yield return (item, list == DialogEdit.Replies, i, lines[i]);
            }
        }
    }

    /// <summary>
    /// One place that calls a quest: a conversation line (<c>Node</c> is the line, <c>Place</c>
    /// its number among the creature's lines or the answers, <c>Entry</c> the entry it sets), or
    /// a line of a script's source (<c>Place</c> is the line's number from 1, <c>Text</c> the line).
    /// </summary>
    public sealed record QuestUse(string File, bool Script, bool Reply, int Place, uint Entry, string Text, GffStruct? Node);

    /// <summary>
    /// Where the module calls a quest: the conversation lines whose Quest is its tag, then the
    /// lines of script sources that have the tag between quotes, as AddJournalQuestEntry("tag", …)
    /// has it. Capitals and small letters count alike, as the game looks a quest up.
    /// </summary>
    /// <param name="typed">A script's source as typed and not stored yet, by its name; null where there is none.</param>
    /// <param name="talk">The talk table, for lines whose text is there.</param>
    public static List<QuestUse> Uses(ModuleFile module, byte[] tag, Func<string, string?>? typed = null, Func<uint, string?>? talk = null)
    {
        var uses = new List<QuestUse>();
        if (tag.Length == 0) return uses;
        foreach (var (item, reply, index, line) in Calling(module, tag))
            uses.Add(new QuestUse(item.Name, false, reply, index, line.GetUInt(LineEntry), module.Text(line.Find("Text")?.Value as GffLocString, talk), line));
        string quoted = "\"" + module.Text(tag) + "\"";
        byte[] lower = tag.Select(Lower).ToArray();
        foreach (var item in module.Archive.Items.Where(i => i.Type == ScriptEdit.Nss).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList())
        {
            string? text = typed?.Invoke(item.Name);
            if (text == null)
            {
                byte[] raw;
                try { raw = module.Archive.Read(item); }
                catch (IOException) { continue; }
                if (!ScriptEdit.HasName(raw, lower)) continue;
                text = ScriptEdit.Read(module, raw).Text;
            }
            foreach (var (at, shown) in ScriptEdit.Find(text, quoted, false))
                uses.Add(new QuestUse(item.Name, true, false, at, 0, shown, null));
        }
        return uses;
    }
}
