using System.Text.Json;
using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI.CharGen;

/// <summary>
/// The "Template" step of the wizard (a fork addition, PnP rules only): inherited creature templates
/// (half-dragon, half-fiend, natural lycanthrope...) the engine offers for the chosen race.
/// The list comes from "chargen-templates"; the step is hidden when the engine offers none.
/// </summary>
public partial class CharGenWindow
{
    sealed record TemplateOption(string Label, string Name, string Description, int LevelAdjustment, bool Ok, string Why);

    List<TemplateOption> _templates = new();
    bool _templatesOn;
    /// <summary>The race the list was asked for (-1: not asked).</summary>
    int _templatesFor = -1;

    public string TemplateSummary => $"on={_templatesOn} count={_templates.Count} ok={_templates.Count(t => t.Ok)} [{string.Join(',', _templates.Select(t => t.Label + (t.Ok ? "" : "!")))}]";

    bool TemplateStepShown => _templatesOn && _templates.Count > 0;

    /// <summary>Asks the engine which templates the character may take (call when the race changes).</summary>
    void RequestTemplates()
    {
        if (_model == null || _n.Race < 0) return;
        _templatesFor = _n.Race;
        Session.Request("chargen-templates", new { character = _n.ToJson() });
    }

    /// <summary>Feeds a ready-made reply (screenshot checks of the step without a module that has templates).</summary>
    public void PreviewTemplates(string json) => TakeTemplates(json);

    /// <summary>Picks a template by its label (for scripted checks).</summary>
    public void PickTemplate(string label)
    {
        if (_templates.FirstOrDefault(t => t.Label == label && t.Ok) is { } t) { _n.Template = t.Label; ShowTemplate(t); Render(); }
    }

    void TakeTemplates(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        _templatesOn = root.TryGetProperty("on", out var on) && on.GetBoolean();
        _templates = new();
        if (root.TryGetProperty("templates", out var list))
            foreach (var t in list.EnumerateArray())
                _templates.Add(new TemplateOption(
                    t.GetProperty("label").GetString() ?? "", t.GetProperty("name").GetString() ?? "", t.GetProperty("desc").GetString() ?? "",
                    t.TryGetProperty("la", out var la) ? la.GetInt32() : 0,
                    !t.TryGetProperty("ok", out var ok) || ok.GetBoolean(),
                    t.TryGetProperty("why", out var why) ? why.GetString() ?? "" : ""));
        // A pick that the new race can't take is dropped.
        if (_n.Template.Length > 0 && !_templates.Any(t => t.Label == _n.Template && t.Ok)) _n.Template = "";
        if (_step == Step.Template && !TemplateStepShown) { Go(+1); return; }
        if (_step == Step.Template) Render(); else RenderChrome();
    }

    void RenderTemplate()
    {
        var (scroll, grid) = WizardFrame.CardGrid(1);
        _f.Content.AddChild(scroll);

        // "None" is a card like the others: the step is optional and a built character has no template by default.
        var none = SelectCard.Create(UiLanguage.T("No template"), UiLanguage.T("A plain member of your race."));
        none.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        none.CustomMinimumSize = new Vector2(0, 76);
        none.Selected = _n.Template.Length == 0;
        none.Pressed += () => { _n.Template = ""; ShowTemplate(null); Render(); };
        none.DoubleClicked += () => { _n.Template = ""; Go(+1); };
        grid.AddChild(none);

        foreach (var t in _templates)
        {
            var summary = t.Description.Split('\n')[0];
            var card = SelectCard.Create(t.Name, summary, PackIcons.Template(TemplateIconCode(t.Label), 80), 40);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            card.CustomMinimumSize = new Vector2(0, 92);
            if (card.SubtitleLabel != null) { card.SubtitleLabel.MaxLinesVisible = 2; card.SubtitleLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; }
            // The level adjustment is the price of the template: it is the one tag that stands out.
            card.Trailing.AddChild(Chip.Create(t.LevelAdjustment > 0 ? $"LA +{t.LevelAdjustment}" : UiLanguage.T("LA 0"),
                t.LevelAdjustment > 0 ? Palette.AccentBright : Palette.TextSecondary, solid: t.LevelAdjustment > 0));
            if (!t.Ok)
            {
                card.Disabled = true;
                card.Body.AddChild(Ui.Text(UiLanguage.T(t.Why == "race" ? "Your race cannot take this template." : "Not available."), Ui.TextStyle.Caption, Palette.Danger));
            }
            card.Selected = t.Ok && t.Label == _n.Template;
            var option = t;
            card.Pressed += () => { ShowTemplate(option); if (option.Ok) { _n.Template = option.Label; Render(); } };
            card.DoubleClicked += () => { if (option.Ok) { _n.Template = option.Label; Go(+1); } };
            grid.AddChild(card);
        }
        ShowTemplate(_templates.FirstOrDefault(t => t.Label == _n.Template));
    }

    /// <summary>The icon code (PackIcons.Template) of a template row label: its family, not the row (all half-dragons share one).</summary>
    static string TemplateIconCode(string label)
    {
        var l = label.ToLowerInvariant();
        foreach (var family in new[] { "halfcelestial", "halffiend", "halfdragon", "celestial", "fiendish", "lycan", "vampire" })
            if (l.StartsWith(family)) return family;
        return l;
    }

    void ShowTemplate(TemplateOption? t)
    {
        if (t == null)
        {
            SetDescription(UiLanguage.T("Template"), UiLanguage.T("A template changes what a creature is: abilities, armour, resistances, new feats. Most cost level adjustment (LA), which counts against your experience. Pick one only if your race and your game master allow it."));
            return;
        }
        var la = t.LevelAdjustment > 0 ? UiLanguage.F("Level adjustment +{0}: experience you gain later is counted at your effective character level.", t.LevelAdjustment) : UiLanguage.T("Level adjustment: none");
        SetDescription(t.Name, t.Description + "\n\n" + la);
    }
}
