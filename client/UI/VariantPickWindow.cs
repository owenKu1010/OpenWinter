using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 变体的选择（需求 463、453，J4，ApiLevel 81，docs/FORK_API.md「变体的选择」）：有的职业变体留一样东西给玩家选——
/// DOMAIN＝术士「域能力」挑一个牧师域，SPELL＝龙血术士 4 级挑一个已知、低于最高环的法术变成每日数次的类法术能力
/// （每开新环可改选）。问 variant-pick-list {class}，选 variant-pick {class,label,value}（选不了服务端回一行讯息），
/// 两者都回通知 variant-picks {class,picks:[{label,name,kind,uses,chosen,canPick,options:[{id,name}]}]}。
/// 角色面板收到角色表时替每个职业问一次，有选项才出「变体选择」按钮，有没选的就亮起来；这个窗口列出全部。
/// </summary>
public partial class VariantPickWindow : UiTheme.Window
{
    public const string Kind = "variant-picks";

    public static VariantPickWindow? Instance { get; private set; }

    /// <summary>The server's last answer for each class: what can be picked there (empty when nothing).</summary>
    public static readonly Dictionary<int, List<Pick>> ByClass = new();
    /// <summary>Raised when an answer changes <see cref="ByClass"/> (the character sheet lights its button).</summary>
    public static event Action? Changed;

    public sealed record Option(int Id, string Name);
    public sealed record Pick(int Class, string Label, string Name, string What, int Uses, int Chosen, bool CanPick, List<Option> Options)
    {
        /// <summary>Something still to choose: nothing chosen yet and the server lets one be chosen.</summary>
        public bool Pending => CanPick && Chosen < 0;
    }

    public static bool AnyPending => ByClass.Values.Any(l => l.Any(p => p.Pending));
    public static bool Any => ByClass.Values.Any(l => l.Count > 0);

    ClientSession _session = null!;
    VBoxContainer _body = null!;
    readonly Dictionary<string, int> _draft = new();

    /// <summary>Takes a variant-picks notice into the cache (called for every notice, window or not).</summary>
    public static void Take(NotifyMessage m)
    {
        if (m.Kind != Kind) return;
        using var d = JsonDocument.Parse(m.Json);
        var r = d.RootElement;
        int cls = r.TryGetProperty("class", out var c) && c.TryGetInt32(out var cv) ? cv : -1;
        if (cls < 0) return;
        var list = new List<Pick>();
        if (r.TryGetProperty("picks", out var picks) && picks.ValueKind == JsonValueKind.Array)
            foreach (var p in picks.EnumerateArray())
            {
                var options = new List<Option>();
                if (p.TryGetProperty("options", out var o) && o.ValueKind == JsonValueKind.Array)
                    foreach (var e in o.EnumerateArray()) options.Add(new Option(Int(e, "id", -1), Str(e, "name")));
                list.Add(new Pick(cls, Str(p, "label"), Str(p, "name"), Str(p, "kind"), Int(p, "uses"), Int(p, "chosen", -1),
                    p.TryGetProperty("canPick", out var cp) && cp.ValueKind == JsonValueKind.True, options));
            }
        ByClass[cls] = list;
        Changed?.Invoke();
        if (Instance != null && GodotObject.IsInstanceValid(Instance) && Instance.Visible) Instance.Rebuild();
    }

    static string Str(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static int Int(JsonElement d, string n, int dflt = 0) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : dflt;

    public static VariantPickWindow Create(ClientSession session)
    {
        var w = Create<VariantPickWindow>(UiLanguage.T("Variant choices"), new Vector2(560, 440), "character");
        w._session = session;
        w.MinSize = new Vector2(440, 260);
        w.MaxSize = new Vector2(1000, 1200);
        w.AddResizeHandle();
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        w._body = Ui.VBox(Palette.Space3);
        w._body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(w._body);
        w.Body.AddChild(scroll);
        w.TreeExiting += () => { if (Instance == w) Instance = null; };
        Instance = w;
        return w;
    }

    /// <summary>Opens the window under <paramref name="host"/> (made once) and asks again for every class it knows.</summary>
    public static void Show(Node host, ClientSession session, IEnumerable<int> classes)
    {
        if (Instance == null || !GodotObject.IsInstanceValid(Instance)) { var w = Create(session); host.AddChild(w); }
        foreach (var c in classes) session.Request("variant-pick-list", new { @class = c });
        Instance!.Open();
    }

    public void Open()
    {
        _draft.Clear();
        Rebuild();
        if (Position == Vector2.Zero) Position = ((GetViewportRect().Size - Size) / 2).Floor();
        Visible = true;
        MoveToFront();
    }

    string ClassName(int cls) => Session_Talk("classes", cls, "Name") is { Length: > 0 } n ? n : UiLanguage.F("Class {0}", cls);

    string Session_Talk(string table, int row, string column)
    {
        var res = _session.Content?.Resources;
        if (res == null) return "";
        return uint.TryParse(res.TwoDA(table).Get(row, column), out var strref) && res.Talk?.Get(strref) is { Length: > 0 } s ? NwnText.Strip(s) : "";
    }

    void Rebuild()
    {
        if (!IsInstanceValid(_body)) return;
        foreach (var c in _body.GetChildren()) { _body.RemoveChild(c); c.QueueFree(); }
        var intro = Ui.Text("Some class variants leave a choice to you. Pick here; a choice that can be changed later says so.", Ui.TextStyle.Caption, Palette.TextSecondary);
        intro.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        intro.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _body.AddChild(intro);
        if (!Any) { _body.AddChild(Ui.Text("Nothing to choose: none of your class variants leaves a choice.", Ui.TextStyle.Body, Palette.TextMuted)); return; }
        foreach (var (cls, picks) in ByClass.OrderBy(k => k.Key))
        {
            if (picks.Count == 0) continue;
            _body.AddChild(Ui.Section(ClassName(cls)));
            foreach (var p in picks) _body.AddChild(Card(p));
        }
    }

    Control Card(Pick p)
    {
        var card = new PanelContainer { Name = $"VariantPick_{p.Class}_{p.Label}" };
        card.AddThemeStyleboxOverride("panel", Styles.Box(Palette.Bg2, Palette.Radius, p.Pending ? Palette.AccentBright : Palette.Line, 1, 12, 10));
        var box = Ui.VBox(6);
        card.AddChild(box);
        var head = Ui.HBox(8);
        box.AddChild(head);
        var title = Ui.Text(p.Name.Length > 0 ? p.Name : p.Label, Ui.TextStyle.Strong);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        if (p.Pending) head.AddChild(Ui.Text("To choose", Ui.TextStyle.Caption, Palette.AccentBright));

        string what = p.What.ToUpperInvariant() switch
        {
            "DOMAIN" => UiLanguage.T("Choose one cleric domain: you gain its granted power."),
            "SPELL" => p.Uses > 0
                ? UiLanguage.F("Choose one spell you know below your highest spell level: you can use it {0} times a day as a spell-like ability. You know one spell fewer of that level and have one slot fewer of it and of the level above. Each time you gain a new spell level you may choose again.", p.Uses)
                : UiLanguage.T("Choose one spell you know below your highest spell level: it becomes a spell-like ability. Each time you gain a new spell level you may choose again."),
            _ => "",
        };
        if (what.Length > 0)
        {
            var w = Ui.Text(what, Ui.TextStyle.Caption, Palette.TextSecondary);
            w.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            w.CustomMinimumSize = new Vector2(300, 0);
            w.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            box.AddChild(w);
        }
        string now = p.Chosen >= 0 ? p.Options.FirstOrDefault(o => o.Id == p.Chosen)?.Name ?? OptionName(p, p.Chosen) : "";
        box.AddChild(Ui.Text(now.Length > 0 ? UiLanguage.F("Chosen: {0}", now) : UiLanguage.T("Nothing chosen yet."), Ui.TextStyle.Body, now.Length > 0 ? Palette.Success : Palette.TextMuted));

        if (!p.CanPick)
        {
            if (p.Chosen >= 0 && p.What.Equals("SPELL", StringComparison.OrdinalIgnoreCase))
                box.AddChild(Ui.Text("You can choose again when you gain a new spell level.", Ui.TextStyle.Caption, Palette.TextMuted));
            else if (p.Chosen < 0)
                box.AddChild(Ui.Text("Nothing can be chosen yet.", Ui.TextStyle.Caption, Palette.TextMuted));
            return card;
        }
        if (p.Options.Count == 0) { box.AddChild(Ui.Text("There is nothing to choose from yet.", Ui.TextStyle.Caption, Palette.TextMuted)); return card; }

        var row = Ui.HBox(8);
        box.AddChild(row);
        var options = p.Options.OrderBy(o => o.Name, StringComparer.CurrentCulture).ToList();
        var pick = new OptionButton { Name = $"VariantOption_{p.Class}_{p.Label}", SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None };
        string key = $"{p.Class}/{p.Label}";
        int start = _draft.TryGetValue(key, out var d) ? d : p.Chosen;
        foreach (var o in options) pick.AddItem(o.Name.Length > 0 ? o.Name : OptionName(p, o.Id));
        int at = options.FindIndex(o => o.Id == start);
        pick.Selected = at;
        if (at < 0) pick.Text = UiLanguage.T("Choose…");
        row.AddChild(pick);
        var set = Ui.Primary(p.Chosen >= 0 ? "Change" : "Choose", () =>
        {
            if (!_draft.TryGetValue(key, out var v) || v < 0) return;
            _session.Request("variant-pick", new { @class = p.Class, label = p.Label, value = v });
        });
        set.Name = $"VariantSet_{p.Class}_{p.Label}";
        set.Disabled = at < 0 || start == p.Chosen;
        pick.ItemSelected += i =>
        {
            _draft[key] = options[(int)i].Id;
            set.Disabled = options[(int)i].Id == p.Chosen;
        };
        row.AddChild(set);
        return card;
    }

    /// <summary>An option the server sent without a name: a domain or spell row, named from the game's tables.</summary>
    string OptionName(Pick p, int id) =>
        (p.What.Equals("DOMAIN", StringComparison.OrdinalIgnoreCase) ? Session_Talk("domains", id, "Name") : Session_Talk("spells", id, "Name")) is { Length: > 0 } s ? s : id.ToString();
}
