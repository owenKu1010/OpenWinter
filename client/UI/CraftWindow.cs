using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 制作魔法物品窗：对空白药水瓶、卷轴、魔杖施法后，服务端发来「craft-quote」，这里列出种类、法术、施法者等级、
/// 市价、金币、经验、工时，以及做不成的原因；做成后显示已开工或已完成。Esc 或「关闭」收起。
/// </summary>
public partial class CraftWindow : Control
{
    public required ClientSession Session;
    public static Node? Layer;

    ParchmentSlip _panel = null!;
    VBoxContainer _body = null!;
    DM.DmBlueprintPreview? _stand;
    PanelContainer? _standBox;

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = GameTheme.Theme;
        _panel = new ParchmentSlip
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -210, OffsetRight = 210, OffsetTop = -250, OffsetBottom = 250,
        };
        AddChild(_panel);
        _body = _panel.Body;
        Session.NotifyReceived += OnNotify;
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    static string KindName(string kind) => kind switch
    {
        "Potion" => UiLanguage.T("Potion"), "Scroll" => UiLanguage.T("Scroll"), "Wand" => UiLanguage.T("Wand"),
        "Wondrous" => UiLanguage.T("Wondrous item"), "ArmsArmor" => UiLanguage.T("Arms and armor"), "Rod" => UiLanguage.T("Rod"),
        "Staff" => UiLanguage.T("Staff"), "Ring" => UiLanguage.T("Ring"), _ => kind,
    };

    /// <summary>A reason from the rules (English, with its numbers) in the player's language.</summary>
    internal static string Problem(string p)
    {
        var kind = System.Text.RegularExpressions.Regex.Match(p, @"^A (\w+) takes a spell of level (\d+) or lower\.$");
        if (kind.Success) return UiLanguage.F("A {0} takes a spell of level {1} or lower.", KindName(char.ToUpperInvariant(kind.Groups[1].Value[0]) + kind.Groups[1].Value[1..]), kind.Groups[2].Value);
        var nums = System.Text.RegularExpressions.Regex.Matches(p, @"\d+").Select(x => (object)x.Value).ToArray();
        int i = 0;
        string template = System.Text.RegularExpressions.Regex.Replace(p, @"\d+", _ => "{" + i++ + "}");
        return nums.Length == 0 ? UiLanguage.T(p) : UiLanguage.F(template, nums);
    }

    void OnNotify(OpenWinter.Net.NotifyMessage m)
    {
        if (m.Subject != Session.ControlledId || m.Kind is not ("craft-quote" or "craft-done")) return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        foreach (var c in _body.GetChildren()) c.QueueFree();
        _body.AddChild(CraftArt.InkText(UiLanguage.T("Making a magic item"), CraftArt.InkMuted, 13, style: Ui.TextStyle.Heading));
        if (m.Kind == "craft-done")
        {
            _body.AddChild(CraftArt.InkText(UiLanguage.T("The item is finished."), CraftArt.Ink, 19, style: Ui.TextStyle.Title));
            _panel.Stamp(ParchmentSlip.Seal.Ready);
        }
        else
        {
            string spell = d.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            string kind = KindName(d.GetProperty("kind").GetString() ?? "");
            _body.AddChild(CraftArt.InkText($"{kind}: {spell}", CraftArt.Ink, 19, style: Ui.TextStyle.Title));
            Stand(d.GetProperty("kind").GetString() ?? "");
            _body.AddChild(CraftArt.InkText(UiLanguage.F("Spell level {0}, caster level {1}", d.GetProperty("level").GetInt32(), d.GetProperty("casterLevel").GetInt32()), CraftArt.InkMuted, 13));
            _body.AddChild(CraftArt.Rule());
            _body.AddChild(CraftArt.Ledger(UiLanguage.T("Market price"), UiLanguage.F("{0} gp", d.GetProperty("market").GetInt64())));
            _body.AddChild(CraftArt.Ledger(UiLanguage.T("Gold"), UiLanguage.F("{0} gp", d.GetProperty("gold").GetInt32()), CraftArt.InkGold));
            _body.AddChild(CraftArt.Ledger(UiLanguage.T("Experience"), UiLanguage.F("{0} XP", d.GetProperty("xp").GetInt32()), CraftArt.InkXp));
            int days = d.GetProperty("days").GetInt32();
            _body.AddChild(CraftArt.Ledger(UiLanguage.T("Time"), days > 0 ? UiLanguage.F("{0} days of work", days) : UiLanguage.T("Done at once")));
            bool made = d.GetProperty("made").GetBoolean();
            var problems = d.GetProperty("problems").EnumerateArray().Select(p => p.GetString() ?? "").ToList();
            if (made) _body.AddChild(CraftArt.InkText(days > 0 ? UiLanguage.T("Work begun.") : UiLanguage.T("Item created."), CraftArt.InkGold, 16, style: Ui.TextStyle.Strong));
            if (problems.Count > 0) _body.AddChild(CraftArt.Rule());
            foreach (var p in problems) _body.AddChild(CraftArt.InkText("✗ " + Problem(p), CraftArt.InkRed, 14));
            _panel.Stamp(problems.Count > 0 ? ParchmentSlip.Seal.Missing : made ? ParchmentSlip.Seal.Ready : ParchmentSlip.Seal.None);
        }
        var close = Ui.Button(UiLanguage.T("Close"), () => Visible = false);
        close.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _body.AddChild(Ui.Pad(close, 0, 6, 0, 0));
        Visible = true;
        MoveToFront();
    }

    /// <summary>What is being made, on a turning stand: the blank of its kind (the user, 12-07: "全部的東西都要3d 預覽").</summary>
    void Stand(string kind)
    {
        if (Session.Content is not { } content) return;
        // made again for each quote: the body is cleared above
        _standBox = new PanelContainer { CustomMinimumSize = new Vector2(0, 140) };
        _standBox.AddThemeStyleboxOverride("panel", Styles.Box(new Color("120d09"), 6, CraftArt.Stitch with { A = 0.5f }, 1, 2));
        _stand = DM.DmBlueprintPreview.Make(content);
        _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
        _standBox.AddChild(_stand);
        _body.AddChild(_standBox);
        string blank = kind switch
        {
            "Potion" => OpenWinter.Game.Rules.ItemCreation.PotionBlueprint,
            "Scroll" => OpenWinter.Game.Rules.ItemCreation.ScrollBlueprint,
            "Wand" => OpenWinter.Game.Rules.ItemCreation.WandBlueprint,
            "Staff" => OpenWinter.Game.Rules.StaffMaking.Blueprint,
            "Ring" => "nw_it_mring001",
            "ArmsArmor" => "nw_wswls001",
            _ => "nw_it_mneck020",
        };
        _stand.ShowItem(blank);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Visible = false; GetViewport().SetInputAsHandled(); }
    }
}
