using Godot;
using OpenWinter.Aurora.Resources;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// The start-up suggestion on the main menu: when CEP 1, 2, 3 or Project Q is in neither the user's hak folder, the
/// game's data folders nor the Steam Workshop subscriptions, lists every pack with whether it was found, and for the
/// missing ones what installing it changes and a button to its Workshop page. The list scrolls, so a small window
/// still shows the buttons. "下次更新前不再提醒" is kept in the settings until another release runs. A fork addition.
/// </summary>
public partial class AssetPackPrompt : Control
{
    static bool _shownThisRun;

    /// <summary>What installing each pack changes, in the player's words.</summary>
    static readonly Dictionary<string, string> Changes = new()
    {
        ["cep1"] = "社区扩展包第一版。较早的社区模组用的生物、可放置物件、头像和物品外观；缺了会出现隐形生物、物件不见或模组提示缺少 hak 而进不去。CEP 1 的文件包含在 CEP 2.71 的工坊下载里，订阅 CEP 2 就会一起装好。",
        ["cep2"] = "社区扩展包 2.71，用得最广的资源包。新增大量生物、种族外观、体型、地块、门、天空，以及武器和盔甲外观；以 CEP 为基础的模组都要它。PRC8 也有对应的合并包（prc8_cep271_mrg）。",
        ["cep3"] = "社区扩展包第三版，增强版时代的新资源包。新增头部、体型、盔甲部件、地块和法术特效，新近的模组会用到。",
        ["projectq"] = "Project Q。高质量的物品、盔甲、盾牌、种族外观、地块和音效；不少持久世界和模组以它为基础。",
    };

    /// <summary>
    /// Once per run: shows the suggestion over <paramref name="host"/> if a pack is missing and it was not turned off.
    /// <paramref name="force"/> shows it anyway (for screenshots).
    /// </summary>
    public static void ShowOnce(Control host, GamePaths paths, bool force = false, bool allMissing = false)
    {
        if (!force && (_shownThisRun || Settings.Current.Interface.HideAssetPackPrompt)) return;
        _shownThisRun = true;
        IReadOnlyList<(AssetPacks.Pack Pack, AssetPacks.Where Where)> found;
        try { found = AssetPacks.Check(paths); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        if (allMissing) found = found.Select(f => (f.Pack, AssetPacks.Where.Missing)).ToList();
        if (!force && found.All(f => f.Where != AssetPacks.Where.Missing)) return;
        host.AddChild(new AssetPackPrompt(found));
    }

    CheckBox _never = null!;

    AssetPackPrompt(IReadOnlyList<(AssetPacks.Pack Pack, AssetPacks.Where Where)> found)
    {
        MouseFilter = MouseFilterEnum.Stop;
        ZIndex = 100;
        Theme = GameTheme.Theme;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.55f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });

        // Centred, at most 640 wide and 86% of the window high; the pack list in the middle takes what is left and scrolls.
        var panel = new PanelContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.07f, AnchorBottom = 0.93f, OffsetLeft = -320, OffsetRight = 320 };
        panel.AddThemeStyleboxOverride("panel", Styles.Window(24));
        Styles.ApplyGlass(panel, 0.94f);
        AddChild(panel);

        var col = Ui.VBox(Palette.Space3);
        panel.AddChild(col);
        int missing = found.Count(f => f.Where == AssetPacks.Where.Missing);
        col.AddChild(Ui.Text("建议安装的资源包", Ui.TextStyle.Title));
        col.AddChild(new Divider { Color = Palette.AccentDim, Fade = Divider.FadeMode.End, CustomMinimumSize = new Vector2(0, 1) });
        var lead = Ui.Text((missing > 0 ? $"有 {missing} 个常用的社区资源包没有找到" : "常用的社区资源包都找到了")
            + "（已查：文档\\Neverwinter Nights\\hak、游戏 data 文件夹、Steam 创意工坊订阅）。"
            + "它们只影响需要它们的模组：没装时官方战役照常能玩，但用到它们的模组会缺生物、物件或进不去。", Ui.TextStyle.Secondary);
        lead.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(lead);

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        col.AddChild(scroll);
        var pad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        pad.AddThemeConstantOverride("margin_right", 14);
        scroll.AddChild(pad);
        var list = Ui.VBox(Palette.Space3);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        pad.AddChild(list);
        foreach (var (pack, where) in found.OrderBy(f => f.Where != AssetPacks.Where.Missing)) list.AddChild(Row(pack, where));

        var how = Ui.Text("安装方法：在 Steam 创意工坊订阅（启动游戏时自动下载），或把 .hak 文件放进 文档\\Neverwinter Nights\\hak。装好后重开游戏，这个提示就不会再出现。", Ui.TextStyle.Caption);
        how.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(how);

        var row = Ui.HBox(Palette.Space2);
        col.AddChild(row);
        _never = new CheckBox { Text = "下次更新前不再提醒", FocusMode = FocusModeEnum.All, Disabled = Settings.Locked };
        row.AddChild(_never);
        row.AddChild(Ui.Spacer());
        var ok = Ui.Primary("知道了", Close);
        ok.CustomMinimumSize = new Vector2(130, 38);
        row.AddChild(ok);

        Modulate = Modulate with { A = 0 };
        CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic).TweenProperty(this, "modulate:a", 1f, 0.14);
    }

    static Control Row(AssetPacks.Pack pack, AssetPacks.Where where)
    {
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.RadiusSmall, Palette.Line, 1, 14, 10));
        var col = Ui.VBox(Palette.Space1);
        box.AddChild(col);
        var head = Ui.HBox(Palette.Space2);
        col.AddChild(head);
        head.AddChild(Ui.Text(pack.Name, Ui.TextStyle.Heading));
        var (state, color) = where switch
        {
            AssetPacks.Where.Folder => ("已安装（hak 文件夹）", Palette.Success),
            AssetPacks.Where.Workshop => ("已安装（创意工坊）", Palette.Success),
            _ => ("未安装", Palette.Warning),
        };
        var tag = Ui.Text(state, Ui.TextStyle.Strong, color);
        tag.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(tag);
        if (where != AssetPacks.Where.Missing) return box;

        var text = Ui.Text("装了会：" + Changes[pack.Id], Ui.TextStyle.Body);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(text);
        var links = Ui.HBox(Palette.Space2);
        col.AddChild(links);
        string page = AssetPacks.WorkshopPage(pack);
        links.AddChild(Ui.Button("打开 Steam 创意工坊页", () => OS.ShellOpen(page)));
        return box;
    }

    void Close()
    {
        if (!IsInsideTree()) return;
        if (_never.ButtonPressed && !Settings.Locked)
        {
            var next = Settings.Current.Clone();
            next.Interface.HideAssetPackPrompt = true;
            Settings.Commit(next);
        }
        QueueFree();
    }

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (k.Keycode is Key.Escape or Key.Enter or Key.KpEnter) { Close(); GetViewport().SetInputAsHandled(); }
    }
}
