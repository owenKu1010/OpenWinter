using Godot;
using OpenWinter.Editor.Browse;
using OpenWinter.Net;

namespace OpenWinter.Client;

public partial class Main
{
    // --editor module --editor-play dir --editor-play-here --editor-quest: a quest made by the plot
    // wizard, played in the game and checked on the way back.
    static string? _questCreature;

    /// <summary>
    /// In the editor, before the play: the plot wizard makes a kill quest whose creature is
    /// nowhere (so it counts as dead at once), its conversation goes to the first creature of the
    /// shown area, and the view turns to that creature so the play starts beside it.
    /// </summary>
    async Task<bool> PrepareEditorQuest()
    {
        if (_editor is not { } editor) return false;
        editor.DevPlotWizard();
        await Wait(0.3);
        if (editor.DevForm is not { } form) { GD.Print("[quest] no wizard"); return false; }
        form.DevSet(0, "#1");
        form.DevSet(2, "ow_q");
        form.DevSet(3, "Test quest");
        form.DevSet(4, "Kill the one who is not there.");
        form.DevSet(5, "Done.");
        form.DevSet(6, "Will you kill it?");
        form.DevSet(14, "ow_nobody");
        GD.Print($"[quest] reward set {form.DevSet(15, "77")}");
        GD.Print($"[quest] wizard taken {form.DevTake()}; {editor.DevStatus}");
        var creature = editor.DevObjects.FirstOrDefault(o => o.Kind == AreaObjectKind.Creature);
        if (creature == null) { GD.Print("[quest] no creature in the area"); return false; }
        editor.DevSelect(creature);
        await Wait(1.0);
        _questCreature = creature.Tag;
        GD.Print($"[quest] creature {creature.Tag} at {creature.X:0.0},{creature.Y:0.0}: conversation set {editor.DevEdit("Conversation", "ow_q")}; undo {editor.DevCanUndo}");
        editor.DevSave();
        await Wait(3.0);
        GD.Print($"[quest] saved; changed {editor.Dirty}");
        if (_args.TryGetValue("debug-script", out var debugScript))
        {
            // --debug-script name:line,line: breakpoints in a script the wizard made (the text is printed to choose from).
            var part = debugScript.Split(':');
            GD.Print($"[debug] open {part[0]}: {editor.DevOpenScript(part[0])}");
            GD.Print("[debug] source:" + System.Environment.NewLine + editor.DevScriptText);
            foreach (var l in part.Length > 1 ? part[1].Split(',') : []) editor.DevBreakpoint(int.Parse(l));
            editor.DevHideScript();
        }
        return true;
    }

    /// <summary>In the game: three talks with the giver — the offer taken, the quest handed in, the thanks.</summary>
    async Task PlayEditorQuest(string dir)
    {
        // Started before the session is made: waits for it, then for a character in an area.
        for (int i = 0; i < 900 && (_session == null || _session.Area == null || _session.Controlled == null); i++) await Wait(0.1);
        if (_session?.Controlled is not { } me) { GD.Print("[quest] no character after 90 s"); ExitToMainMenu(); return; }
        await Wait(3);
        DialogMessage? step = null;
        int steps = 0;
        _session.DialogReceived += m => { step = m; steps++; };
        // A first line with no answers is a one-liner, spoken over the giver without a window: it shows in the chat.
        _session.ChatReceived += c => { if (c.Speaker != me.ObjectId) GD.Print($"[quest] said by {c.SpeakerName}: {c.Text}"); };
        for (int talk = 1; talk <= 3; talk++)
        {
            var npc = _session.Objects.Values.Where(o => o.Kind == ObjectKind.Creature && o != me)
                .OrderBy(o => o.NetPosition.DistanceTo(me.NetPosition)).FirstOrDefault();
            if (npc == null) { GD.Print("[quest] no creature to talk to"); break; }
            GD.Print($"[quest] talk {talk} to {npc.DisplayName} ({npc.NetPosition.DistanceTo(me.NetPosition):0.0} m)");
            _session.Send(new ActionRequestMessage { Action = ActionKind.Talk, Target = npc.ObjectId, Argument = ActionRequestMessage.TalkCommand }.Write());
            for (int n = 1; n <= 4; n++)
            {
                int seen = steps;
                for (int i = 0; i < 200 && steps == seen; i++) await Wait(0.1);
                if (steps == seen || step is not { } m) { GD.Print("[quest] no answer"); break; }
                if (m.Ended) { GD.Print("[quest] closed"); break; }
                GD.Print($"[quest] {talk}.{n}: {m.Text} | {string.Join(" | ", m.Replies.Select(r => r.Text))}");
                await Wait(1.5);
                await Shot(dir, $"quest_{talk}_{n}");
                await PressKey(Key.Key1);
            }
            await Wait(2);
        }
        GD.Print($"[quest] gold now {_hudState?.Gold}");
        ExitToMainMenu();
    }

    /// <summary>Back in the editor: Undo is still there and takes the conversation back off the creature.</summary>
    async Task CheckEditorQuestBack(string dir)
    {
        await Wait(8);
        if (_editor is not { } editor) { GD.Print("[quest] no editor"); GetTree().Quit(); return; }
        await Shot(dir, "quest_back");
        string Conversation() => editor.DevObjects.FirstOrDefault(o => o.Tag == _questCreature)?.Node.GetRaw("Conversation") is { } raw ? System.Text.Encoding.Latin1.GetString(raw) : "";
        GD.Print($"[quest] back: undo {editor.DevCanUndo}; conversation '{Conversation()}'");
        editor.DevUndo();
        await Wait(0.5);
        GD.Print($"[quest] after undo: conversation '{Conversation()}'; undo {editor.DevCanUndo}; {editor.DevStatus}");
        editor.DevUndo();
        await Wait(0.5);
        GD.Print($"[quest] after second undo: {editor.DevStatus}");
        await Shot(dir, "quest_back_undone");
        GetTree().Quit();
    }
}
