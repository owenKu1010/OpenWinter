using System.Text;
using Godot;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>The plot wizard: a fetch, kill or escort quest made in one go, with its journal quest, its giver's conversation and its scripts.</summary>
public partial class EditorScreen
{
    Button _plotWizard = null!, _journalPlotWizard = null!;

    void PlotWizardForm()
    {
        if (_module == null || _readOnly || _saving) return;
        var form = _form = EditorForm.Show(this, "Plot wizard", "Make");
        LineEdit Box(string label, string text, string hint = "", int max = 0)
        {
            var box = new LineEdit { Text = text, PlaceholderText = hint, SizeFlagsHorizontal = SizeFlags.ExpandFill, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
            if (max > 0) box.MaxLength = max;
            return form.Row(label, box);
        }
        var kind = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        kind.AddItem(T("Fetch: the player brings an item"), (int)PlotWizard.Kind.Fetch);
        kind.AddItem(T("Kill: a creature is to die"), (int)PlotWizard.Kind.Kill);
        kind.AddItem(T("Escort: a creature follows the player to the giver"), (int)PlotWizard.Kind.Escort);
        form.Row("Kind of quest", kind);
        var language = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        uint moduleLanguage = BlueprintNew.Language(_module);
        foreach (var (id, languageName) in Languages)
        {
            language.AddItem(T(languageName), (int)id);
            if (id == (moduleLanguage & ~1u)) language.Selected = language.ItemCount - 1;
        }
        form.Row("Written in", language);
        var tag = Box("Quest tag", "", T("Lower-case letters, digits and _, 12 at most"), PlotWizard.MaxTag);
        var name = Box("Name in the journal", "");
        var task = Box("Journal: the task", "");
        var done = Box("Journal: when it is done", "");
        var offer = Box("Giver offers", "");
        var accept = Box("Player accepts", T("I will do it."));
        var decline = Box("Player declines", T("Not now."));
        var asking = Box("Giver asks how it goes", T("Have you done it yet?"));
        var notYet = Box("Player: not yet", T("Not yet."));
        var ready = Box("Giver sees it done", T("You have done it!"));
        var handIn = Box("Player hands it in", T("Here it is."));
        var thanks = Box("Giver, afterwards", T("Thank you again."));
        var item = Box("Item or creature (tag)", "", T("Empty: the quest is ready when a script sets a variable"), 32);
        kind.ItemSelected += at => item.PlaceholderText = (PlotWizard.Kind)kind.GetItemId((int)at) switch
        {
            PlotWizard.Kind.Kill => T("The tag of the creature to kill, placed in an area"),
            PlotWizard.Kind.Escort => T("The tag of the creature to bring back, placed in an area"),
            _ => T("Empty: the quest is ready when a script sets a variable"),
        };
        var reward = new HBoxContainer();
        var gold = new SpinBox { MinValue = 0, MaxValue = 9999999, Step = 1, Rounded = true, Prefix = T("Gold"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var xp = new SpinBox { MinValue = 0, MaxValue = 9999999, Step = 1, Rounded = true, Prefix = T("Experience"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        reward.AddChild(gold);
        reward.AddChild(xp);
        form.Row("Reward", reward);
        form.Note(T("Makes a journal quest with two entries, a conversation of the same name for the giver, and six scripts that run it. Give the conversation to the giver afterwards. All of it can be changed like anything else."));
        tag.TextChanged += t => { if (t.Length > 0) form.Note(F("Makes the quest {0}, the conversation {0} and the scripts {0}_new, _rdy, _on, _end, _go and _win.", t.Trim().ToLowerInvariant())); };
        tag.GrabFocus();
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving) return T("The module cannot be changed now.");
            var plot = new PlotWizard.Plot(tag.Text.Trim().ToLowerInvariant(), name.Text, task.Text, done.Text, offer.Text, accept.Text, decline.Text,
                asking.Text, notYet.Text, ready.Text, handIn.Text, thanks.Text, item.Text.Trim(), (int)gold.Value, (int)xp.Value,
                (PlotWizard.Kind)kind.GetItemId(kind.Selected), (uint)language.GetItemId(language.Selected));
            var journalItem = _module.Archive.Find(JournalEdit.File, JournalEdit.Jrl);
            GffDocument? journal = null;
            try { if (journalItem != null) journal = _module.Gff(journalItem); }
            catch (Exception e) when (e is IOException or GffFormatException) { return F("This resource could not be read: {0}", e.Message); }
            if (PlotWizard.Refusal(plot, s => _module.Archive.Find(s, ScriptEdit.Nss) != null || _module.Archive.Find(s, ScriptEdit.Ncs) != null,
                    d => _module.Archive.Find(d, DialogEdit.Dlg) != null, q => PlotWizard.HasQuest(journal?.Root, q)) is { } refused)
                return T(refused);
            byte[] Encode(string text) => TextCodec.Encode(text, _module.TextEncoding);
            var parts = new List<IEditCommand>();
            string label = "Plot wizard\t" + plot.Tag;
            try
            {
                foreach (var (script, source) in PlotWizard.Scripts(plot))
                {
                    if (ScriptEdit.Write(_module, source, true, TextKind.Ascii) is not { } bytes) return EncodingRefusal();
                    if (Compile(script, bytes).Ncs is not { } ncs) return F("The script {0} does not compile; this is a fault of the wizard.", script);
                    if (ScriptEdit.Store(_module, script, bytes, [(script, ncs)], label) is { } store) parts.Add(store);
                }
                parts.Add(new AddResourceCommand(_module, plot.Tag, DialogEdit.Dlg, PlotWizard.Dialog(plot, Encode).ToBytes(), label));
                if (journal == null) parts.Add(new AddResourceCommand(_module, JournalEdit.File, JournalEdit.Jrl, PlotWizard.Journal(null, plot, Encode).ToBytes(), label));
                else
                {
                    var copy = new GffDocument { FileType = journal.FileType };
                    copy.Root.Fields = journal.Root.Clone().Fields;
                    PlotWizard.Journal(copy, plot, Encode);
                    parts.Add(new SwapFieldsCommand(journal.Root, copy.Root.Fields, label));
                }
            }
            catch (EncoderFallbackException) { return EncodingRefusal(); }
            _history.Do(new CompositeCommand(label, parts));
            GD.Print($"[editor] plot wizard made {plot.Tag} ({plot.What}, language {plot.Language}): {parts.Count} changes");
            if (_journalPanel.Visible) OpenJournal();
            _status.Text = F("Quest {0} made: its journal quest, its conversation and six scripts. Give the conversation to the giver. Not saved yet.", plot.Tag);
            return null;
        };
    }

    /// <summary>For the capture.</summary>
    public void DevPlotWizard() => PlotWizardForm();
}
