using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Quests made at run time (request 490, <see cref="JournalService.SetDynamic"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>JournalSetDynamic (push the player, the id, the title, the text, the state, the source, whether the party; pops how many players got it).</summary>
    [NwnxFunc("OpenWinter", "JournalSetDynamic")]
    static void JournalSetDynamic(NwnxCall n)
    {
        bool party = n.PopInt() != 0;
        string source = n.PopString();
        int state = n.PopInt();
        string text = n.PopString();
        string title = n.PopString();
        string id = n.PopString();
        n.Push(n.PopObject<Creature>() is { } pc ? n.World.System<JournalService>().SetDynamic(pc, id, title, text, state, source, party) : 0);
    }

    /// <summary>JournalRemoveDynamic (push the player, the id, whether the party; pops how many players had it).</summary>
    [NwnxFunc("OpenWinter", "JournalRemoveDynamic")]
    static void JournalRemoveDynamic(NwnxCall n)
    {
        bool party = n.PopInt() != 0;
        string id = n.PopString();
        n.Push(n.PopObject<Creature>() is { } pc ? n.World.System<JournalService>().RemoveDynamic(pc, id, party) : 0);
    }

    /// <summary>JournalDynamic (push the player, then an id or an index; pops: with what 0 the state of the quest with that id (-1 none), 1 how many dynamic quests the player has, 2 the id of the quest at that index (string, empty none), 3 its title, 4 its text, 5 its source).</summary>
    [NwnxFunc("OpenWinter", "JournalDynamic")]
    static void JournalDynamic(NwnxCall n)
    {
        int what = n.PopInt();
        string id = n.PopString();
        if (n.PopObject<Creature>() is not { } pc) { if (what is 0 or 1) n.Push(what == 0 ? -1 : 0); else n.Push(""); return; }
        var journal = n.World.System<JournalService>();
        switch (what)
        {
            case 0: n.Push(journal.Dynamic(pc, id)?.State ?? -1); break;
            case 1: n.Push(journal.ListDynamic(pc).Count); break;
            default:
                var q = int.TryParse(id, out int i) && i >= 0 && i < journal.ListDynamic(pc).Count ? journal.ListDynamic(pc)[i] : null;
                n.Push(what switch { 2 => q?.Id ?? "", 3 => q?.Title ?? "", 4 => q?.Text ?? "", _ => q?.Source ?? "" });
                break;
        }
    }
}
