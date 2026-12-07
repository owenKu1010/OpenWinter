using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 制作陷阱（需求 500，J3，ApiLevel 230；使用者 12-06「製作陷阱依然沒有技能不會顯示灰色 要改成灰色 顯示說你沒有xx技能」）：
/// 问 trap-craft-list {}，服务端回通知 trap-craft {skill, ranks, traps:[{id, name, power, dc, chance, critFail,
/// components:[{resref, name, need, have}], can, why}]}；做一个送 trap-craft {id}，回同一个通知外加 result {id, ok, critFail, item}。
/// 按威力分组，每行：名字、DC、成功率、材料（够不够）、「制作」；做不了的整行变灰并写原因（no-skill＝你没有制作陷阱技能、
/// components＝缺哪些材料，其他代码照服务端的字）。服务端太旧不回通知时，退回原来的制作对话。
/// </summary>
public partial class TrapCraftWindow : UiTheme.Window
{
    public const string Kind = "trap-craft";

    public static TrapCraftWindow? Instance { get; private set; }

    public sealed record Component(string ResRef, string Name, int Need, int Have);
    public sealed record Trap(string Id, string Name, string Power, int Dc, double Chance, double CritFail, List<Component> Components, bool Can, string Why, string Kit = "");

    ClientSession _session = null!;
    VBoxContainer _body = null!;
    Label _skill = null!, _result = null!;
    List<Trap> _traps = [];
    bool _answered, _usable = true;
    string _skillName = "";
    PanelContainer _standBox = null!;
    DM.DmBlueprintPreview? _stand;
    Label _standName = null!;
    string _shownKit = "";

    static string Str(JsonElement d, string n) => d.TryGetProperty(n, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ValueKind == JsonValueKind.Number ? v.ToString() : "" : "";
    static int Int(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;
    static double Num(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
    static bool Bool(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;

    public static void Watch(ClientSession session) => session.NotifyReceived += m => { if (m.Kind == Kind) Instance?.Take(m); };

    /// <summary>Opens the window under <paramref name="host"/> and asks for the list; an older server (no answer) gets the conversation.</summary>
    public static void Show(Node host, ClientSession session)
    {
        if (Instance == null || !IsInstanceValid(Instance))
        {
            var w = Create<TrapCraftWindow>(UiLanguage.T("Craft a trap"), new Vector2(620, 600), "trap");
            w._session = session;
            w.MinSize = new Vector2(480, 300);
            w.AddResizeHandle();
            w.Build();
            w.TreeExiting += () => { if (Instance == w) Instance = null; };
            Instance = w;
            host.AddChild(w);
        }
        var me = Instance!;
        me._answered = false;
        me._result.Text = "";
        session.Request("trap-craft-list", new { });
        me.Rebuild();
        if (me.Position == Vector2.Zero) me.Position = ((me.GetViewportRect().Size - me.Size) / 2).Floor();
        me.Visible = true;
        WindowStack.Activate(me);
        me.GetTree().CreateTimer(1.5).Timeout += () =>
        {
            if (!IsInstanceValid(me) || me._answered || !me.Visible) return;
            me.Visible = false;
            session.Request("craft");   // no trap-craft yet on this server: the trap crafting conversation
        };
    }

    void Build()
    {
        _skill = Ui.Text("", Ui.TextStyle.Caption, Palette.TextSecondary);
        Body.AddChild(_skill);
        _result = Ui.Text("", Ui.TextStyle.Body, Palette.Success);
        _result.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Body.AddChild(_result);
        // The trap kit on a turning stand: the first trap until another is hovered (the user, 12-07: "全部的東西都要3d 預覽").
        _standBox = new PanelContainer { Name = "TrapStand", CustomMinimumSize = new Vector2(0, 150) };
        Body.AddChild(_standBox);
        _standName = Ui.Text("", Ui.TextStyle.Caption, Palette.TextSecondary);
        _standName.HorizontalAlignment = HorizontalAlignment.Center;
        Body.AddChild(_standName);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _body = Ui.VBox(Palette.Space2);
        _body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(_body);
        Body.AddChild(scroll);
    }

    public void Take(NotifyMessage m)
    {
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        _answered = true;
        var list = new List<Trap>();
        if (d.TryGetProperty("traps", out var ts) && ts.ValueKind == JsonValueKind.Array)
            foreach (var t in ts.EnumerateArray())
            {
                var comps = new List<Component>();
                if (t.TryGetProperty("components", out var cs) && cs.ValueKind == JsonValueKind.Array)
                    foreach (var c in cs.EnumerateArray()) comps.Add(new Component(Str(c, "resref"), Str(c, "name"), Math.Max(1, Int(c, "need")), Int(c, "have")));
                list.Add(new Trap(Str(t, "id"), Str(t, "name"), Str(t, "power"), Int(t, "dc"), Num(t, "chance"), Num(t, "critFail"), comps, Bool(t, "can"), Str(t, "why"), Str(t, "kit")));
            }
        _traps = list;
        _usable = !(d.TryGetProperty("usable", out var us) && us.ValueKind == JsonValueKind.False);
        _skillName = Str(d, "skillName");
        if (_skillName.Length == 0) _skillName = UiLanguage.T("Craft Trap");
        // J3's notice (說明-製作陷阱清單.md): skill is the skill's row, modifier the total; an older draft had skill as the total
        int total = d.TryGetProperty("modifier", out _) ? Int(d, "modifier") : Int(d, "skill");
        _skill.Text = UiLanguage.F("{0}: {1} ranks, modifier {2}", _skillName, Int(d, "ranks"), total);
        if (d.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.Object)
        {
            string name = list.FirstOrDefault(t => t.Id == Str(r, "id"))?.Name ?? "";
            bool ok = Bool(r, "ok");
            string rwhy = Str(r, "why");
            _result.Text = rwhy.Length > 0 ? Reason(new Trap("", name, "", 0, 0, 0, [], false, rwhy), _skillName) : ok ? UiLanguage.F("Made: {0}.", name) : Bool(r, "critFail") ? UiLanguage.F("Critical failure: the {0} went off in your hands.", name) : UiLanguage.F("Failed to make the {0}; the materials are spent.", name);
            _result.AddThemeColorOverride("font_color", ok ? Palette.Success : Palette.Danger);
        }
        Rebuild();
    }

    /// <summary>Why a trap can't be made, in the player's words.</summary>
    public static string Reason(Trap t, string skillName = "") => t.Why switch
    {
        "" when t.Can => "",
        "no-skill" => skillName.Length > 0 ? UiLanguage.F("You don't have the {0} skill.", skillName) : UiLanguage.T("You don't have the Craft Trap skill."),
        "no-kit" => UiLanguage.T("This trap is missing from the game."),
        "no-such-trap" => UiLanguage.T("There is no such trap."),
        "components" => UiLanguage.F("Missing: {0}", string.Join("、", t.Components.Where(c => c.Have < c.Need).Select(c => c.Need > 1 ? $"{c.Name} ×{c.Need - c.Have}" : c.Name))),
        _ => UiLanguage.T(t.Why),
    };

    void Rebuild()
    {
        if (!IsInstanceValid(_body)) return;
        foreach (var c in _body.GetChildren()) { _body.RemoveChild(c); c.QueueFree(); }
        if (!_answered) { _body.AddChild(Ui.Text("Asking…", Ui.TextStyle.Body, Palette.TextMuted)); return; }
        if (!_usable)
        {
            var none = Ui.Text(UiLanguage.F("You don't have the {0} skill.", _skillName), Ui.TextStyle.Body, Palette.Danger);
            none.Name = "TrapNoSkill";
            _body.AddChild(none);
        }
        if (_traps.Count == 0) { _body.AddChild(Ui.Text("No trap to make.", Ui.TextStyle.Body, Palette.TextMuted)); return; }
        foreach (var group in _traps.GroupBy(t => t.Power).OrderBy(g => Array.IndexOf(PowerOrder, g.Key) is var i && i < 0 ? 99 : i))
        {
            if (group.Key.Length > 0) _body.AddChild(Ui.Text(PowerName(group.Key), Ui.TextStyle.Strong, Palette.Accent));
            foreach (var t in group) _body.AddChild(Row(t));
        }
        if (_traps.All(t => t.Kit != _shownKit)) Look(_traps[0]);
    }

    /// <summary>A trap's kit on the stand; a kit with no model of its own shows a trap kit's kind, never an empty frame.</summary>
    void Look(Trap t)
    {
        _standName.Text = t.Name;
        if (t.Kit == _shownKit && _stand != null) return;
        _shownKit = t.Kit;
        if (_stand == null && _session.Content is { } content)
        {
            _stand = DM.DmBlueprintPreview.Make(content);
            _stand.Bare = true; _stand.Spin = true; _stand.Backdrop = new Color("1a130d");
            _standBox.AddChild(_stand);
        }
        if (_stand == null) return;
        const int TrapKit = 64;
        if (!(t.Kit.Length > 0 && _stand.ShowItem(t.Kit, orBag: false))) _stand.ShowBaseItem(TrapKit);
    }

    static readonly string[] PowerOrder = ["minor", "average", "strong", "deadly", "epic"];

    static string PowerName(string power) => power switch
    {
        "minor" => UiLanguage.T("Minor traps"),
        "average" => UiLanguage.T("Average traps"),
        "strong" => UiLanguage.T("Strong traps"),
        "deadly" => UiLanguage.T("Deadly traps"),
        "epic" => UiLanguage.T("Epic traps"),
        _ => UiLanguage.T(power),
    };

    Control Row(Trap t)
    {
        var card = new PanelContainer { Name = $"Trap{t.Id}" };
        card.MouseEntered += () => Look(t);
        card.AddThemeStyleboxOverride("panel", Styles.Box(t.Can ? Palette.Bg2 : Palette.Bg2.Darkened(0.25f), Palette.Radius, Palette.Line, 1, 10, 8));
        card.Modulate = t.Can ? Colors.White : new Color(1, 1, 1, 0.6f);
        var row = Ui.HBox(10);
        card.AddChild(row);
        var col = Ui.VBox(2);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(col);
        col.AddChild(Ui.Text(t.Name, Ui.TextStyle.Strong, t.Can ? Palette.Text : Palette.TextMuted));
        // J3 sends whole percents (0–100)
        string facts = UiLanguage.F("DC {0} · success {1}%", t.Dc, Math.Round(t.Chance));
        if (t.CritFail > 0) facts += "  ·  " + UiLanguage.F("materials lost {0}%", Math.Round(t.CritFail));
        col.AddChild(Ui.Text(facts, Ui.TextStyle.Caption, Palette.TextSecondary));
        if (t.Components.Count > 0)
        {
            var mats = Ui.Text(UiLanguage.T("Materials") + "：" + string.Join("、", t.Components.Select(c => $"{c.Name} {c.Have}/{c.Need}")), Ui.TextStyle.Caption,
                t.Components.Any(c => c.Have < c.Need) ? Palette.Danger : Palette.TextSecondary);
            mats.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(mats);
        }
        string why = Reason(t, _skillName);
        if (why.Length > 0) col.AddChild(Ui.Text(why, Ui.TextStyle.Caption, Palette.Danger));
        var make = Ui.Primary("Make", () => _session.Request("trap-craft", new { id = t.Id }));
        make.Name = $"TrapMake{t.Id}";
        make.Disabled = !t.Can || !_usable;
        make.TooltipText = why;
        make.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(make);
        return card;
    }
}
