using OpenWinter.Client.UI.Kit;
using OpenWinter.Content;
using Godot;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// The title screen's scroll on the left: this fork's changelog and how to reach the maintainers. Collapsible,
/// open every time the menu starts. The changelog is <see cref="ForkChangelog"/> (changelog_zh.txt).
/// Player-facing, so written in Simplified Chinese.
/// </summary>
public partial class NewsScroll : VBoxContainer
{
    /// <summary>Contact lines (label, value). The value is selectable so players can copy it.</summary>
    public static readonly (string Label, string Value)[] Contacts =
    {
        ("小古群", "1058821241"),
        ("拳白群", "1095171374"),
        ("信箱", "owen901010@gmail.com"),
    };

    const string ReleasesPage = "https://github.com/owenKu1010/OpenWinter/releases";

    Button _toggle = null!;
    Control _body = null!;
    bool _open = true;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 4);
        MouseFilter = MouseFilterEnum.Ignore;

        _toggle = new Button { Flat = true, Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None };
        _toggle.AddThemeColorOverride("font_color", Palette.Accent);
        _toggle.AddThemeColorOverride("font_hover_color", Palette.AccentBright);
        _toggle.AddThemeColorOverride("font_pressed_color", Palette.AccentBright);
        _toggle.AddThemeFontSizeOverride("font_size", Palette.Scaled(17));
        _toggle.Pressed += () => SetOpen(!_open);
        AddChild(_toggle);

        var panel = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0.04f, 0.035f, 0.03f, 0.72f), Palette.Radius, Palette.AccentDim, 1, 14, 12));
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        var text = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, SelectionEnabled = true, ContextMenuEnabled = true,
            ScrollActive = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, Text = Bbcode(),
        };
        text.AddThemeColorOverride("default_color", Palette.Text);
        text.AddThemeFontSizeOverride("normal_font_size", Palette.Scaled(14));
        text.AddThemeFontSizeOverride("bold_font_size", Palette.Scaled(15));
        text.MetaClicked += meta => OS.ShellOpen(meta.AsString() == "releases" ? ReleasesPage : "mailto:" + Contacts[^1].Value);
        var pad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        pad.AddThemeConstantOverride("margin_right", 12);   // keep the text off the scrollbar
        pad.AddChild(text);
        scroll.AddChild(pad);
        panel.AddChild(scroll);
        _body = panel;
        AddChild(panel);
        SetOpen(true);
    }

    /// <summary>Opens or folds the scroll (the header stays).</summary>
    public void SetOpen(bool open)
    {
        _open = open;
        _body.Visible = open;
        _toggle.Text = (open ? "▾ " : "▸ ") + "更新日志与联系方式";
        _toggle.TooltipText = open ? "收起" : "展开";
    }

    public bool IsOpen => _open;

    /// <summary>The scroll's text: contact first (short), then the changelog. The meta links are fixed: never built from data.</summary>
    public static string Bbcode()
    {
        static string Esc(string s) => s.Replace("[", "[lb]");
        var sb = new System.Text.StringBuilder();
        sb.Append($"[b][color={Palette.Hex(Palette.AccentBright)}]联系方式[/color][/b]\n");
        foreach (var (label, value) in Contacts)
            sb.Append(value.Contains('@') ? $"{Esc(label)}：[url=mail]{Esc(value)}[/url]\n" : $"{Esc(label)}：{Esc(value)}\n");
        sb.Append("[color=#6f6b63]可选取文字后右键复制。[/color]\n\n");
        sb.Append($"[b][color={Palette.Hex(Palette.AccentBright)}]更新日志[/color][/b]\n");
        foreach (var (version, date, items) in ForkChangelog.UpTo(ForkChangelog.All, ForkRelease.Current))
        {
            sb.Append($"\n[b]{Esc(version)}[/b]  [color=#aba596]{Esc(date)}[/color]\n");
            // A real list, so the text wraps beside its bullet. A bullet typed in front of the line is left on a
            // line of its own, with an ordinary or a no-break space: Chinese has no spaces to wrap at.
            sb.Append($"[ul bullet=•]{string.Join('\n', items.Select(Esc))}[/ul]\n");
        }
        sb.Append("\n[color=#aba596]更早的版本见 [url=releases]GitHub 发布页[/url]。[/color]");
        return sb.ToString();
    }
}
