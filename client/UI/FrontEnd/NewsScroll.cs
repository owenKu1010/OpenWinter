using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// The title screen's scroll on the left: this fork's changelog and how to reach the maintainers. Collapsible,
/// open every time the menu starts. The text is built in (no network: GitHub is often out of reach), so add the
/// new release's highlights to <see cref="Changelog"/> in the commit that bumps <c>ForkRelease.Current</c>.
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

    /// <summary>Newest first: (version, date, highlights). Older releases are on the GitHub releases page.</summary>
    public static readonly (string Version, string Date, string[] Items)[] Changelog =
    {
        ("v0.2.0-zh.10", "2026-12-03", new[]
        {
            "修正：进游戏后地面出现大片绿色色块（zh.8、zh.9 都有）。",
        }),
        ("v0.2.0-zh.9", "2026-12-03", new[]
        {
            "临时更新：建角的「已完善职业」「已完善种族」分页补齐，魂之弓、盗法者和新增种族现在都列得到。",
            "训练场模组加了中文提示卡，提醒进场先点它。",
        }),
        ("v0.2.0-zh.8", "2026-12-03", new[]
        {
            "队友操作：可直接操作跟班、动物伙伴、魔宠和召唤生物（默认关，预览）。",
            "回合制能轮流行动了，但还没有先攻条和回合按钮（默认关，预览）。",
            "PnP：伤害减免照 3.5 的穿透条件；飞行模式、攀爬、年龄、地形天候。",
            "位面与印记城、打造药水卷轴魔杖、一批职业能力（多数需要对应资料）。",
            "主菜单可转换模组、有更新消息栏；选项里可以打包日志回报问题。",
            "修正一批玩家回报的问题；等级不再限制在 40 级。",
        }),
        ("v0.2.0-zh.7", "2026-12-01", new[]
        {
            "走路遇到挡路的人会绕过去；范围圈颜色分红（误伤队友）、蓝（只伤敌人）、绿（帮助队友）。",
            "超魔：能量替换照原书，并能与其他超魔、连锁、延迟一起用；备法页与环位不再消失。",
            "PRC8：读档后选灵能／法术的窗口会回来；魂能休息后恢复；永久加值生效。",
            "模组：找得到工坊与游戏资料夹里的 hak；缺 hak 或 tlk 会先提示。",
            "建角多「全部职业」分页、可收藏职业；升级可显示还不能选的专长和原因。",
            "队友升级可改由玩家自己选；死亡面板重做；PnP 子规则 15 项各自开关。",
        }),
        ("v0.2.0-zh.6", "2026-11-30", new[]
        {
            "联机协议改为第 4 版，主机和所有玩家都要更新。",
            "修正暂存文件夹无法写入时存档崩溃；牧师等准备型职业改回整张法术表。",
            "选角画面可切换 PnP／经典规则；打开主菜单时检查更新。",
            "快速增益方案；瞬发与自发超魔照原书；擒抱可选压制、拖动。",
        }),
        ("v0.2.0-zh.5", "2026-11-29", new[]
        {
            "快捷施法窗口（默认 F）；状态效果图标与窗口；任务追踪。",
            "3.5 新超魔可叠在同一个法术上；卷宗学者、九剑。",
            "飞行、游泳、种族速度与黑暗视觉；选装「便利性调整」。",
        }),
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
        _toggle.AddThemeFontSizeOverride("font_size", 17);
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
        text.AddThemeFontSizeOverride("normal_font_size", 14);
        text.AddThemeFontSizeOverride("bold_font_size", 15);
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
        sb.Append("[b][color=#f2cf86]联系方式[/color][/b]\n");
        foreach (var (label, value) in Contacts)
            sb.Append(value.Contains('@') ? $"{Esc(label)}：[url=mail]{Esc(value)}[/url]\n" : $"{Esc(label)}：{Esc(value)}\n");
        sb.Append("[color=#6f6b63]可选取文字后右键复制。[/color]\n\n");
        sb.Append("[b][color=#f2cf86]更新日志[/color][/b]\n");
        foreach (var (version, date, items) in Changelog)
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
