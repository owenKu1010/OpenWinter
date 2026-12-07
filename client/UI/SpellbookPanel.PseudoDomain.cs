using System.Text.Json;
using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// A spontaneous caster's domains (request 552; server: OpenWinter.Game.Requests.PseudoDomainPanel, OpenWinter.Game.Spells.ForkPseudoDomain): a card above the
/// level lists with the domain slots left at each spell level, each domain's spells by level (click one to cast it: it is chosen when cast, known or not,
/// and uses that level's domain slot), and a picker for the domains the player chooses for the class ("pseudodomain-choose" request).
/// </summary>
public partial class SpellbookPanel
{
    bool _pickingDomains;

    void RenderPseudoDomain(JsonElement cls, int classId)
    {
        if (!cls.TryGetProperty("pseudoDomain", out var pd) || pd.ValueKind != JsonValueKind.Object) return;
        var main = new Color("e0b050");
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", Styles.Box(new Color("221b0cf0"), 2, main with { A = 0.45f }, 1, 12, 8));
        var box = Ui.VBox(6);
        card.AddChild(box);
        _list.AddChild(card);
        box.AddChild(Ui.Text(UiLanguage.T("Domain spells"), Ui.TextStyle.Heading, main.Lightened(0.2f)));

        var levels = pd.GetProperty("levels").EnumerateArray().ToList();
        if (levels.Count > 0)
        {
            var slots = Flow();
            foreach (var l in levels)
            {
                int left = I(l, "left"), pool = I(l, "pool");
                slots.AddChild(Chip.Create(UiLanguage.F("Level {0}", I(l, "level")) + $"  {left}/{pool}", left > 0 ? main : Palette.TextMuted, solid: left > 0, fontSize: 11));
            }
            box.AddChild(Ui.Text(UiLanguage.T("Domain slots left today"), Ui.TextStyle.Caption, Palette.TextSecondary));
            box.AddChild(slots);
        }
        foreach (var d in pd.GetProperty("domains").EnumerateArray())
        {
            box.AddChild(Ui.Text(S(d, "name"), Ui.TextStyle.Caption, main.Lightened(0.3f)));
            var flow = Flow();
            foreach (var s in d.GetProperty("spells").EnumerateArray())
            {
                int spell = I(s, "spell"), level = I(s, "level");
                int left = levels.FirstOrDefault(x => I(x, "level") == level) is { ValueKind: JsonValueKind.Object } lv ? I(lv, "left") : 0;
                flow.AddChild(SpellTile(spell, classId, 0, left > 0, level.ToString(), castable: true, spontaneous: true, domain: true));
            }
            box.AddChild(flow);
        }

        int pick = I(pd, "pick");
        var options = pd.GetProperty("options").EnumerateArray().ToList();
        if (pick <= 0 || options.Count == 0) return;
        int chosen = options.Count(o => B(o, "chosen"));
        box.AddChild(Ui.Button(UiLanguage.F("Choose your domains ({0}/{1})", chosen, pick), () => { _pickingDomains = !_pickingDomains; Render(); }, "GhostButton"));
        if (!_pickingDomains) return;
        var grid = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 12);
        foreach (var o in options)
        {
            int row = I(o, "row"); bool on = B(o, "chosen");
            var check = new CheckBox { Text = S(o, "name"), ButtonPressed = on, FocusMode = Control.FocusModeEnum.None, Disabled = !on && chosen >= pick };
            check.Toggled += value =>
            {
                var rows = options.Where(x => I(x, "row") != row && B(x, "chosen")).Select(x => I(x, "row")).ToList();
                if (value) rows.Add(row);
                Session.Request("pseudodomain-choose", new { @class = classId, domains = rows });
                Session.Request("spellbook");
            };
            grid.AddChild(check);
        }
        box.AddChild(grid);
    }
}
