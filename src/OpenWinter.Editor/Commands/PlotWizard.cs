using System.Text;
using OpenWinter.Editor.Storage;
using static OpenWinter.Editor.Commands.ScriptWizard;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// A quest made in one go: a journal quest with an entry for the task and one for its end, a
/// conversation for whoever gives it, and the scripts the conversation runs. Three kinds:
/// fetch (the player brings an item with a tag, or, without one, the quest is ready when a
/// variable on the character named after the quest is 1, set by any other script); kill
/// (a creature placed with a tag is dead or gone); escort (a creature with a tag joins the
/// player as henchman on taking the quest, and the quest is ready when it stands alive near
/// the giver; it leaves on the hand-in).
/// Everything made is ordinary: a journal quest, a conversation and scripts, to be changed
/// afterwards like any other. The quest's state is the game's own journal state
/// (NW_JOURNAL_ENTRY plus the tag), which AddJournalQuestEntry keeps.
/// </summary>
public static class PlotWizard
{
    public enum Kind { Fetch, Kill, Escort }

    /// <summary>How near the giver an escorted creature is to stand, in metres.</summary>
    public const int EscortNear = 10;

    /// <summary>
    /// What the wizard asks: texts are as typed, the tag names the quest, its conversation and
    /// the start of its scripts. <paramref name="Target"/> is the item's tag for a fetch quest,
    /// the creature's for the others. The texts are written in <paramref name="Language"/>.
    /// </summary>
    public sealed record Plot(string Tag, string Name, string Task, string Done, string Offer, string Accept, string Decline,
        string Asking, string NotYet, string Ready, string HandIn, string Thanks, string Target = "", int Gold = 0, int Xp = 0,
        Kind What = Kind.Fetch, uint Language = 0);

    /// <summary>Script and conversation names are at most 16 letters; the longest suffix is four.</summary>
    public const int MaxTag = 12;

    /// <summary>The script names, by what each does.</summary>
    public static (string NotStarted, string Ready, string Under, string Finished, string Start, string Finish) Names(string tag) =>
        (tag + "_new", tag + "_rdy", tag + "_on", tag + "_end", tag + "_go", tag + "_win");

    /// <summary>The variable that marks the quest ready when it has no item.</summary>
    public static string ReadyVariable(Plot p) => p.Tag + "_ok";

    /// <summary>Why the plot cannot be made, or null. <paramref name="taken"/> says whether a resource of that name and kind exists.</summary>
    public static string? Refusal(Plot p, Func<string, bool> scriptTaken, Func<string, bool> dialogTaken, Func<string, bool> questTaken)
    {
        string tag = p.Tag.Trim();
        if (tag.Length == 0) return "The quest needs a tag.";
        if (tag.Length > MaxTag) return "The tag is at most 12 letters: its scripts add up to four more, and names are at most 16.";
        if (!tag.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')) return "The tag is made of lower-case letters a to z, digits and _.";
        if (p.Name.Trim().Length == 0) return "The quest needs a name for the journal.";
        if (p.Task.Trim().Length == 0 || p.Done.Trim().Length == 0) return "The journal needs both entries: the task, and its end.";
        if (p.Offer.Trim().Length == 0) return "The conversation needs the line that offers the quest.";
        if (p.Gold < 0 || p.Xp < 0) return "Gold and experience are 0 or more.";
        if (p.Target.Trim().Length > 32) return "A tag is at most 32 letters.";
        if (p.What != Kind.Fetch && p.Target.Trim().Length == 0) return "A kill or escort quest needs the tag of its creature.";
        if (questTaken(tag)) return "The journal already has a quest with this tag.";
        if (dialogTaken(tag)) return "The module already has a conversation of this name.";
        var n = Names(tag);
        foreach (string s in new[] { n.NotStarted, n.Ready, n.Under, n.Finished, n.Start, n.Finish })
            if (scriptTaken(s)) return "The module already has a script of one of the names the quest's scripts take.";
        return null;
    }

    /// <summary>The six scripts: four conditions for the conversation's lines and two actions.</summary>
    public static List<(string Name, string Source)> Scripts(Plot p)
    {
        string tag = p.Tag.Trim(), target = p.Target.Trim();
        var n = Names(tag);
        var started = new Test(Ask.JournalAtLeast, tag, 1);
        var ended = new Test(Ask.JournalAtLeast, tag, 2);
        var has = p.What switch
        {
            Kind.Kill => new Test(Ask.IsDead, target),
            Kind.Escort => new Test(Ask.IsNear, target, EscortNear),
            _ => target.Length > 0 ? new Test(Ask.HasItem, target) : new Test(Ask.IntIs, ReadyVariable(p), 1),
        };
        var start = new List<Step> { new(Act.Journal, tag, 1) };
        if (p.What == Kind.Escort) start.Insert(0, new Step(Act.Follow, target));
        var finish = new List<Step>();
        if (p.What == Kind.Fetch && target.Length > 0) finish.Add(new Step(Act.TakeItem, target));
        if (p.What == Kind.Escort) finish.Add(new Step(Act.Leave, target));
        if (p.Gold > 0) finish.Add(new Step(Act.GiveGold, "", p.Gold));
        if (p.Xp > 0) finish.Add(new Step(Act.GiveXp, "", p.Xp));
        finish.Add(new Step(Act.Journal, tag, 2));
        string Note(string what) => $"Plot wizard, quest {tag}: {what}";
        return
        [
            (n.NotStarted, Condition([started with { Not = true }], Who.Speaker, false)),
            (n.Ready, Condition([started, ended with { Not = true }, has], Who.Speaker, false)),
            (n.Under, Condition([started, ended with { Not = true }], Who.Speaker, false)),
            (n.Finished, Condition([ended], Who.Speaker, false)),
            (n.Start, Action(start, Who.Speaker, Note("the player takes the quest."))),
            (n.Finish, Action(finish, Who.Speaker, Note("the player hands it in."))),
        ];
    }

    static GffLocString Text(string typed, uint language, Func<string, byte[]> encode)
    {
        var loc = new GffLocString();
        if (typed.Trim().Length > 0) loc.Texts.Add(new GffLocText { Id = language, Raw = encode(typed.Trim()) });
        return loc;
    }

    static void Set(GffStruct node, string field, string name) => node.Set(field, GffType.ResRef, Encoding.ASCII.GetBytes(name));

    /// <summary>
    /// The giver's conversation. The game tries the first lines in order and says the first
    /// whose condition holds: thanks once the quest is over, the hand-in when the player is
    /// ready, the question while the quest is under way, else the offer.
    /// </summary>
    public static GffDocument Dialog(Plot p, Func<string, byte[]> encode)
    {
        string tag = p.Tag.Trim();
        var n = Names(tag);
        var doc = DialogEdit.New();
        int Entry(string text, string condition)
        {
            var (command, spot) = DialogEdit.Add(doc, DialogOwner.Start, 0, Text(text, p.Language, encode), "")!.Value;
            command.Do();
            var pointer = doc.Root.GetList(DialogEdit.Starts)[spot.Position];
            if (condition.Length > 0) Set(pointer, "Active", condition);
            return (int)pointer.GetUInt("Index");
        }
        GffStruct Reply(int entry, string text, string action)
        {
            var (command, spot) = DialogEdit.Add(doc, DialogOwner.Entry, entry, Text(text, p.Language, encode), "")!.Value;
            command.Do();
            var pointer = doc.Root.GetList(DialogEdit.Entries)[entry].GetList("RepliesList")[spot.Position];
            var line = doc.Root.GetList(DialogEdit.Replies)[(int)pointer.GetUInt("Index")];
            if (action.Length > 0) Set(line, "Script", action);
            return line;
        }
        int thanks = Entry(p.Thanks, n.Finished);
        int ready = Entry(p.Ready, n.Ready);
        var handIn = Reply(ready, p.HandIn, n.Finish);
        handIn.Set(JournalEdit.LineQuest, GffType.String, Encoding.ASCII.GetBytes(tag));
        handIn.Set(JournalEdit.LineEntry, GffType.Dword, 2u);
        int asking = Entry(p.Asking, n.Under);
        Reply(asking, p.NotYet, "");
        int offer = Entry(p.Offer, "");
        var accept = Reply(offer, p.Accept, n.Start);
        accept.Set(JournalEdit.LineQuest, GffType.String, Encoding.ASCII.GetBytes(tag));
        accept.Set(JournalEdit.LineEntry, GffType.Dword, 1u);
        Reply(offer, p.Decline, "");
        _ = thanks;
        return doc;
    }

    /// <summary>
    /// Adds the quest to the journal: the task as entry 1, the end as entry 2, which closes
    /// the quest. The journal is changed in place; a new one is made when there is none.
    /// </summary>
    public static GffDocument Journal(GffDocument? journal, Plot p, Func<string, byte[]> encode)
    {
        var doc = journal ?? JournalEdit.New();
        var (add, quest) = JournalEdit.AddQuest(doc, Text(p.Name, p.Language, encode), p.Tag.Trim(), "");
        add.Do();
        JournalEdit.AddEntry(doc, quest, Text(p.Task, p.Language, encode), "")!.Value.Command.Do();
        JournalEdit.AddEntry(doc, quest, Text(p.Done, p.Language, encode), "")!.Value.Command.Do();
        var entries = doc.Root.GetList(JournalEdit.Quests)[quest].GetList(JournalEdit.Entries);
        entries[1].Set("End", GffType.Word, 1u);
        return doc;
    }

    /// <summary>Whether a journal has a quest with this tag.</summary>
    public static bool HasQuest(GffStruct? journal, string tag) =>
        journal != null && journal.GetList(JournalEdit.Quests).Any(q => Encoding.Latin1.GetString(q.GetRaw("Tag") ?? []).Equals(tag.Trim(), StringComparison.OrdinalIgnoreCase));
}
