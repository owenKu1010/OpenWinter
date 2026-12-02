using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>What holds a pointer to a line of a conversation: the conversation's start, a line a creature says, or a line the player answers.</summary>
public enum DialogOwner { Start, Entry, Reply }

/// <summary>One pointer of a conversation: the <paramref name="Position"/>-th of what <paramref name="Owner"/> number <paramref name="Index"/> leads to.</summary>
public readonly record struct DialogSpot(DialogOwner Owner, int Index, int Position);

/// <summary>Puts another list of fields into a struct, and the old one back on undo.</summary>
public sealed class SwapFieldsCommand(GffStruct node, List<GffField> fields, string label) : IEditCommand
{
    List<GffField> _other = fields;

    public string Label => label;
    public void Do() => (node.Fields, _other) = (_other, node.Fields);
    public void Undo() => Do();
}

/// <summary>
/// A line of a conversation with every line that has its place under it, taken as a copy to
/// be put in elsewhere. The lines point at each other by their numbers within the branch;
/// the top line is number 0 of its kind.
/// </summary>
public sealed class DialogBranch
{
    /// <summary>True when the top line is one a creature says.</summary>
    public bool Entry { get; init; }
    public List<GffStruct> Entries { get; } = [];
    public List<GffStruct> Replies { get; } = [];
    /// <summary>Links that led to lines outside the branch and were left out of the copy.</summary>
    public int Dropped { get; set; }
    public int Lines => Entries.Count + Replies.Count;
}

/// <summary>
/// Changes to the shape of a conversation file (DLG), per BioWare's published conversation
/// format: lines a creature says (EntryList) and lines the player answers (ReplyList), each
/// pointing at the other kind by number, with the conversation's first lines in StartingList.
/// A pointer marked IsChild is a link: it shows a line that has its own place elsewhere.
/// Every change here is made on a copy of the file's tree and put in as one step, so that
/// undo gives back the tree as it was, numbers and all.
/// </summary>
public static class DialogEdit
{
    public const ushort Dlg = 2029;
    public const string Entries = "EntryList", Replies = "ReplyList", Starts = "StartingList";

    /// <summary>The field of an owner that holds its pointers.</summary>
    public static string PointerField(DialogOwner owner) => owner switch
    {
        DialogOwner.Start => Starts,
        DialogOwner.Entry => "RepliesList",
        _ => "EntriesList",
    };

    /// <summary>What an owner's pointers lead to: the player's answers under a creature's line, a creature's lines otherwise.</summary>
    public static bool LeadsToEntries(DialogOwner owner) => owner != DialogOwner.Entry;

    /// <summary>The struct that holds an owner's pointers: the root for the start, a line otherwise. Null when there is no such line.</summary>
    public static GffStruct? OwnerNode(GffStruct root, DialogOwner owner, int index)
    {
        if (owner == DialogOwner.Start) return root;
        var list = root.GetList(owner == DialogOwner.Entry ? Entries : Replies);
        return index >= 0 && index < list.Count ? list[index] : null;
    }

    public static List<GffStruct> Pointers(GffStruct root, DialogOwner owner, int index) =>
        OwnerNode(root, owner, index)?.GetList(PointerField(owner)) ?? [];

    /// <summary>The line a pointer leads to, and its number; null when the number is past the list.</summary>
    public static (GffStruct Node, int Index)? Target(GffStruct root, DialogOwner owner, GffStruct pointer)
    {
        var list = root.GetList(LeadsToEntries(owner) ? Entries : Replies);
        uint index = pointer.GetUInt("Index", uint.MaxValue);
        return index < (uint)list.Count ? (list[(int)index], (int)index) : null;
    }

    public static bool IsLink(GffStruct pointer) => pointer.GetUInt("IsChild") != 0;

    /// <summary>Why a conversation cannot be added under this name; null when it can.</summary>
    public static string? NameRefusal(ErfArchive archive, string name)
    {
        if (name.Length == 0) return "Give the conversation a file name.";
        if (name.Length > ResourceEdit.NameSize || name.Any(c => c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')))
            return "The file name takes letters without accents, digits and the underscore only, 16 at most.";
        return archive.Find(name, Dlg) != null ? "The module already has a conversation of this name." : null;
    }

    /// <summary>A conversation with no lines yet.</summary>
    public static GffDocument New()
    {
        var doc = new GffDocument { FileType = "DLG " };
        doc.Root.Set("DelayEntry", GffType.Dword, 0u);
        doc.Root.Set("DelayReply", GffType.Dword, 0u);
        doc.Root.Set("NumWords", GffType.Dword, 0u);
        doc.Root.Set("EndConversation", GffType.ResRef, Array.Empty<byte>());
        doc.Root.Set("EndConverAbort", GffType.ResRef, Array.Empty<byte>());
        doc.Root.Set("PreventZoomIn", GffType.Byte, 0u);
        doc.Root.Set(Entries, GffType.List, new List<GffStruct>());
        doc.Root.Set(Replies, GffType.List, new List<GffStruct>());
        doc.Root.Set(Starts, GffType.List, new List<GffStruct>());
        return doc;
    }

    static GffStruct NewLine(bool entry, GffLocString text)
    {
        var line = new GffStruct();
        if (entry) line.Set("Speaker", GffType.String, Array.Empty<byte>());
        line.Set("Animation", GffType.Dword, 0u);
        line.Set("AnimLoop", GffType.Byte, 1u);
        line.Set("Text", GffType.LocString, text);
        line.Set("Script", GffType.ResRef, Array.Empty<byte>());
        line.Set("Delay", GffType.Dword, 0xFFFFFFFFu);
        line.Set("Comment", GffType.String, Array.Empty<byte>());
        line.Set("Sound", GffType.ResRef, Array.Empty<byte>());
        line.Set("Quest", GffType.String, Array.Empty<byte>());
        line.Set(entry ? "RepliesList" : "EntriesList", GffType.List, new List<GffStruct>());
        return line;
    }

    static GffStruct NewPointer(DialogOwner owner, int index, bool link)
    {
        var pointer = new GffStruct();
        pointer.Set("Index", GffType.Dword, (uint)index);
        pointer.Set("Active", GffType.ResRef, Array.Empty<byte>());
        if (owner != DialogOwner.Start)
        {
            pointer.Set("IsChild", GffType.Byte, link ? 1u : 0u);
            if (link) pointer.Set("LinkComment", GffType.String, Array.Empty<byte>());
        }
        return pointer;
    }

    static List<GffStruct> ListOf(GffStruct node, string field)
    {
        if (node.Find(field)?.Value is List<GffStruct> list) return list;
        list = [];
        node.Set(field, GffType.List, list);
        return list;
    }

    /// <summary>
    /// Adds a line under an owner, after its other lines: a line a creature says under the
    /// start or under an answer, an answer under a creature's line. Null when there is no such owner.
    /// </summary>
    public static (IEditCommand Command, DialogSpot Spot)? Add(GffDocument doc, DialogOwner owner, int index, GffLocString text, string label)
    {
        var root = doc.Root.Clone();
        if (OwnerNode(root, owner, index) is not { } holder) return null;
        bool entry = LeadsToEntries(owner);
        var lines = ListOf(root, entry ? Entries : Replies);
        var pointers = ListOf(holder, PointerField(owner));
        lines.Add(NewLine(entry, text));
        pointers.Add(NewPointer(owner, lines.Count - 1, false));
        Number(root);
        return (new SwapFieldsCommand(doc.Root, root.Fields, label), new DialogSpot(owner, index, pointers.Count - 1));
    }

    /// <summary>
    /// Adds a link under an owner to a line that has its place elsewhere: number
    /// <paramref name="target"/> of the kind the owner leads to. Null when either is missing.
    /// </summary>
    public static (IEditCommand Command, DialogSpot Spot)? Link(GffDocument doc, DialogOwner owner, int index, int target, string label)
    {
        if (owner == DialogOwner.Start) return null; // the start holds first lines themselves, not links
        var root = doc.Root.Clone();
        if (OwnerNode(root, owner, index) is not { } holder) return null;
        var lines = root.GetList(LeadsToEntries(owner) ? Entries : Replies);
        if (target < 0 || target >= lines.Count) return null;
        var pointers = ListOf(holder, PointerField(owner));
        pointers.Add(NewPointer(owner, target, true));
        Number(root);
        return (new SwapFieldsCommand(doc.Root, root.Fields, label), new DialogSpot(owner, index, pointers.Count - 1));
    }

    /// <summary>Moves a pointer among its owner's pointers, earlier (negative) or later. Null when it would not move.</summary>
    public static (IEditCommand Command, DialogSpot Spot)? Move(GffDocument doc, DialogSpot spot, int by, string label)
    {
        var root = doc.Root.Clone();
        var pointers = Pointers(root, spot.Owner, spot.Index);
        int to = spot.Position + by;
        if (spot.Position < 0 || spot.Position >= pointers.Count || to < 0 || to >= pointers.Count || by == 0) return null;
        var moved = pointers[spot.Position];
        pointers.RemoveAt(spot.Position);
        pointers.Insert(to, moved);
        Number(root);
        return (new SwapFieldsCommand(doc.Root, root.Fields, label), spot with { Position = to });
    }

    /// <summary>
    /// Takes a pointer away. A link goes alone. A line's own place goes with every line under
    /// it that nothing else leads to; a line under it that a link elsewhere still shows moves
    /// to that link. The lines left are numbered anew. Null when there is no such pointer.
    /// </summary>
    public static IEditCommand? Remove(GffDocument doc, DialogSpot spot, string label)
    {
        var root = doc.Root.Clone();
        var pointers = Pointers(root, spot.Owner, spot.Index);
        if (spot.Position < 0 || spot.Position >= pointers.Count) return null;
        // Lines nothing led to before this change are not this change's to take away.
        var orphans = Unreached(root);
        pointers.RemoveAt(spot.Position);
        Tidy(root, orphans);
        return new SwapFieldsCommand(doc.Root, root.Fields, label);
    }

    /// <summary>
    /// A copy of a line and of every line that has its place under it. Links between lines of
    /// the branch stay links; links to lines outside it are left out and counted. Null when
    /// there is no such line.
    /// </summary>
    public static DialogBranch? Copy(GffStruct root, bool entry, int index)
    {
        var top = root.GetList(entry ? Entries : Replies);
        if (index < 0 || index >= top.Count) return null;
        var isEntry = new HashSet<GffStruct>(root.GetList(Entries), ReferenceEqualityComparer.Instance);
        var number = new Dictionary<GffStruct, uint>(ReferenceEqualityComparer.Instance);
        var order = new List<GffStruct>();
        uint entries = 0, replies = 0;
        void Take(GffStruct line)
        {
            if (number.ContainsKey(line)) return;
            number[line] = isEntry.Contains(line) ? entries++ : replies++;
            order.Add(line);
        }
        Take(top[index]);
        for (int i = 0; i < order.Count; i++)
        {
            bool e = isEntry.Contains(order[i]);
            foreach (var p in order[i].GetList(e ? "RepliesList" : "EntriesList"))
                if (!IsLink(p) && Led(root, !e, p) is { } under) Take(under);
        }
        var branch = new DialogBranch { Entry = entry };
        foreach (var line in order)
        {
            bool e = isEntry.Contains(line);
            var copy = line.Clone();
            var from = line.GetList(e ? "RepliesList" : "EntriesList");
            var to = copy.GetList(e ? "RepliesList" : "EntriesList");
            for (int i = from.Count - 1; i >= 0; i--)
            {
                if (Led(root, !e, from[i]) is { } target && number.TryGetValue(target, out uint n)) to[i].Set("Index", GffType.Dword, n);
                else { to.RemoveAt(i); branch.Dropped++; }
            }
            (e ? branch.Entries : branch.Replies).Add(copy);
        }
        return branch;
    }

    /// <summary>
    /// Puts a copied branch under an owner, after its other lines, as new lines of the file.
    /// Null when the branch's top line is not of the kind the owner leads to, or there is no such owner.
    /// </summary>
    public static (IEditCommand Command, DialogSpot Spot)? Paste(GffDocument doc, DialogOwner owner, int index, DialogBranch branch, string label)
    {
        if (LeadsToEntries(owner) != branch.Entry || branch.Lines == 0) return null;
        var root = doc.Root.Clone();
        if (OwnerNode(root, owner, index) is not { } holder) return null;
        var entries = ListOf(root, Entries);
        var replies = ListOf(root, Replies);
        uint entryBase = (uint)entries.Count, replyBase = (uint)replies.Count;
        foreach (var line in branch.Entries)
        {
            var copy = line.Clone();
            foreach (var p in copy.GetList("RepliesList")) p.Set("Index", GffType.Dword, p.GetUInt("Index") + replyBase);
            entries.Add(copy);
        }
        foreach (var line in branch.Replies)
        {
            var copy = line.Clone();
            foreach (var p in copy.GetList("EntriesList")) p.Set("Index", GffType.Dword, p.GetUInt("Index") + entryBase);
            replies.Add(copy);
        }
        var pointers = ListOf(holder, PointerField(owner));
        pointers.Add(NewPointer(owner, (int)(branch.Entry ? entryBase : replyBase), false));
        Number(root);
        return (new SwapFieldsCommand(doc.Root, root.Fields, label), new DialogSpot(owner, index, pointers.Count - 1));
    }

    // ---- keeping the file whole ----

    static IEnumerable<(GffStruct Line, bool Entry)> Lines(GffStruct root)
    {
        foreach (var e in root.GetList(Entries)) yield return (e, true);
        foreach (var r in root.GetList(Replies)) yield return (r, false);
    }

    static GffStruct? Led(GffStruct root, bool toEntries, GffStruct pointer)
    {
        var list = root.GetList(toEntries ? Entries : Replies);
        uint index = pointer.GetUInt("Index", uint.MaxValue);
        return index < (uint)list.Count ? list[(int)index] : null;
    }

    /// <summary>The lines reached from the start and from <paramref name="also"/>, by every pointer or only by those that are not links.</summary>
    static HashSet<GffStruct> Reached(GffStruct root, bool links, IEnumerable<GffStruct>? also = null)
    {
        var entries = new HashSet<GffStruct>(root.GetList(Entries), ReferenceEqualityComparer.Instance);
        var seen = new HashSet<GffStruct>(ReferenceEqualityComparer.Instance);
        var open = new Stack<GffStruct>();
        void Visit(GffStruct? line) { if (line != null && seen.Add(line)) open.Push(line); }
        foreach (var p in root.GetList(Starts)) Visit(Led(root, true, p));
        if (also != null) foreach (var line in also) Visit(line);
        while (open.Count > 0)
        {
            var line = open.Pop();
            bool entry = entries.Contains(line);
            foreach (var p in line.GetList(entry ? "RepliesList" : "EntriesList"))
                if (links || !IsLink(p)) Visit(Led(root, !entry, p));
        }
        return seen;
    }

    static HashSet<GffStruct> Unreached(GffStruct root)
    {
        var reached = Reached(root, true);
        var set = new HashSet<GffStruct>(ReferenceEqualityComparer.Instance);
        foreach (var (line, _) in Lines(root)) if (!reached.Contains(line)) set.Add(line);
        return set;
    }

    /// <summary>
    /// After pointers went: lines that only links still show get one of those links as their
    /// place, lines nothing shows are taken out, and the numbers are set anew.
    /// </summary>
    static void Tidy(GffStruct root, HashSet<GffStruct> keep)
    {
        var entries = root.GetList(Entries);
        var replies = root.GetList(Replies);
        var shown = Reached(root, true, keep);

        // A line shown only through links: the first link from a line that has its place becomes its place.
        while (true)
        {
            var placed = Reached(root, false, keep);
            if (placed.Count >= shown.Count) break;
            GffStruct? promoted = null;
            bool promotedIsEntry = false;
            foreach (var (line, entry) in Lines(root))
            {
                if (!placed.Contains(line)) continue;
                foreach (var p in line.GetList(entry ? "RepliesList" : "EntriesList"))
                {
                    if (!IsLink(p) || Led(root, !entry, p) is not { } target || placed.Contains(target)) continue;
                    p.Set("IsChild", GffType.Byte, 0u);
                    p.Fields.RemoveAll(f => f.Label == "LinkComment");
                    promoted = target;
                    promotedIsEntry = !entry;
                    // Its old place, under a line that has none itself, becomes a link.
                    foreach (var (other, otherEntry) in Lines(root))
                    {
                        if (otherEntry == promotedIsEntry) continue;
                        foreach (var q in other.GetList(otherEntry ? "RepliesList" : "EntriesList"))
                            if (q != p && !IsLink(q) && Led(root, !otherEntry, q) == target)
                            {
                                q.Set("IsChild", GffType.Byte, 1u);
                                if (q.Find("LinkComment") == null) q.Set("LinkComment", GffType.String, Array.Empty<byte>());
                            }
                    }
                    break;
                }
                if (promoted != null) break;
            }
            if (promoted == null) break; // nothing more to give a place to
        }

        // Numbers of the lines that stay.
        var entryNumber = new Dictionary<GffStruct, uint>(ReferenceEqualityComparer.Instance);
        var replyNumber = new Dictionary<GffStruct, uint>(ReferenceEqualityComparer.Instance);
        foreach (var e in entries) if (shown.Contains(e)) entryNumber[e] = (uint)entryNumber.Count;
        foreach (var r in replies) if (shown.Contains(r)) replyNumber[r] = (uint)replyNumber.Count;

        // Read every target before any list changes.
        var work = new List<(List<GffStruct> Pointers, bool ToEntries, List<uint?> To)>();
        void Plan(List<GffStruct> pointers, bool toEntries)
        {
            var to = new List<uint?>();
            foreach (var p in pointers)
                to.Add(Led(root, toEntries, p) is { } target && (toEntries ? entryNumber : replyNumber).TryGetValue(target, out uint n) ? n : null);
            work.Add((pointers, toEntries, to));
        }
        Plan(root.GetList(Starts), true);
        foreach (var e in entries) if (shown.Contains(e)) Plan(e.GetList("RepliesList"), false);
        foreach (var r in replies) if (shown.Contains(r)) Plan(r.GetList("EntriesList"), true);
        foreach (var (pointers, _, to) in work)
            for (int i = 0; i < pointers.Count; i++)
                if (to[i] is { } n) pointers[i].Set("Index", GffType.Dword, n);

        entries.RemoveAll(e => !shown.Contains(e));
        replies.RemoveAll(r => !shown.Contains(r));
        Number(root);
    }

    /// <summary>
    /// The &lt;…&gt; tokens still in a text after the game's tokens were put in: ones the game
    /// does not know and so shows as written, each once, in the order met. Colour tokens
    /// (&lt;cRGB&gt; and &lt;/c&gt;) are not counted.
    /// </summary>
    public static List<string> TokensLeft(string shown)
    {
        var left = new List<string>();
        for (int at = shown.IndexOf('<'); at >= 0; at = shown.IndexOf('<', at + 1))
        {
            int end = shown.IndexOfAny(['<', '>'], at + 1);
            if (end < 0) break;
            if (shown[end] == '<' || end == at + 1) continue;
            string inner = shown[(at + 1)..end];
            if (inner == "/c" || inner.Length == 4 && inner[0] == 'c') continue;
            if (inner.Any(char.IsWhiteSpace)) continue; // "3 < 4 and 5 > 2" is no token
            string token = "<" + inner + ">";
            if (!left.Contains(token)) left.Add(token);
        }
        return left;
    }

    /// <summary>Struct numbers as the original files have them: a line's is its place in its list, a pointer's its place among its owner's.</summary>
    static void Number(GffStruct root)
    {
        static void Each(List<GffStruct> list) { for (int i = 0; i < list.Count; i++) list[i].Id = (uint)i; }
        Each(root.GetList(Starts));
        var entries = root.GetList(Entries);
        var replies = root.GetList(Replies);
        Each(entries);
        Each(replies);
        foreach (var e in entries) Each(e.GetList("RepliesList"));
        foreach (var r in replies) Each(r.GetList("EntriesList"));
    }
}
