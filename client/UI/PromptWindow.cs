using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.CharGen;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 需求 462（J6，FORK_API 第 75 项）：脚本向玩家要一句话或要选一个生物时的两个小窗。
/// 通知 prompt-text {id,prompt,max} → 一句提示加输入框，「确定」送 prompt-text-answer {id,text,cancel:false}；
/// 通知 pick-creature {id,maxHd,list[{index,resref,name,hd,appearance}]} → 可搜索的清单加 3D 预览，送 pick-creature-answer {id,index,cancel}。
/// 「取消」、Esc 都送 cancel=true；id 原样送回。服务端发通知才出现，不用 HUD 入口。
/// </summary>
public partial class PromptWindow : Control
{
    public required ClientSession Session;

    PanelContainer _panel = null!;
    VBoxContainer _body = null!;
    int _id;
    bool _pick, _choice;
    int _index = -1;
    Func<string>? _text;

    public override void _Ready()
    {
        Visible = false;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;   // a question: the world waits behind it
        Theme = GameTheme.Theme;
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.35f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        _panel = new PanelContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f };
        _panel.AddThemeStyleboxOverride("panel", CraftArt.Window());
        AddChild(_panel);
        _body = Ui.VBox(10);
        _panel.AddChild(Ui.Pad(_body, 18, 14, 18, 14));
        Session.NotifyReceived += OnNotify;
    }

    public override void _ExitTree() => Session.NotifyReceived -= OnNotify;

    /// <summary>The server's question (public so development runs can hand it one).</summary>
    public void OnNotify(NotifyMessage m)
    {
        if (m.Kind is not ("prompt-text" or "pick-creature" or "prompt-choice")) return;
        // A newer question replaces one still open (the server keeps only the last one waiting).
        using var d = JsonDocument.Parse(m.Json);
        var r = d.RootElement;
        _id = r.GetProperty("id").GetInt32();
        _pick = m.Kind == "pick-creature";
        _choice = m.Kind == "prompt-choice";
        foreach (var c in _body.GetChildren()) { _body.RemoveChild(c); c.QueueFree(); }
        if (_choice) BuildChoice(r);
        else if (_pick) BuildPick(r); else BuildText(r);
        Visible = true;
        Ui.AnimateIn(_panel);
    }

    void Size(float w, float h)
    {
        _panel.OffsetLeft = -w / 2; _panel.OffsetRight = w / 2;
        _panel.OffsetTop = -h / 2; _panel.OffsetBottom = h / 2;
    }

    void BuildText(JsonElement r)
    {
        Size(520, 0);
        string prompt = NwnText.Strip(r.TryGetProperty("prompt", out var p) ? p.GetString() ?? "" : "");
        int max = r.TryGetProperty("max", out var mx) ? mx.GetInt32() : 64;
        var ask = Ui.Text(prompt.Length > 0 ? prompt : UiLanguage.T("Enter some text."), Ui.TextStyle.Body);
        ask.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        ask.CustomMinimumSize = new Vector2(460, 0);
        _body.AddChild(ask);
        var edit = new LineEdit { Name = "PromptEdit", MaxLength = Math.Max(1, max), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _body.AddChild(edit);
        var count = Ui.Text("", Ui.TextStyle.Caption, Palette.TextSecondary);
        count.HorizontalAlignment = HorizontalAlignment.Right;
        void Count(string t) => count.Text = UiLanguage.F("{0}/{1}", t.Length, max);
        Count("");
        edit.TextChanged += Count;
        _body.AddChild(count);
        _text = () => edit.Text;
        edit.TextSubmitted += _ => Answer(false);
        Footer();
        edit.CallDeferred(Control.MethodName.GrabFocus);
    }

    void BuildPick(JsonElement r)
    {
        Size(760, 500);
        int maxHd = r.TryGetProperty("maxHd", out var mh) ? mh.GetInt32() : 0;
        var list = r.GetProperty("list").EnumerateArray().Select(e => (
            Index: e.GetProperty("index").GetInt32(),
            Name: Name(e.GetProperty("name").GetString() ?? "", e.GetProperty("resref").GetString() ?? ""),
            Hd: e.TryGetProperty("hd", out var h) ? h.GetInt32() : 0,
            Look: e.TryGetProperty("appearance", out var a) ? a.GetInt32() : -1)).ToList();
        var head = Ui.HBox(10);
        _body.AddChild(head);
        head.AddChild(Ui.Text("Choose a creature", Ui.TextStyle.Title));
        head.AddChild(Ui.Spacer());
        if (maxHd > 0) head.AddChild(Ui.Text(UiLanguage.F("Up to {0} Hit Dice", maxHd), Ui.TextStyle.Caption, Palette.TextSecondary));
        var row = Ui.HBox(14);
        row.SizeFlagsVertical = SizeFlags.ExpandFill;
        _body.AddChild(row);
        var left = Ui.VBox(6);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(left);
        var search = new LineEdit { PlaceholderText = UiLanguage.T("Search") };
        left.AddChild(search);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        left.AddChild(scroll);
        var rows = Ui.VBox(3);
        rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(rows);
        var stage = PreviewStage.Create(Session.Content);
        stage.CustomMinimumSize = new Vector2(300, 0);
        stage.SizeFlagsHorizontal = SizeFlags.Fill;
        row.AddChild(stage);
        _index = -1;
        Button? ok = null;
        void Pick((int Index, string Name, int Hd, int Look) e)
        {
            _index = e.Index;
            foreach (var b in rows.GetChildren().OfType<Button>()) b.SetPressedNoSignal(b.Name.ToString() == $"Pick{e.Index}");
            stage.SetCaption(e.Name, e.Hd > 0 ? UiLanguage.F("{0} Hit Dice", e.Hd) : "");
            if (e.Look >= 0) { stage.Preview.Content ??= Session.Content; stage.Preview.Show(new Appearance { Type = e.Look, Gender = 0, Colors = new byte[4] }); }
            if (ok != null) ok.Disabled = false;
        }
        void Fill(string filter)
        {
            foreach (var c in rows.GetChildren()) { rows.RemoveChild(c); c.QueueFree(); }
            foreach (var e in list.Where(e => filter.Length == 0 || e.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
            {
                var b = Ui.Button(e.Hd > 0 ? $"{e.Name}   ·   {UiLanguage.F("{0} HD", e.Hd)}" : e.Name, () => Pick(e));
                b.Name = $"Pick{e.Index}";
                b.ToggleMode = true;
                b.Alignment = HorizontalAlignment.Left;
                b.SetPressedNoSignal(e.Index == _index);
                rows.AddChild(b);
            }
            if (list.Count == 0) rows.AddChild(Ui.Text("There is nothing to choose.", Ui.TextStyle.Caption, Palette.TextSecondary));
        }
        search.TextChanged += t => Fill(t.Trim());
        Fill("");
        ok = Footer();
        ok.Disabled = true;
    }

    /// <summary>
    /// Request 397 (J6, ApiLevel 103): notify prompt-choice {id, prompt, options:[{index, text}]}, a rod's powers and the like.
    /// Each line is a button that answers at once (prompt-choice-answer {id, index, cancel:false}); Cancel and Esc send cancel.
    /// </summary>
    void BuildChoice(JsonElement r)
    {
        Size(480, 0);
        string prompt = NwnText.Strip(r.TryGetProperty("prompt", out var p) ? p.GetString() ?? "" : "");
        var ask = Ui.Text(prompt.Length > 0 ? UiLanguage.T(prompt) : UiLanguage.T("Choose one."), Ui.TextStyle.Body);
        ask.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        ask.CustomMinimumSize = new Vector2(420, 0);
        _body.AddChild(ask);
        var list = Ui.VBox(6);
        // Many lines (a skill list, a feat list: request 578, 605) scroll in a box of their own instead of making the window taller than the screen.
        int rows = r.TryGetProperty("options", out var counted) && counted.ValueKind == JsonValueKind.Array ? counted.GetArrayLength() : 0;
        LineEdit? search = null;
        if (rows > 12)
        {
            // a long list (A16's truename lists, 40-60 lines): type to narrow it
            search = new LineEdit { Name = "PromptChoiceSearch", PlaceholderText = UiLanguage.T("Search"), ClearButtonEnabled = true };
            _body.AddChild(search);
        }
        if (rows > 8)
        {
            var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(440, 380), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroll.AddChild(list);
            _body.AddChild(scroll);
        }
        else _body.AddChild(list);
        if (r.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.Array)
            foreach (var o in options.EnumerateArray())
            {
                int index = o.TryGetProperty("index", out var iv) && iv.TryGetInt32(out var n) ? n : -1;
                string text = NwnText.Strip(o.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "");
                if (index < 0) continue;
                var b = Ui.Button(UiLanguage.T(text), () => { _index = index; Answer(false); });
                b.Name = $"Choice{index}";
                b.Alignment = HorizontalAlignment.Left;
                b.CustomMinimumSize = new Vector2(0, 40);
                list.AddChild(b);
            }
        if (list.GetChildCount() == 0) list.AddChild(Ui.Text("There is nothing to choose.", Ui.TextStyle.Caption, Palette.TextSecondary));
        if (search != null)
        {
            search.TextChanged += t =>
            {
                string f = t.Trim();
                foreach (var b in list.GetChildren().OfType<Button>()) b.Visible = f.Length == 0 || b.Text.Contains(f, StringComparison.OrdinalIgnoreCase);
            };
            search.TextSubmitted += _ =>   // Enter takes the only line left
            {
                var shown = list.GetChildren().OfType<Button>().Where(b => b.Visible).ToList();
                if (shown.Count == 1) shown[0].EmitSignal(BaseButton.SignalName.Pressed);
            };
            Callable.From(() => search.GrabFocus()).CallDeferred();
        }
        var foot = Ui.HBox(10);
        foot.Alignment = BoxContainer.AlignmentMode.End;
        _body.AddChild(foot);
        var cancel = Ui.Button("Cancel", () => Answer(true));
        cancel.Name = "PromptCancel";
        foot.AddChild(cancel);
        _index = -1;
    }

    /// <summary>A name column may hold a talk-table number.</summary>
    string Name(string name, string resref) =>
        uint.TryParse(name, out var strref) && Session.Content?.Resources.Talk?.Get(strref) is { Length: > 0 } s ? NwnText.Strip(s) : name.Length > 0 ? name : resref;

    Button Footer()
    {
        var foot = Ui.HBox(10);
        foot.Alignment = BoxContainer.AlignmentMode.End;
        _body.AddChild(foot);
        var cancel = Ui.Button("Cancel", () => Answer(true));
        cancel.Name = "PromptCancel";
        foot.AddChild(cancel);
        var ok = Ui.Primary("OK", () => Answer(false));
        ok.Name = "PromptOk";
        foot.AddChild(ok);
        return ok;
    }

    void Answer(bool cancel)
    {
        if (!Visible) return;
        if (_choice)
        {
            if (!cancel && _index < 0) return;
            Session.Request("prompt-choice-answer", new { id = _id, index = cancel ? -1 : _index, cancel });
        }
        else if (_pick)
        {
            if (!cancel && _index < 0) return;
            Session.Request("pick-creature-answer", new { id = _id, index = cancel ? -1 : _index, cancel });
        }
        else Session.Request("prompt-text-answer", new { id = _id, text = cancel ? "" : _text?.Invoke() ?? "", cancel });
        Visible = false;
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Visible && e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { Answer(true); GetViewport().SetInputAsHandled(); }
    }
}
