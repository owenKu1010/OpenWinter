using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// PRC8's own psionics in the book, in place of PRC8's psionic window: above the powers, psionic focus, the
/// augmentation quick sets and profiles with their editor, the metapsionic switches, Wild Surge and Overchannel.
/// A power is manifested with PRC8's feat; everything else goes to the server's "prc-psi" or uses the feat.
/// </summary>
public partial class SpellbookPanel
{
    /// <summary>The feat (and radial choice) manifesting each PRC8 power shown, by class and spell.</summary>
    readonly Dictionary<(int Class, int Spell), (int Feat, int Sub)> _powers = new();
    bool _psiEditor, _psiEditQuick, _psiLearn;
    int _psiEditIndex, _wantClass = -1;

    const int PsiProfiles = 49, PsiQuickSets = 7, PsiOptions = 5, PsiOptionMax = 63;

    static bool Prc(JsonElement cls, out JsonElement psi) =>
        cls.TryGetProperty("prcPsi", out psi) && psi.ValueKind == JsonValueKind.Object;

    static bool Psionic(JsonElement cls) =>
        Prc(cls, out _) || cls.TryGetProperty("psionic", out var p) && p.ValueKind == JsonValueKind.Object;

    void ReadPowers(JsonElement book)
    {
        _powers.Clear();
        foreach (var cls in book.GetProperty("classes").EnumerateArray())
        {
            // PRC8 powers, and invocations, utterances and mysteries: cast by PRC8's feat
            foreach (var level in cls.GetProperty("levels").EnumerateArray())
                foreach (var s in level.GetProperty("spells").EnumerateArray())
                    if (I(s, "psiFeat") > 0) _powers[(I(cls, "class"), I(s, "spell"))] = (I(s, "psiFeat"), I(s, "psiSub"));
        }
    }

    /// <summary>Opened for the psionic settings: the classic interface lets this window stay instead of its own book.</summary>
    public bool ForSettings { get; private set; }

    /// <summary>Opens the book on a class's page (the classic book's way to the psionic settings).</summary>
    public void ShowClass(int classId)
    {
        _wantClass = classId;
        _buffPage = _prepare = false;
        if (!Visible)
        {
            ForSettings = true;
            Toggle();
            ForSettings = false;
        }
        SelectWanted();
        Render();
    }

    /// <summary>
    /// Opens the book on its first PRC8 psionic class (in place of PRC8's psionic window, which the client does not draw);
    /// a book with none opens as it is.
    /// </summary>
    public void ShowPsionics() => ShowClass(AnyPsionic);

    const int AnyPsionic = -2;

    void SelectWanted()
    {
        if (_wantClass == -1 || _doc == null) return;
        var classes = _doc.RootElement.GetProperty("classes").EnumerateArray().ToList();
        int index = _wantClass == AnyPsionic ? classes.FindIndex(c => Prc(c, out _)) : classes.Select(c => I(c, "class")).ToList().IndexOf(_wantClass);
        if (index < 0 || index >= _classTabs.Count) return;
        _classIndex = index;
        _levelFilter = -1;
        _classTabs.Select(index, notify: false);
        _wantClass = -1;
    }

    Control PowerTile(int classId, int spell)
    {
        var (feat, sub) = _powers[(classId, spell)];
        var tile = SpellTile(spell, classId, 0, ready: true, badge: "", castable: true,
            onClick: () => { if (!_buffPage) Casting.CastByFeat(feat, sub, spell); });
        if (!_buffPage)
            ((SpellTileControl)tile).Drag = new Godot.Collections.Dictionary { ["kind"] = "feat", ["feat"] = feat, ["id"] = feat, ["sub"] = sub };
        return tile;
    }

    void PrcHeader(JsonElement cls, JsonElement psi)
    {
        string level = UiLanguage.F("Manifester level {0}", I(cls, "casterLevel"));
        _classInfo.AddChild(Chip.Create(level, Palette.Magic, tooltip: LevelBreakdown(cls, level)));
        if (S(cls, "ability") is { Length: > 0 }) _classInfo.AddChild(AbilityChip(cls, psionic: true));
        _classInfo.AddChild(Chip.Create(UiLanguage.F("Power points {0}/{1}", I(psi, "points"), I(psi, "maxPoints")), Palette.Magic));
    }

    static bool B(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    static int[] PsiValues(JsonElement psi, bool quick, int index)
    {
        int packed = psi.GetProperty(quick ? "quick" : "profiles")[index - 1].GetInt32();
        return Enumerable.Range(0, PsiOptions).Select(i => packed >>> 6 * i & PsiOptionMax).ToArray();
    }

    static HFlowContainer Flow()
    {
        var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 4);
        return flow;
    }

    /// <summary>A labelled row of the psionic controls.</summary>
    static HFlowContainer PsiRow(VBoxContainer into, string label)
    {
        var flow = Flow();
        var text = Ui.Text(UiLanguage.T(label), Ui.TextStyle.Caption, Palette.TextSecondary);
        text.CustomMinimumSize = new Vector2(76, 0);
        flow.AddChild(text);
        into.AddChild(flow);
        return flow;
    }

    Button Switch(HFlowContainer row, string text, bool on, Action pressed, string tooltip = "", Texture2D? icon = null, bool enabled = true)
    {
        var button = ArmButton(text, on, icon, tooltip);
        button.Disabled = !enabled;
        // The server's answer redraws the book; until then the button keeps showing what is in force.
        button.Pressed += () => { button.SetPressedNoSignal(on); pressed(); };
        row.AddChild(button);
        return button;
    }

    Button Small(HFlowContainer row, string text, Action pressed, bool enabled = true, string tooltip = "")
    {
        var button = Ui.Button(text, pressed, "GhostButton");
        button.Disabled = !enabled;
        button.TooltipText = tooltip;
        button.AddThemeFontSizeOverride("font_size", Palette.FontSmall);
        row.AddChild(button);
        return button;
    }

    void Psi(object request) => Session.Request("prc-psi", request);

    void UseOnSelf(int feat) => Session.Request("use-feat", new { feat, target = (long)Session.ControlledId });

    void RenderPsiControls(JsonElement psi)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", Styles.Box(new Color(0, 0, 0, 0.25f), Palette.RadiusSmall, Palette.Line, 1, 10, 8));
        var box = Ui.VBox(6);
        card.AddChild(box);
        _list.AddChild(card);

        // Psionic focus.
        bool focused = B(psi, "focused");
        var focus = PsiRow(box, "Psionic focus");
        focus.AddChild(Chip.Create(UiLanguage.T(focused ? "Focused" : "Not focused"), focused ? Palette.Magic : Palette.TextMuted));
        if (B(psi, "canFocus") && I(psi, "maxPoints") > 0)
        {
            int points = I(psi, "points"), feat = I(psi, "focusFeat"), sub = I(psi, "focusSub");
            Small(focus, UiLanguage.T("Gain focus"), () =>
            {
                if (points <= 0) { _hint.Text = UiLanguage.T("You have no Power Points and cannot gain Psionic Focus."); return; }
                Session.Request("use-feat", new { feat, sub, target = (long)Session.ControlledId });
            }, enabled: !focused, tooltip: focused ? UiLanguage.T("You are already Psionically Focused.") : "");
        }

        // Which augmentation goes on the next powers.
        int current = I(psi, "current");
        bool inPp = B(psi, "valueIsPp");
        var quick = PsiRow(box, "Augmentation");
        Switch(quick, UiLanguage.T("Off"), current == 0, () => Psi(new { action = "use", selection = 0 }));
        for (int i = 1; i <= PsiQuickSets; i++)
        {
            int index = i;
            Switch(quick, $"Q{i}", current == -i, () => Psi(new { action = "use", selection = -index }),
                UiLanguage.F("Quick {0}: {1}", i, string.Join("/", PsiValues(psi, true, i))));
        }
        string summary = current == 0 ? UiLanguage.T("Current augmentation: Off")
            : current > 0 && current <= PsiProfiles ? UiLanguage.F("Current augmentation: Profile {0} [{1}]", current, string.Join("/", PsiValues(psi, false, current)))
            : current < 0 && current >= -PsiQuickSets ? UiLanguage.F("Current augmentation: Quick {0} [{1}]", -current, string.Join("/", PsiValues(psi, true, -current)))
            : UiLanguage.T("Current augmentation: Off");
        var line = Flow();
        line.AddChild(Ui.Text(summary, Ui.TextStyle.Caption, Palette.Magic));
        Small(line, UiLanguage.T(_psiEditor ? "Hide augmentation settings" : "Augmentation settings"), () => { _psiEditor = !_psiEditor; Render(); });
        box.AddChild(line);
        if (_psiEditor) RenderPsiEditor(box, psi, current, inPp);

        // Metapsionic feats and Greater Psionic Endowment: switches that stay on.
        var switches = psi.GetProperty("switches").EnumerateArray().ToList();
        if (switches.Count > 0)
        {
            var row = PsiRow(box, "Metapsionics");
            foreach (var s in switches)
            {
                int feat = I(s, "feat");
                string name = NwnText.Strip(S(s, "name"));
                bool on = B(s, "on");
                Switch(row, name, on, () => UseOnSelf(feat), UiLanguage.F(on ? "{0} is on: click to turn it off" : "{0} is off: click to turn it on", name), GameIcon(S(s, "icon")));
            }
        }

        int surge = I(psi, "wildSurge"), surgeMax = I(psi, "wildSurgeMax"), over = I(psi, "overchannel");
        if (surgeMax > 0)
        {
            var row = PsiRow(box, "Wild Surge");
            for (int i = 0; i <= surgeMax; i++)
            {
                int level = i;
                Switch(row, i == 0 ? UiLanguage.T("Off") : $"+{i}", surge == i, () => Psi(new { action = "surge", level }),
                    over != 0 ? UiLanguage.T("Turn Overchannel off first.") : "", enabled: over == 0 || i == 0);
            }
        }
        if (B(psi, "hasOverchannel"))
        {
            var row = PsiRow(box, "Overchannel");
            int dice = I(psi, "hitDice");
            for (int i = 0; i <= 3; i++)
            {
                int level = i;
                bool allowed = i == 0 || surge == 0 && dice >= (i == 2 ? 8 : i == 3 ? 15 : 0);
                Switch(row, i == 0 ? UiLanguage.T("Off") : $"+{i}", over == i, () => Psi(new { action = "overchannel", level }),
                    allowed ? "" : UiLanguage.T(surge != 0 ? "Turn Wild Surge off first." : "Your level is too low for this."), enabled: allowed);
            }
        }
    }

    /// <summary>The powers a PRC8 manifester has still to learn (at level up in place of PRC8's window, or missed before).</summary>
    void RenderPsiLearn(JsonElement cls, int classId)
    {
        if (!cls.TryGetProperty("prcLearn", out var learn) || learn.ValueKind != JsonValueKind.Object) return;
        var line = Flow();
        line.AddChild(Ui.Text(UiLanguage.F("Powers still to learn: {0}", I(learn, "count")), Ui.TextStyle.Strong, Palette.Magic, 13));
        Small(line, UiLanguage.T(_psiLearn ? "Hide the choices" : "Learn powers"), () => { _psiLearn = !_psiLearn; Render(); });
        _list.AddChild(line);
        if (!_psiLearn) return;
        foreach (var group in learn.GetProperty("choices").EnumerateArray().GroupBy(p => I(p, "level")).OrderBy(g => g.Key))
        {
            _list.AddChild(Ui.Text(LevelName(group.Key).ToUpperInvariant(), Ui.TextStyle.Caption, Palette.AccentDim.Lightened(0.3f)));
            var flow = Flow();
            foreach (var power in group.OrderBy(p => _info.GetValueOrDefault(I(p, "spell"))?.Name))
            {
                int spell = I(power, "spell");
                string name = _info.GetValueOrDefault(spell)?.Name ?? UiLanguage.F("Spell {0}", spell);
                bool outside = B(power, "outside");
                var tile = SpellTile(spell, classId, 0, ready: true, badge: outside ? "+" : "", castable: true,
                    onClick: () => ConfirmOverlay.Show(this, UiLanguage.T("Learn powers"),
                        UiLanguage.F("Learn {0}? A learned power can't be exchanged here.", name),
                        UiLanguage.T("Learn"), () => Psi(new { action = "learn", @class = classId, spell })),
                    tooltip: outside ? UiLanguage.F("{0} (through Expanded Knowledge)", name) : null);
                ((SpellTileControl)tile).Drag = null;
                flow.AddChild(tile);
            }
            _list.AddChild(flow);
        }
    }

    /// <summary>The 49 profiles and 7 quick sets, five options each, and how their values are read.</summary>
    void RenderPsiEditor(VBoxContainer box, JsonElement psi, int current, bool inPp)
    {
        if (_psiEditIndex == 0)
        {
            _psiEditQuick = current < 0;
            _psiEditIndex = current == 0 ? 1 : Math.Abs(current);
        }
        bool quick = _psiEditQuick;
        int count = quick ? PsiQuickSets : PsiProfiles;
        int index = Math.Clamp(_psiEditIndex, 1, count);

        var pick = PsiRow(box, "Edit");
        Switch(pick, UiLanguage.T("Profiles"), !quick, () => { _psiEditQuick = false; _psiEditIndex = 1; Render(); });
        Switch(pick, UiLanguage.T("Quick sets"), quick, () => { _psiEditQuick = true; _psiEditIndex = 1; Render(); });
        Small(pick, "<<", () => { _psiEditIndex = Math.Max(1, index - 10); Render(); }, index > 1, UiLanguage.T("Back ten"));
        Small(pick, "<", () => { _psiEditIndex = index - 1; Render(); }, index > 1);
        pick.AddChild(Ui.Text(UiLanguage.F(quick ? "Quick {0}" : "Profile {0}", index), Ui.TextStyle.Strong, Palette.Text, 13));
        Small(pick, ">", () => { _psiEditIndex = index + 1; Render(); }, index < count);
        Small(pick, ">>", () => { _psiEditIndex = Math.Min(count, index + 10); Render(); }, index < count, UiLanguage.T("Forward ten"));
        Small(pick, UiLanguage.T("Use this"), () => Psi(new { action = "use", selection = quick ? -index : index }));
        Small(pick, UiLanguage.T("Clear"), () => Psi(new { action = "clear", quick, index }));

        var values = PsiValues(psi, quick, index);
        var options = Flow();
        for (int i = 0; i < PsiOptions; i++)
        {
            int option = i + 1, value = values[i];
            var one = Ui.HBox(2);
            one.AddChild(Ui.Text(UiLanguage.F("Option {0}", option), Ui.TextStyle.Caption, Palette.TextSecondary));
            one.AddChild(Step("−", value - 1, value > 0));
            var number = Ui.Text(value.ToString(), Ui.TextStyle.Strong, value > 0 ? Palette.Magic : Palette.TextMuted, 13);
            number.CustomMinimumSize = new Vector2(24, 0);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            one.AddChild(number);
            one.AddChild(Step("+", value + 1, value < PsiOptionMax));
            options.AddChild(one);

            Button Step(string text, int to, bool enabled)
            {
                int step = to - value;
                var b = Ui.Button(text, () => Psi(new { action = "option", quick, index, option, value = Math.Clamp(value + step * (Input.IsKeyPressed(Key.Shift) ? 5 : 1), 0, PsiOptionMax) }), "GhostButton");
                b.Disabled = !enabled;
                b.CustomMinimumSize = new Vector2(26, 0);
                b.TooltipText = UiLanguage.T("Hold Shift to change by five");
                return b;
            }
        }
        box.AddChild(options);

        var how = PsiRow(box, "Values mean");
        Switch(how, UiLanguage.T("Uses"), !inPp, () => Psi(new { action = "values", on = false }), UiLanguage.T("Each option value is the number of times to apply that augmentation."));
        Switch(how, "PP", inPp, () => Psi(new { action = "values", on = true }), UiLanguage.T("Each option value is a PP budget divided by that option's PP cost."));
        bool autometa = B(psi, "autometa"), max = B(psi, "maxAugment");
        Switch(how, UiLanguage.T(autometa ? "Autometa: On" : "Autometa: Off"), autometa, () => Psi(new { action = "autometa", on = !autometa }),
            UiLanguage.T("When on, eligible metapsionics other than Quicken are skipped if they would exceed the manifester-level PP cap."));
        Switch(how, UiLanguage.T(max ? "Max augment: On" : "Max augment: Off"), max, () => Psi(new { action = "max", on = !max }),
            UiLanguage.T("Auto-distribute remaining legal PP across available augmentation options."));
        Small(how, UiLanguage.T("Simple defaults..."), () => ConfirmOverlay.Show(this, UiLanguage.T("Simple defaults"),
                UiLanguage.T("Profiles 1-49 will become 1/0/0/0/0 through 49/0/0/0/0. Quick sets are unchanged. This cannot be undone."),
                UiLanguage.T("Apply"), () => Psi(new { action = "defaults" })),
            tooltip: UiLanguage.T("Set profiles 1-49 to the original PRC simple progression."));
        Small(how, UiLanguage.T("PRC8's augmentation conversation"), () => Psi(new { action = "legacy" }));
    }

    /// <summary>The class's PRC8 known system ("invocation", "utterance", "mystery"; the book's "knownKind") on the page shown, or "".</summary>
    string _knownKind = "";

    /// <summary>A level of the page: an invocation's grade, an utterance's or mystery's level; a spell level otherwise.</summary>
    string ShownLevelName(int level) => _knownKind switch
    {
        "invocation" => level switch
        {
            1 => UiLanguage.T("Least invocations"), 2 => UiLanguage.T("Lesser invocations"),
            3 => UiLanguage.T("Greater invocations"), 4 => UiLanguage.T("Dark invocations"), _ => UiLanguage.F("Grade {0}", level),
        },
        "utterance" => UiLanguage.F("Level {0} utterances", level),
        "mystery" => UiLanguage.F("Level {0} mysteries", level),
        _ => LevelName(level),
    };

    /// <summary>The level line of an invoker, truenamer or shadowcaster: its level in the system and how often they are used.</summary>
    void KnownHeader(JsonElement cls)
    {
        string level = UiLanguage.F(_knownKind switch
        {
            "invocation" => "Invoker level {0}", "utterance" => "Truenamer level {0}", _ => "Shadowcaster level {0}",
        }, I(cls, "casterLevel"));
        _classInfo.AddChild(Chip.Create(level, Palette.Magic, tooltip: LevelBreakdown(cls, level)));
        var (use, why) = _knownKind switch
        {
            "invocation" => ("At will", "Invocations need no slots and can be used as often as you like."),
            "utterance" => ("At will", "Utterances need no slots: each takes a Truespeak check against its DC, which rises each time the same one is spoken in a day (Law of Resistance)."),
            _ => ("Uses per day", "Each mystery can be used once a day; apprentice mysteries twice from 7th level and three times from 13th, initiate ones twice from 13th."),
        };
        _classInfo.AddChild(Chip.Create(UiLanguage.T(use), Palette.TextSecondary, tooltip: UiLanguage.T(why)));
    }
}
