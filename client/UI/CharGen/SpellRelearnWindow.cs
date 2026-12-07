using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Game.Progression;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>
/// Picks again the spells a character is owed without taking a level (the server's "spell-relearn-offer":
/// an earlier version emptied a bard's or sorcerer's known spells, and saves kept the empty list). One step,
/// the level-up's own spell step, on the server's "spell-relearn-plan"; one class at a time.
/// </summary>
public partial class SpellRelearnWindow : UiTheme.Window
{
    const string Title = "Relearn spells";
    const string Hint = "This character knows fewer spells than its class gives. Choose the missing ones; closing the window asks again the next time you play.";

    public ClientSession Session = null!;
    ChargenModel? _model;
    LevelSteps? _steps;
    LevelChoice _choice = new();
    LevelPlanView? _plan;
    bool _pendingAuto;
    readonly Dictionary<(string, int), (string Name, string Text)> _descCache = new();
    (string, int) _describing;
    WizardFrame _f = null!;

    public static SpellRelearnWindow Create(ClientSession session)
    {
        var w = Create<SpellRelearnWindow>(Title, new Vector2(1180, 680));
        w.Session = session;
        w.Material = null;
        w.AnchorLeft = w.AnchorRight = w.AnchorTop = w.AnchorBottom = 0.5f;
        w.OffsetLeft = -590; w.OffsetRight = 590; w.OffsetTop = -340; w.OffsetBottom = 340;
        return w;
    }

    public override void _Ready()
    {
        Theme = GameTheme.Theme;
        _f = WizardFrame.Build(Body, Title, summary: false);
        _f.Cancel.Pressed += () => Close();
        _f.Back.Visible = false;
        _f.Export.Visible = false;
        _f.Import.Visible = false;
        _f.Next.Text = "Learn";
        _f.Next.Pressed += Apply;
        _f.Recommend.Pressed += () => { _pendingAuto = true; _choice.Spells.Clear(); Validate(auto: true); };
        _f.SetDescription(Title, Hint, null);
        Session.NotifyReceived += OnNotify;
    }

    /// <summary>Opens for a class of the controlled character that is owed spells.</summary>
    public void Open(int cls)
    {
        Visible = true;
        _choice = new LevelChoice { Class = cls };
        _plan = null;
        if (_model == null) Session.Request("chargen-data");
        Validate();
        Render();
    }

    /// <summary>The Recommended button and Learn, for the verify run.</summary>
    public void PressRecommend() => _f.Recommend.EmitSignal(BaseButton.SignalName.Pressed);
    public void PressLearn() => Apply();

    void Validate(bool auto = false) => Session.Request("spell-relearn-data", new { choice = _choice.ToJson(), auto });

    void Apply()
    {
        if (_plan?.ErrorsFor("spells", "class").ToList() is { Count: > 0 } errors) { _f.ShowErrors(errors); return; }
        Session.Request("spell-relearn-apply", new { choice = _choice.ToJson() });
    }

    void OnNotify(NotifyMessage m)
    {
        switch (m.Kind)
        {
            case "spell-relearn-offer":
            {
                using var doc = JsonDocument.Parse(m.Json);
                if (!Visible) Open(doc.RootElement.GetProperty("class").GetInt32());
                break;
            }
            case "chargen-data":
                if (_model != null) return;
                _model = ChargenModel.Parse(m.Json);
                _steps = new LevelSteps
                {
                    Model = _model, Content = Session.Content, Choice = () => _choice, Plan = () => _plan,
                    Changed = () => { Validate(); Render(); }, Describe = Describe,
                };
                if (Visible) Render();
                break;
            case "spell-relearn-plan" when Visible:
            {
                using var doc = JsonDocument.Parse(m.Json);
                _plan = LevelPlanView.Parse(doc.RootElement);
                if (_choice.Class < 0) _choice.Class = _plan.Class;
                if (_plan.Auto is { } auto && _pendingAuto)
                {
                    _choice.Spells = LevelChoice.FromJson(auto).Spells;
                    _pendingAuto = false;
                    Validate();
                }
                Render();
                break;
            }
            case "spell-relearn-result" when Visible:
            {
                using var doc = JsonDocument.Parse(m.Json);
                var r = doc.RootElement;
                if (!r.GetProperty("ok").GetBoolean())
                {
                    _f.ShowErrors(r.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("message").GetString() ?? ""));
                    break;
                }
                // Another class of the character may be owed spells as well.
                if (r.TryGetProperty("more", out var more) && more.ValueKind == JsonValueKind.True) Open(-1);
                else Close();
                break;
            }
            case "chargen-describe" when Visible:
            {
                using var doc = JsonDocument.Parse(m.Json);
                var r = doc.RootElement;
                var key = (r.GetProperty("kind").GetString() ?? "", r.GetProperty("id").GetInt32());
                _descCache[key] = (r.GetProperty("name").GetString() ?? "", r.GetProperty("text").GetString() ?? "");
                if (_describing == key) ShowDescription(key);
                break;
            }
        }
    }

    void Describe(string kind, int id)
    {
        _describing = (kind, id);
        if (_descCache.ContainsKey((kind, id))) ShowDescription((kind, id));
        else Session.Request("chargen-describe", new { kind, id });
    }

    void ShowDescription((string Kind, int Id) key)
    {
        var (name, text) = _descCache[key];
        string icon = key.Kind == "spell" ? _model?.Spells.GetValueOrDefault(key.Id)?.Icon ?? "" : "";
        _f.SetDescription(name, text, ChargenModel.Icon(Session.Content, icon));
    }

    void Render()
    {
        if (!IsInsideTree()) return;
        string cls = _model != null && _choice.Class >= 0 ? NwnText.Strip(_model.ClassName(_choice.Class)) : "";
        // Invocations, utterances, mysteries still to learn (a new character's first level): the system's own words.
        string kind = _plan?.Spells.FirstOrDefault(p => p.Kind.Length > 0)?.Kind ?? "";
        string heading = kind switch { "invocation" => "Learn invocations", "utterance" => "Learn utterances", "mystery" => "Learn mysteries", _ => "" };
        if (heading.Length > 0)
        {
            TitleLabel.Text = UiLanguage.T(heading);
            _f.Caption.Text = UiLanguage.T(heading).ToUpperInvariant();
            _f.SetSteps(new List<StepRail.Entry> { new(heading, false, true, true) }, 0,
                cls.Length > 0 ? UiLanguage.F("{0}  —  {1}", UiLanguage.T(heading), cls) : UiLanguage.T(heading),
                UiLanguage.T("Choose what your class may learn now. Hover one to read it; closing the window asks again the next time you play."));
        }
        else _f.SetSteps(new List<StepRail.Entry> { new("Spells", false, true, true) }, 0, cls.Length > 0 ? UiLanguage.F("Relearn spells  —  {0}", cls) : Title, Hint);
        var content = _f.Content;
        foreach (var c in content.GetChildren()) { content.RemoveChild(c); c.QueueFree(); }
        if (_model == null || _steps == null) content.AddChild(Ui.Text("Loading…", Ui.TextStyle.Secondary));
        else content.AddChild(_steps.Spells());
        _f.Recommend.Visible = true;
        _f.ShowErrors(Array.Empty<string>());
    }
}
