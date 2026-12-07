using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 作弊台顶端的提示条（目前开着哪些作弊、是否在记录）、角色页的“测试准备”与“测试组合”。
/// 测试组合 = 把作弊台发出的请求记下来，之后对任何目标重放一遍；存在 user://cheat-shelf.json。
/// </summary>
public partial class CheatWindow
{
    /// <summary>One recorded request; OnTarget means the replay puts the chosen target in.</summary>
    sealed record Step(string Kind, string Data, bool OnTarget);

    /// <summary>The requests a kit keeps. Those that name one particular object (an item, another creature) are left out.</summary>
    static readonly string[] Recordable =
    [
        "cheat", "cheat-level", "cheat-class", "cheat-give", "cheat-learn", "cheat-know", "cheat-forget", "cheat-template",
        "cheat-restore", "cheat-clear", "cheat-spawn", "cheat-effect", "cheat-nocost", "cheat-mark",
    ];

    List<Step>? _recording;
    HBoxContainer? _banner;
    Label? _bannerText;
    Button? _allOff;
    int _readyClass = -1, _readyLevel = 20;
    string _kitName = "";

    void Record(string kind, object data)
    {
        if (_recording == null || !Recordable.Contains(kind)) return;
        var o = JsonSerializer.SerializeToNode(data)!.AsObject();
        bool onTarget = o["target"] is { } t && t.GetValue<uint>() == _target;
        if (o.ContainsKey("target") && !onTarget) return;
        o.Remove("target");
        _recording.Add(new Step(kind, o.ToJsonString(), onTarget));
        ShowBanner();
    }

    // ------------------------------------------------------------------ the banner

    static readonly (string Key, string Name)[] Standing =
    [
        ("flag:nocost", "Nothing used up"), ("flag:plot", "Plot"), ("flag:immortal", "Immortal"), ("flag:noprereq", "Ignore prerequisites"),
    ];

    /// <summary>The standing cheats the log says are on for the chosen target (the newest entry of each wins).</summary>
    List<(string Key, string Name)> On()
    {
        var last = new Dictionary<string, string>();
        if (_log is { ValueKind: JsonValueKind.Array } log)
            foreach (var e in log.EnumerateArray())
            {
                // the entries' names come capitalised from some handlers and not from others
                string P(string name) => e.EnumerateObject().Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(p => p.Value.ToString()).FirstOrDefault() ?? "";
                if (P("target") == _target.ToString()) last[P("key")] = P("after");
            }
        return Standing.Where(s => last.GetValueOrDefault(s.Key) == "1").ToList();
    }

    void MakeBanner(Container into)
    {
        _banner = Ui.HBox(Palette.Space2);
        _banner.Visible = false;
        _bannerText = Ui.Text("", Ui.TextStyle.Small, Palette.Warning);
        _bannerText.Name = "CheatBanner";
        _bannerText.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _banner.AddChild(_bannerText);
        _allOff = Ui.Ghost("Turn all off", () =>
        {
            foreach (var (key, _) in On()) Cheat(key, "0");
        });
        _allOff.Name = "CheatAllOff";
        _banner.AddChild(_allOff);
        into.AddChild(_banner);
    }

    void ShowBanner()
    {
        if (_banner == null || _bannerText == null || _allOff == null) return;
        var on = On();
        var parts = new List<string>();
        if (on.Count > 0) parts.Add(UiLanguage.F("Switched on: {0}", string.Join(UiLanguage.T(", "), on.Select(s => UiLanguage.T(s.Name)))));
        if (_recording != null) parts.Add(UiLanguage.F("Recording: {0} steps", _recording.Count));
        _bannerText.Text = string.Join("　·　", parts);
        _allOff.Visible = on.Count > 0;
        _banner.Visible = parts.Count > 0;
    }

    // ------------------------------------------------------------------ ready for testing

    void BuildReady()
    {
        _body.AddChild(Ui.Section("Ready for testing"));
        var row = Ui.HBox(Palette.Space2);
        row.AddChild(Ui.Text("Level", Ui.TextStyle.Body));
        Number(row, "CheatReadyLevel", 1, 40, _readyLevel, v => _readyLevel = v);
        // only the player's own classes and total level are known here; others are just given the experience
        bool levels = Self && _classes.Count > 0;
        if (levels)
        {
            if (!_classes.Any(k => k.Id == _readyClass)) _readyClass = _classes.OrderByDescending(k => k.Level).First().Id;
            ClassPicker(row, "CheatReadyClass", _classes.Select(k => (k.Id, $"{Tlk("classes", k.Id, "Name")} {k.Level}")), _readyClass, id => _readyClass = id);
        }
        _body.AddChild(row);
        var make = Ui.Button(levels ? "Level up, a million gold, all restored" : "Experience, a million gold, all restored", () =>
        {
            int more = _readyLevel - _classes.Sum(k => k.Level);
            if (!levels) Change("cheat-level", new { target = _target, level = _readyLevel });
            else if (more > 0) Do("cheat-class", new { target = _target, @class = _readyClass, levels = more });
            Change("cheat", new { target = _target, key = "gold", value = "1000000" });
            Do("cheat-restore", new { target = _target });
        });
        make.Name = "CheatReady";
        _body.AddChild(make);
        if (levels) _body.AddChild(Note("The levels are taken in the class chosen, with automatic choices, and cannot be undone.", Palette.TextSecondary));
    }

    // ------------------------------------------------------------------ test kits

    void BuildKits()
    {
        _body.AddChild(Ui.Section("Test kits"));
        _body.AddChild(Note("Record what you do in this console (levels, feats, spells, items given, creatures spawned), save it, and apply it again with one press. Changes to one particular item or creature are not recorded. Levels are kept as how many were added.", Palette.TextSecondary));
        var row = Ui.HBox(Palette.Space2);
        if (_recording == null)
        {
            var start = Ui.Button("Start recording", () => { _recording = []; ShowBanner(); Rebuild(); });
            start.Name = "CheatKitStart";
            row.AddChild(start);
        }
        else
        {
            var name = new LineEdit { Name = "CheatKitName", PlaceholderText = UiLanguage.T("Name of the kit"), Text = _kitName, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            name.TextChanged += t => _kitName = t;
            row.AddChild(name);
            var save = Ui.Button("Stop and save", () =>
            {
                if (_recording.Count == 0) { Say(UiLanguage.T("Nothing has been recorded yet."), Palette.Warning); return; }
                string kit = _kitName.Trim().Length > 0 ? _kitName.Trim() : UiLanguage.F("Kit {0}", Kept.Kits.Count + 1);
                Kept.Kits[kit] = _recording;
                SaveShelf();
                _recording = null;
                _kitName = "";
                ShowBanner();
                Rebuild();
            });
            save.Name = "CheatKitSave";
            row.AddChild(save);
            row.AddChild(Ui.Ghost("Cancel", () => { _recording = null; ShowBanner(); Rebuild(); }));
        }
        _body.AddChild(row);
        int i = 0;
        foreach (var (kit, steps) in Kept.Kits)
        {
            var line = Ui.HBox(Palette.Space2);
            var label = Ui.Text(UiLanguage.F("{0} ({1} steps)", kit, steps.Count), Ui.TextStyle.Body);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.ClipText = true;
            line.AddChild(label);
            var apply = Ui.Button("Apply", () => Replay(steps));
            apply.Name = $"CheatKitApply{i++}";
            line.AddChild(apply);
            line.AddChild(Ui.Ghost("Delete", () => { Kept.Kits.Remove(kit); SaveShelf(); Rebuild(); }));
            _body.AddChild(line);
        }
    }

    void Replay(List<Step> steps)
    {
        foreach (var step in steps.ToList())
        {
            var o = JsonNode.Parse(step.Data)!.AsObject();
            if (step.OnTarget) o["target"] = _target;
            _changing = true;
            _logged = false;
            _session.Request(step.Kind, o);
        }
        Say(UiLanguage.F("Sent {0} steps.", steps.Count), Palette.Success);
    }
}
