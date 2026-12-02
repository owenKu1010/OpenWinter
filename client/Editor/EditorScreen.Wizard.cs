using Godot;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>The script wizard: a script written from steps chosen in a form, for an event or a conversation line.</summary>
public partial class EditorScreen
{
    const int WizardSteps = 4;

    /// <summary>
    /// Opens the wizard. With <paramref name="asks"/> it writes a conversation condition
    /// (int StartingConditional), else a script that does things (void main). <paramref name="done"/>
    /// gets the new script's name, to put in the box the wizard was opened from.
    /// </summary>
    void ScriptWizardForm(bool asks, string suggested = "", Action<string>? done = null)
    {
        if (_module == null || _readOnly || _saving) return;
        var form = _form = EditorForm.Show(this, asks ? "Condition wizard" : "Script wizard", "Write");
        var file = form.Row("File name", new LineEdit { Text = suggested, PlaceholderText = T("Letters, digits and the underscore, 16 at most"), MaxLength = ResourceEdit.NameSize });
        var who = form.Row("Acts on", new OptionButton());
        who.AddItem("The player speaking (a conversation)");
        who.AddItem("The one coming in (an area's or trigger's On Enter)");
        who.AddItem("The one using it (a placeable's On Used)");
        who.AddItem("The object itself");
        var kinds = new List<OptionButton>();
        var texts = new List<LineEdit>();
        var numbers = new List<SpinBox>();
        var nots = new List<CheckBox>();
        for (int i = 0; i < WizardSteps; i++)
        {
            var kind = form.Row(F(asks ? "Test {0}" : "Step {0}", i + 1), new OptionButton());
            kind.AddItem("(none)");
            if (asks) foreach (var a in ScriptWizard.Asks) kind.AddItem(a.Name);
            else foreach (var a in ScriptWizard.Acts) kind.AddItem(a.Name);
            var line = new HBoxContainer();
            var text = new LineEdit { SizeFlagsHorizontal = SizeFlags.ExpandFill, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
            var number = new SpinBox { MinValue = -999999, MaxValue = 9999999, Step = 1, Rounded = true, CustomMinimumSize = new Vector2(110, 0) };
            line.AddChild(text);
            line.AddChild(number);
            if (asks) { var not = new CheckBox { Text = T("Not") }; line.AddChild(not); nots.Add(not); }
            form.Row("", line);
            void Shape()
            {
                int k = kind.Selected - 1;
                string textLabel = k < 0 ? "" : asks ? ScriptWizard.Asks[k].Text : ScriptWizard.Acts[k].Text;
                string numberLabel = k < 0 ? "" : asks ? ScriptWizard.Asks[k].Number : ScriptWizard.Acts[k].Number;
                text.Visible = !string.IsNullOrEmpty(textLabel);
                text.PlaceholderText = T(textLabel ?? "");
                number.Visible = !string.IsNullOrEmpty(numberLabel);
                number.TooltipText = T(numberLabel ?? "");
            }
            kind.ItemSelected += _ => Shape();
            Shape();
            kinds.Add(kind); texts.Add(text); numbers.Add(number);
        }
        var any = asks ? form.Row("", new CheckBox { Text = T("Any one test is enough (else all of them)") }) : null;
        form.Note(asks
            ? T("Writes a script that answers whether the line shows. It is a script like any other, to read and change after.")
            : T("Writes a script that does the steps in order. It is a script like any other, to read and change after."));
        file.GrabFocus();
        form.Accept = () =>
        {
            if (_module == null || _readOnly || _saving) return T("The module cannot be changed now.");
            string name = file.Text.Trim().ToLowerInvariant();
            if (ScriptEdit.NameRefusal(_module.Archive, name) is { } refused) return T(refused);
            string source;
            var subject = (ScriptWizard.Who)Math.Max(0, who.Selected);
            if (asks)
            {
                var tests = new List<ScriptWizard.Test>();
                for (int i = 0; i < WizardSteps; i++)
                    if (kinds[i].Selected > 0)
                    {
                        var t = new ScriptWizard.Test(ScriptWizard.Asks[kinds[i].Selected - 1].Ask, texts[i].Text, (int)numbers[i].Value, nots[i].ButtonPressed);
                        if (ScriptWizard.Refusal(t) is { } r) return T(r);
                        tests.Add(t);
                    }
                if (tests.Count == 0) return T("Choose at least one.");
                source = ScriptWizard.Condition(tests, subject, any!.ButtonPressed);
            }
            else
            {
                var steps = new List<ScriptWizard.Step>();
                for (int i = 0; i < WizardSteps; i++)
                    if (kinds[i].Selected > 0)
                    {
                        var s = new ScriptWizard.Step(ScriptWizard.Acts[kinds[i].Selected - 1].Act, texts[i].Text, (int)numbers[i].Value);
                        if (ScriptWizard.Refusal(s) is { } r) return T(r);
                        steps.Add(s);
                    }
                if (steps.Count == 0) return T("Choose at least one.");
                source = ScriptWizard.Action(steps, subject);
            }
            if (ScriptEdit.Write(_module, source, true, TextKind.Ascii) is not { } bytes) return EncodingRefusal();
            var compiled = new List<(string, byte[])>();
            if (Compile(name, bytes).Ncs is { } ncs) compiled.Add((name, ncs));
            else return T("The script written does not compile; this is a fault of the wizard.");
            if (ScriptEdit.Store(_module, name, bytes, compiled, "New script\t" + name) is not { } command) return T("The module cannot be changed now.");
            _history.Do(command);
            GD.Print($"[editor] wizard wrote {name}");
            if (done != null) done(name);
            else OpenScript(name);
            _status.Text = F("Script {0} written by the wizard. Not saved yet.", name);
            return null;
        };
    }
}
