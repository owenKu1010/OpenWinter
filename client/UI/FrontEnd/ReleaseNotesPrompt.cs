using Godot;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Content;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// "本次更新" on the main menu: the highlights of the release that is running, from <see cref="ForkChangelog"/>. It comes
/// up once per start until the player ticks "下次更新前不再提醒"; the tick holds for that release only. Player-facing, so
/// written in Simplified Chinese. A fork addition.
/// </summary>
public partial class ReleaseNotesPrompt : Control
{
    static bool _shownThisRun;

    /// <summary>
    /// Once per run: shows the highlights over <paramref name="host"/> unless they were turned off for this release.
    /// <paramref name="force"/> shows them anyway (for screenshots).
    /// </summary>
    public static void ShowOnce(Control host, bool force = false)
    {
        if (!force && (_shownThisRun || Settings.Locked || Settings.Current.Interface.HideNotesRelease == ForkRelease.Current)) return;
        _shownThisRun = true;
        if (ForkChangelog.Of(ForkRelease.Current) is { } entry) host.AddChild(new ReleaseNotesPrompt(entry));
    }

    CheckBox _never = null!;

    ReleaseNotesPrompt(ForkChangelog.Entry entry)
    {
        Name = "ReleaseNotesPrompt";
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 100;   // as the other popups, so tree order decides: over the asset pack suggestion, under a later question
        Theme = GameTheme.Theme;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.55f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });

        var panel = new PanelContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.14f, AnchorBottom = 0.86f, OffsetLeft = -320, OffsetRight = 320 };
        panel.AddThemeStyleboxOverride("panel", Styles.Window(24));
        Styles.ApplyGlass(panel, 0.94f);
        AddChild(panel);

        var col = Ui.VBox(Palette.Space3);
        panel.AddChild(col);
        col.AddChild(Ui.Text($"本次更新  {entry.Version}", Ui.TextStyle.Title));
        col.AddChild(new Divider { Color = Palette.AccentDim, Fade = Divider.FadeMode.End, CustomMinimumSize = new Vector2(0, 1) });

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        col.AddChild(scroll);
        var pad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        pad.AddThemeConstantOverride("margin_right", 14);
        scroll.AddChild(pad);
        // A real list, so the text wraps beside its bullet (see NewsScroll).
        var text = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, SelectionEnabled = true, ContextMenuEnabled = true, ScrollActive = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Text = $"[ul bullet=•]{string.Join('\n', entry.Items.Select(i => i.Replace("[", "[lb]")))}[/ul]",
        };
        text.AddThemeColorOverride("default_color", Palette.Text);
        text.AddThemeFontSizeOverride("normal_font_size", Palette.Scaled(16));
        pad.AddChild(text);

        var note = Ui.Text("下一个版本更新后会再显示。更早的版本见主菜单左侧的更新日志。", Ui.TextStyle.Caption);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(note);

        var row = Ui.HBox(Palette.Space2);
        col.AddChild(row);
        _never = new CheckBox { Text = "下次更新前不再提醒", FocusMode = FocusModeEnum.All, Disabled = Settings.Locked };
        row.AddChild(_never);
        row.AddChild(Ui.Spacer());
        var ok = Ui.Primary("知道了", Close);
        ok.CustomMinimumSize = new Vector2(130, 38);
        row.AddChild(ok);

        Modulate = Modulate with { A = 0 };
    }

    public override void _Ready() =>
        CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic).TweenProperty(this, "modulate:a", 1f, 0.14);

    void Close()
    {
        if (!IsInsideTree()) return;
        if (_never.ButtonPressed && !Settings.Locked) Settings.Update(s => s.Interface.HideNotesRelease = ForkRelease.Current);
        QueueFree();
    }

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (k.Keycode is Key.Escape or Key.Enter or Key.KpEnter) { Close(); GetViewport().SetInputAsHandled(); }
    }
}
