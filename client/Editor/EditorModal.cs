using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.Editor;

/// <summary>
/// A question over the dimmed editor with any number of answers, or a notice with none that
/// stays until it is dismissed in code. The last answer is the one Esc gives, the first the one Enter gives.
/// </summary>
public partial class EditorModal : Control
{
    Action? _escape, _enter;
    bool _notice;
    (string Text, Action? Act)[] _answers = [];

    /// <param name="text">Already in the user's language.</param>
    /// <param name="answers">Button texts in English (translated by the button), the first one emphasized.</param>
    public static EditorModal Show(Control host, string title, string text, params (string Text, Action? Act)[] answers)
    {
        var modal = new EditorModal { MouseFilter = MouseFilterEnum.Stop, ZIndex = 100, Theme = GameTheme.Theme, FocusMode = FocusModeEnum.All };
        modal.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        modal.AddChild(new ColorRect { Color = Palette.Scrim, AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(520, 0) };
        panel.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.Radius, Palette.LineStrong, 1, 24, 20));
        var center = new CenterContainer { AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore };
        center.AddChild(panel);
        modal.AddChild(center);

        var col = Ui.VBox(Palette.Space3);
        panel.AddChild(col);
        col.AddChild(Ui.Text(title, Ui.TextStyle.Title));
        var body = Ui.Text(text, Ui.TextStyle.Secondary);
        body.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.CustomMinimumSize = new Vector2(472, 0);
        col.AddChild(body);

        if (answers.Length > 0)
        {
            var row = Ui.HBox(Palette.Space2);
            row.Alignment = BoxContainer.AlignmentMode.End;
            col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
            col.AddChild(row);
            // Laid out with the emphasized answer at the right end, where the eye lands last.
            for (int i = answers.Length - 1; i >= 0; i--)
            {
                var (label, act) = answers[i];
                var b = i == 0 ? Ui.Primary(label, () => modal.Answer(act)) : Ui.Button(label, () => modal.Answer(act));
                b.CustomMinimumSize = new Vector2(104, 38);
                row.AddChild(b);
            }
            modal._escape = answers[^1].Act;
            modal._enter = answers[0].Act;
        }
        modal._notice = answers.Length == 0;
        modal._answers = answers;
        host.AddChild(modal);
        // The kit's buttons take no keyboard focus: the modal holds it, so typing stops reaching what is under it.
        modal.GrabFocus();
        return modal;
    }

    void Answer(Action? act)
    {
        QueueFree();
        act?.Invoke();
    }

    /// <summary>Development: gives the answer with this English text. False when there is none.</summary>
    public bool DevAnswer(string text)
    {
        int i = Array.FindIndex(_answers, a => a.Text == text);
        if (i < 0 || IsQueuedForDeletion()) return false;
        Answer(_answers[i].Act);
        return true;
    }

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape or Key.Enter or Key.KpEnter } key) return;
        GetViewport().SetInputAsHandled();
        if (!_notice) Answer(key.Keycode == Key.Escape ? _escape : _enter);
    }
}
