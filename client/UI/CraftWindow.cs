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

    PanelContainer _panel = null!;
    VBoxContainer _body = null!;

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = GameTheme.Theme;
        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -220, OffsetRight = 220, OffsetTop = -150, OffsetBottom = 150,
        };
        _panel.AddThemeStyleboxOverride("panel", Styles.Window(20));
        AddChild(_panel);
        _body = Ui.VBox(Palette.Space3);
        _panel.AddChild(_body);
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
        _body.AddChild(Ui.Text(UiLanguage.T("Making a magic item"), Ui.TextStyle.Title, Palette.AccentBright, 22));
        if (m.Kind == "craft-done")
        {
            _body.AddChild(Ui.Text(UiLanguage.T("The item is finished."), Ui.TextStyle.Body, Palette.Text));
        }
        else
        {
            string spell = d.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            string kind = KindName(d.GetProperty("kind").GetString() ?? "");
            _body.AddChild(Ui.Text($"{kind}: {spell}", Ui.TextStyle.Body, Palette.Text));
            _body.AddChild(Ui.Text(UiLanguage.F("Spell level {0}, caster level {1}", d.GetProperty("level").GetInt32(), d.GetProperty("casterLevel").GetInt32()), Ui.TextStyle.Caption, Palette.TextMuted));
            _body.AddChild(Ui.Text(UiLanguage.F("Market price {0} gp", d.GetProperty("market").GetInt64()), Ui.TextStyle.Caption, Palette.TextMuted));
            _body.AddChild(Ui.Text(UiLanguage.F("Cost: {0} gold, {1} experience", d.GetProperty("gold").GetInt32(), d.GetProperty("xp").GetInt32()), Ui.TextStyle.Body, Palette.Text));
            int days = d.GetProperty("days").GetInt32();
            _body.AddChild(Ui.Text(days > 0 ? UiLanguage.F("Work takes {0} days", days) : UiLanguage.T("Done at once"), Ui.TextStyle.Caption, Palette.TextMuted));
            bool made = d.GetProperty("made").GetBoolean();
            var problems = d.GetProperty("problems").EnumerateArray().Select(p => p.GetString() ?? "").ToList();
            if (made) _body.AddChild(Ui.Text(days > 0 ? UiLanguage.T("Work begun.") : UiLanguage.T("Item created."), Ui.TextStyle.Body, Palette.AccentBright));
            foreach (var p in problems) _body.AddChild(Ui.Text(Problem(p), Ui.TextStyle.Body, Palette.Danger));
        }
        _body.AddChild(Ui.Button(UiLanguage.T("Close"), () => Visible = false));
        Visible = true;
        MoveToFront();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Visible = false; GetViewport().SetInputAsHandled(); }
    }
}
