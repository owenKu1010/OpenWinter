using System.Text.Json;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The 3.5 character record's other numbers (C, user 12-07 "第一組 第二組都做"): every total explained line by line by request 744's
/// stat-breakdown (the same functions the rules resolve with), initiative, touch and flat-footed AC, grapple, power resistance, the
/// 3.5 light / medium / heavy loads (load-actions), and on the Details page the effects and conditions on the character, languages,
/// spellcasting, daily uses and the level record. Fields of request 772 that the engine does not send yet are simply not shown.
/// </summary>
public partial class CharacterPanel
{
    /// <summary>The breakdowns asked for with each new sheet: totals the sheet shows, and the ones only the breakdown gives.</summary>
    static readonly string[] BreakdownStats =
        ["ac", "touch", "flatfooted", "attack", "attack-off", "fort", "reflex", "will", "sr", "initiative", "grapple",
         "ability:0", "ability:1", "ability:2", "ability:3", "ability:4", "ability:5"];

    readonly Dictionary<string, JsonDocument> _breakdown = new();
    JsonDocument? _load;
    /// <summary>The character's current spells (active-effects, as the HUD's status icons have them).</summary>
    JsonDocument? _effects;
    uint _numbersFor;
    bool _refillQueued;

    /// <summary>Asks for the breakdowns, the loads and the effects once per new sheet.</summary>
    void AskNumbers()
    {
        uint who = Session.ControlledId;
        if (who != _numbersFor)
        {
            foreach (var b in _breakdown.Values) b.Dispose();
            _breakdown.Clear();
            _load?.Dispose(); _load = null;
            _numbersFor = who;
        }
        foreach (var stat in BreakdownStats) Session.Request("stat-breakdown", new { subject = who, stat });
        Session.Request("load-actions", new { subject = who });
        Session.Request("active-effects");
    }

    /// <summary>The answers to <see cref="AskNumbers"/>; true when the notify was one of them.</summary>
    bool TakeNumbers(NotifyMessage m)
    {
        switch (m.Kind)
        {
            case "stat-breakdown":
            {
                var doc = JsonDocument.Parse(m.Json);
                if (I(doc.RootElement, "subject") != _numbersFor || S(doc.RootElement, "stat") is not { Length: > 0 } stat) { doc.Dispose(); return true; }
                if (_breakdown.TryGetValue(stat, out var old))
                {
                    if (old.RootElement.GetRawText() == m.Json) { doc.Dispose(); return true; }
                    old.Dispose();
                }
                _breakdown[stat] = doc;
                QueueRefill();
                return true;
            }
            case "load-actions":
                if (m.Subject != 0 && m.Subject != _numbersFor) return true;
                if (_load?.RootElement.GetRawText() == m.Json) return true;
                _load?.Dispose();
                _load = JsonDocument.Parse(m.Json);
                QueueRefill();
                return true;
            case "active-effects":
                if (_effects?.RootElement.GetRawText() == m.Json) return false;
                _effects?.Dispose();
                _effects = JsonDocument.Parse(m.Json);
                if (_tab == 2) QueueRefill();
                return false;   // the HUD reads it too
        }
        return false;
    }

    /// <summary>Redraws once after a burst of answers (seventeen breakdowns come back together).</summary>
    void QueueRefill()
    {
        if (_refillQueued || !IsInsideTree()) return;
        _refillQueued = true;
        GetTree().CreateTimer(0.15).Timeout += () =>
        {
            _refillQueued = false;
            if (IsInstanceValid(this) && Visible && _last != null) Fill(_last.RootElement);
        };
    }

    /// <summary>The total of a breakdown that has come back, or null.</summary>
    int? Total(string stat) => _breakdown.TryGetValue(stat, out var b) && b.RootElement.TryGetProperty("total", out var t) && t.TryGetInt32(out int v) ? v : null;

    /// <summary>A breakdown's lines for a tooltip: what each adds, its 3.5 type, beaten ones dimmed, timed ones with their time left.</summary>
    List<(string, string, Color?)>? BreakdownRows(string stat)
    {
        if (!_breakdown.TryGetValue(stat, out var b) || !b.RootElement.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array) return null;
        var rows = new List<(string, string, Color?)>();
        foreach (var raw in parts.EnumerateArray())
        {
            // J3 sends the parts with the record's own names (Source, Value...); FORK_API 686 writes them lower-case: take either
            var p = Lower(raw);
            string source = UiLanguage.T(S(p, "source"));
            int spell = I(p, "spell", -1);
            if (spell >= 0 && SpellName(spell) is { Length: > 0 } sn) source = sn;
            string type = S(p, "type");
            string typeName = type.Length > 0 && type is not ("ability" or "penalty") ? UiLanguage.T(BonusTypeName(type)) : "";
            string label = typeName.Length > 0 && typeName != source ? $"{source} · {typeName}" : source;   // not "敏捷 · 敏捷"
            double seconds = p.TryGetProperty("seconds", out var s) && s.TryGetDouble(out double sv) ? sv : -1;
            if (seconds > 0) label += "  " + TimeLeft(seconds);
            bool beaten = B(p, "overridden");
            int value = I(p, "value"), counted = I(p, "counted", value);
            rows.Add((label, beaten ? UiLanguage.F("{0} (beaten)", Signed(value)) : Signed(counted),
                beaten ? Palette.TextMuted : counted < 0 ? Palette.Danger : null));
        }
        if (B(b.RootElement, "pnp")) rows.Add((UiLanguage.T("Table-top rules"), "", Palette.TextMuted));
        return rows;
    }

    /// <summary>An object with its property names lower-cased at the first letter ("Source" → "source").</summary>
    static JsonElement Lower(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.EnumerateObject().Any(x => x.Name.Length > 0 && char.IsUpper(x.Name[0]))) return e;
        var o = new System.Text.Json.Nodes.JsonObject();
        foreach (var x in e.EnumerateObject())
            o[char.ToLowerInvariant(x.Name[0]) + x.Name[1..]] = System.Text.Json.Nodes.JsonNode.Parse(x.Value.GetRawText());
        return JsonDocument.Parse(o.ToJsonString()).RootElement;
    }

    static string BonusTypeName(string type) => type switch
    {
        "enhancement" => "Enhancement bonus", "deflection" => "Deflection bonus", "natural" => "Natural armor bonus", "dodge" => "Dodge bonus",
        "armor" => "Armor bonus", "shield" => "Shield bonus", "dex" => "Dexterity", "size" => "Size", "morale" => "Morale bonus",
        "luck" => "Luck bonus", "sacred" => "Sacred bonus", "profane" => "Profane bonus", "insight" => "Insight bonus",
        "competence" => "Competence bonus", "resistance" => "Resistance bonus", "circumstance" => "Circumstance bonus",
        "racial" => "Racial bonus", "inherent" => "Inherent bonus", "alchemical" => "Alchemical bonus", "untyped" => "Untyped",
        _ => type,
    };

    static string TimeLeft(double seconds) => seconds < 0 ? UiLanguage.T("until removed")
        : seconds >= 3600 ? UiLanguage.F("{0:0.#} h left", seconds / 3600)
        : seconds >= 60 ? UiLanguage.F("{0:0} min left", seconds / 60)
        : UiLanguage.F("{0:0} s left", seconds);

    string SpellName(int spell)
    {
        if (Session.Content is not { } content) return "";
        int strref = content.Resources.TwoDA("spells").GetInt(spell, "Name", -1);
        return strref >= 0 ? NwnText.Strip(content.Resources.TlkString(unchecked((uint)strref))) : "";
    }

    /// <summary>A tooltip from the breakdown when it has come back, otherwise the given rows.</summary>
    Func<Control> NumberTip(string title, string value, string explain, string stat, IEnumerable<(string, string, Color?)>? fallback = null) =>
        () => Tip.Card(title, value, explain, rows: (IEnumerable<(string, string, Color?)>?)BreakdownRows(stat) ?? fallback);

    // ------------------------------------------------------------------ combat rows

    /// <summary>Initiative, touch and flat-footed AC, grapple and power resistance under the base attack.</summary>
    void AddMoreCombat(Control list, JsonElement d)
    {
        void Row(string icon, string label, string stat, int? value, string explain)
        {
            if (value is not { } v) return;
            var row = StatRow(icon, UiLanguage.T(label), stat is "touch" or "flatfooted" ? v.ToString() : Signed(v), UiLanguage.T(explain), UiLanguage.T(label));
            row.Tooltip = NumberTip(UiLanguage.T(label), stat is "touch" or "flatfooted" ? v.ToString() : Signed(v), UiLanguage.T(explain), stat);
            list.AddChild(row);
        }
        Row("boots", "Initiative", "initiative", Total("initiative"), "Who acts first in a fight: d20 + this, highest first.");
        Row("shield", "Touch AC", "touch", Total("touch"), "Against touch attacks and rays: armour, shield and natural armour do not count.");
        Row("shield", "Flat-footed AC", "flatfooted", Total("flatfooted"), "Before you have acted in a fight, or when you cannot react: no Dexterity bonus and no dodge bonus.");
        Row("combat", "Grapple", "grapple", Total("grapple") ?? (d.TryGetProperty("grapple", out var g) && g.TryGetInt32(out int gv) ? gv : null),
            "Grapple checks: base attack + Strength + the size's grapple modifier.");
    }

    void AddPowerResistance(Control list, JsonElement d)
    {
        int pr = I(d, "powerResistance");
        if (pr <= 0) return;
        list.AddChild(StatRow("magic", UiLanguage.T("Power resistance"), pr.ToString(),
            UiLanguage.T("A hostile psionic power must roll d20 + manifester level to reach this number before it can affect you."), UiLanguage.T("Power resistance")));
    }

    /// <summary>The 3.5 loads (Table 9-1) from load-actions: the bar marks light and medium, the row names the load you are in.</summary>
    Control? Load35()
    {
        if (_load == null) return null;
        var l = _load.RootElement;
        int carried = I(l, "carried"), light = I(l, "light"), medium = I(l, "medium"), heavy = I(l, "heavy");
        if (heavy <= 0) return null;
        var (tier, color, effect) = carried <= light ? ("Light load", (Color?)null, "No penalty.")
            : carried <= medium ? ("Medium load", Palette.Warning, "Maximum Dexterity bonus +3, check penalty -3, speed 20 ft (from 30), run ×4.")
            : carried <= heavy ? ("Heavy load", Palette.Warning, "Maximum Dexterity bonus +1, check penalty -6, speed 20 ft (from 30), run ×3.")
            : ("Overloaded", Palette.Danger, "More than your heavy load: you can barely move.");
        var box = Ui.VBox(4);
        box.MouseFilter = MouseFilterEnum.Ignore;
        var row = Ui.HBox(8);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(Icons.Rect("inventory", 16, Palette.TextMuted));
        var name = Ui.Text(tier, Ui.TextStyle.Small, color);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(name);
        row.AddChild(Ui.Text($"{carried / 10.0:0.#} / {heavy / 10.0:0} lb", Ui.TextStyle.Strong, color, 14));
        box.AddChild(row);
        var bar = new LoadBar { Carried = carried, Light = light, Medium = medium, Heavy = heavy, CustomMinimumSize = new Vector2(0, 7), MouseFilter = MouseFilterEnum.Ignore };
        box.AddChild(bar);
        var tip = new TipPanel { MouseFilter = MouseFilterEnum.Stop };
        var normal = Styles.Box(Colors.Transparent, Palette.RadiusSmall, null, 0, 6, 5);
        tip.AddThemeStyleboxOverride("panel", normal);
        Hover(tip, normal, Styles.Box(new Color(1, 1, 1, 0.05f), Palette.RadiusSmall, null, 0, 6, 5));
        tip.AddChild(box);
        tip.Tooltip = () => Tip.Card(tier, UiLanguage.F("{0:0.#} lb carried", carried / 10.0), UiLanguage.T(effect), rows: new (string, string, Color?)[]
        {
            ("Light load up to", $"{light / 10.0:0} lb", null), ("Medium load up to", $"{medium / 10.0:0} lb", null), ("Heavy load up to", $"{heavy / 10.0:0} lb", null),
        });
        return tip;
    }

    /// <summary>The carried weight on a bar split into the three loads.</summary>
    partial class LoadBar : Control
    {
        public int Carried, Light, Medium, Heavy;

        public override void _Draw()
        {
            if (Heavy <= 0) return;
            var r = new Rect2(Vector2.Zero, Size);
            DrawRect(r, new Color(0, 0, 0, 0.35f));
            float X(int v) => Math.Clamp(v / (float)Heavy, 0, 1) * Size.X;
            var fill = Carried <= Light ? Palette.Accent : Carried <= Heavy ? Palette.Warning : Palette.Danger;
            DrawRect(new Rect2(0, 0, X(Carried), Size.Y), fill);
            foreach (int mark in new[] { Light, Medium })
                DrawLine(new Vector2(X(mark), 0), new Vector2(X(mark), Size.Y), Palette.TextMuted, 1);
        }
    }

    // ------------------------------------------------------------------ details page

    /// <summary>A titled list on the Details page: one line per entry, a note at the right.</summary>
    static void DetailList(Control box, string title, IEnumerable<(string Text, string Note, Color? Color, string Tip)> lines)
    {
        var list = lines.ToList();
        if (list.Count == 0) return;
        box.AddChild(Ui.Section(title));
        foreach (var (text, note, color, tip) in list)
        {
            // a long note (a level's feats, the slots of each spell level) goes under the line instead of squeezing it
            bool under = note.Length > 22;
            Container row = under ? Ui.VBox(0) : Ui.HBox(8);
            var t = Ui.Text(text, Ui.TextStyle.Body, color, 14);
            t.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            t.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(t);
            if (note.Length > 0)
            {
                var n = Ui.Text(note, Ui.TextStyle.Small, Palette.TextMuted, 13);
                if (under) { n.AutowrapMode = TextServer.AutowrapMode.WordSmart; n.SizeFlagsHorizontal = SizeFlags.ExpandFill; }
                row.AddChild(n);
            }
            if (tip.Length > 0) row.TooltipText = tip;
            box.AddChild(row);
        }
    }

    /// <summary>Effects and conditions, languages, spellcasting, daily uses and the level record, each where the engine sends it.</summary>
    void AddRecord(Control box, JsonElement d)
    {
        // Conditions that are not spells (request 772-4), then the spells on the character (active-effects).
        var effects = new List<(string, string, Color?, string)>();
        if (d.TryGetProperty("conditions", out var conds) && conds.ValueKind == JsonValueKind.Array)
            foreach (var c in conds.EnumerateArray())
            {
                string name = S(c, "name") is { Length: > 0 } n ? UiLanguage.T(n) : UiLanguage.T(S(c, "key"));
                int value = I(c, "value");
                if (value != 0) name += $" {value}";
                double sec = c.TryGetProperty("seconds", out var s) && s.TryGetDouble(out double sv) ? sv : -1;
                string from = S(c, "source") is { Length: > 0 } src ? UiLanguage.T(src) : I(c, "spell", -1) is >= 0 and var sp ? SpellName(sp) : "";
                effects.Add((name, TimeLeft(sec), Palette.Warning, from));
            }
        if (_effects != null && _effects.RootElement.TryGetProperty("effects", out var effs) && effs.ValueKind == JsonValueKind.Array)
            foreach (var group in effs.EnumerateArray().GroupBy(e => I(e, "spell", -1)))
            {
                int spell = group.Key;
                string name = spell >= 0 ? SpellName(spell) : "";
                if (name.Length == 0) continue;
                double left = group.Max(e => e.TryGetProperty("remaining", out var r) && r.TryGetDouble(out double rv) ? rv : -1);
                if (group.Any(e => e.TryGetProperty("remaining", out var r) && r.TryGetDouble(out double rv) && rv < 0)) left = -1;
                effects.Add((name, TimeLeft(left), Palette.Success, group.Any(e => B(e, "self")) ? UiLanguage.T("Cast by you") : ""));
            }
        DetailList(box, "Effects and conditions", effects);

        // Languages (772-3).
        if (d.TryGetProperty("languages", out var langs) && langs.ValueKind == JsonValueKind.Array)
        {
            var lines = langs.EnumerateArray().Select(l => (UiLanguage.T(S(l, "name")),
                UiLanguage.T(S(l, "source") switch { "race" => "Race", "class" => "Class", "feat" => "Feat", "bonus" => "Bonus language", _ => "Learned" })
                    + (l.TryGetProperty("literate", out var lit) && lit.ValueKind == JsonValueKind.False ? " · " + UiLanguage.T("cannot read") : ""),
                (Color?)null, "")).ToList();
            int picks = I(d, "languagePicks");
            if (picks > 0) lines.Add((UiLanguage.F("{0} more languages to learn", picks), "", Palette.AccentBright, ""));
            DetailList(box, "Languages", lines);
            if (picks > 0)   // J6 772-3: opens the learn-languages window
            {
                var learn = Ui.Button("Learn languages", () => Session.Request("learn-languages", new { }));
                learn.Name = "LearnLanguages";
                learn.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                box.AddChild(learn);
            }
        }

        // Spellcasting (772-5).
        if (d.TryGetProperty("casting", out var casting) && casting.ValueKind == JsonValueKind.Array)
            foreach (var c in casting.EnumerateArray())
            {
                var lines = new List<(string, string, Color?, string)>
                {
                    (UiLanguage.F("Caster level {0}", I(c, "casterLevel")), UiLanguage.F("Save DC {0} + spell level", I(c, "dcBase")), null,
                        UiLanguage.F("Spell DCs use {0}.", UiLanguage.T(I(c, "ability") is >= 0 and < 6 and var ab ? AbilityFull[ab] : ""))),
                };
                if (c.TryGetProperty("slots", out var slots) && slots.ValueKind == JsonValueKind.Array)
                {
                    var per = slots.EnumerateArray().Where(s => I(s, "max") > 0).Select(s => $"{I(s, "level")}: {I(s, "left")}/{I(s, "max")}").ToList();
                    if (per.Count > 0) lines.Add((UiLanguage.T(B(c, "spontaneous") ? "Spells per day (spontaneous)" : "Spells prepared per day"), string.Join("   ", per), null, ""));
                }
                if (c.TryGetProperty("domains", out var doms) && doms.ValueKind == JsonValueKind.Array && doms.GetArrayLength() > 0)
                    lines.Add((UiLanguage.T("Domains"), string.Join("、", doms.EnumerateArray().Select(x => UiLanguage.T(S(x, "name")))), null, ""));
                if (S(c, "school") is { Length: > 0 } school)
                {
                    string prohibited = c.TryGetProperty("prohibited", out var pr) && pr.ValueKind == JsonValueKind.Array
                        ? string.Join("、", pr.EnumerateArray().Select(x => UiLanguage.T(x.GetString() ?? ""))) : "";
                    lines.Add((UiLanguage.F("Specialist: {0}", UiLanguage.T(school)), prohibited.Length > 0 ? UiLanguage.F("Prohibited: {0}", prohibited) : "", null, ""));
                }
                if (c.TryGetProperty("powerPoints", out var pp) && pp.ValueKind == JsonValueKind.Object)
                    lines.Add((UiLanguage.F("Manifester level {0}", I(c, "manifesterLevel")), UiLanguage.F("Power points {0}/{1}", I(pp, "left"), I(pp, "max")), null, ""));
                DetailList(box, UiLanguage.F("Spellcasting: {0}", S(c, "name")), lines);
            }

        // Daily uses (772-7).
        if (d.TryGetProperty("resources", out var res) && res.ValueKind == JsonValueKind.Array)
            DetailList(box, "Daily uses", res.EnumerateArray().Select(r => (UiLanguage.T(S(r, "name")),
                UiLanguage.F(S(r, "per") switch { "encounter" => "{0}/{1} per encounter", "rest" => "{0}/{1} per rest", "week" => "{0}/{1} per week", _ => "{0}/{1} per day" }, I(r, "left"), I(r, "max")),
                I(r, "left") == 0 ? Palette.TextMuted : (Color?)null, S(r, "class") is { Length: > 0 } cl ? UiLanguage.T(cl) : "")));

        // The level record (772-6).
        var record = new List<(string, string, Color?, string)>();
        if (I(d, "levelAdjustment") > 0) record.Add((UiLanguage.F("Level adjustment +{0}", I(d, "levelAdjustment")), UiLanguage.F("Effective character level {0}", I(d, "ecl")), null, ""));
        if (I(d, "xpPenalty") > 0) record.Add((UiLanguage.T("Multiclass experience penalty"), $"-{I(d, "xpPenalty")}%", Palette.Danger,
            UiLanguage.T("Your classes are more than one level apart (the favored class does not count): you earn less experience.")));
        if (d.TryGetProperty("favoredClass", out var fav) && fav.TryGetInt32(out int favored))
        {
            string favName = favored < 0 ? UiLanguage.T("Highest-level class") : d.GetProperty("classes").EnumerateArray().FirstOrDefault(c => I(c, "id") == favored) is { ValueKind: JsonValueKind.Object } fc ? S(fc, "name") : favored.ToString();
            record.Add((UiLanguage.T("Favored class"), favName, null, ""));
        }
        if (d.TryGetProperty("levels", out var levels) && levels.ValueKind == JsonValueKind.Array)
            foreach (var l in levels.EnumerateArray())
            {
                var bits = new List<string> { UiLanguage.F("+{0} HP", I(l, "hp")), UiLanguage.F("{0} skill points", I(l, "skillPoints")) };
                if (I(l, "ability", -1) is >= 0 and < 6 and var up) bits.Add(UiLanguage.F("{0} +1", UiLanguage.T(AbilityFull[up])));
                string feats = l.TryGetProperty("feats", out var fs) && fs.ValueKind == JsonValueKind.Array
                    ? string.Join("、", fs.EnumerateArray().Select(f => f.ValueKind == JsonValueKind.String ? UiLanguage.T(f.GetString() ?? "") : S(f, "name"))) : "";
                if (feats.Length > 0) bits.Add(feats);
                record.Add((UiLanguage.F("Level {0}: {1}", I(l, "level"), S(l, "className") is { Length: > 0 } cn ? cn : S(l, "class")), string.Join(" · ", bits), null, ""));
            }
        DetailList(box, "Level record", record);
    }
}

public partial class CharacterPanel
{
    Control? _verifyTip;

    /// <summary>Verify runs: shows a breakdown's tooltip card beside the sheet (a real tooltip needs the pointer to rest), or hides it with null.</summary>
    public void VerifyShowTip(string? stat, string title = "")
    {
        _verifyTip?.QueueFree();
        _verifyTip = null;
        if (stat == null) return;
        var panel = new PanelContainer { TopLevel = true, Position = GlobalPosition + new Vector2(Size.X - 380, 240), ZIndex = 100 };
        panel.AddThemeStyleboxOverride("panel", GetThemeStylebox("panel", "TooltipPanel"));
        panel.AddChild(Tip.Card(title.Length > 0 ? title : stat, Total(stat)?.ToString() ?? "?", null, rows: BreakdownRows(stat)));
        AddChild(panel);
        panel.Size = new Vector2(360, 0);
        _verifyTip = panel;
    }
}
