using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The abilities of the character's own legacy item (request 694, J6 9c3f1a0d): what has woken, its uses, and the buttons for it —
/// use (on yourself, or aimed at a creature or a spot), the legacy feats (choose, channel, empower, quicken, master) and the legacy
/// champion's exchange and extra use. A server without 694 sends no abilities and nothing is shown.
/// </summary>
public partial class LegacyWindow
{
    public sealed record AbilityInfo(int Index, string Name, int Level, bool Unlocked, int Uses, int Max, string Kind, string Desc, bool CanSwap, bool CanAdd, bool Lent, IReadOnlyList<string> Picks, IReadOnlyList<string> Chosen);

    Interaction? _interaction;
    List<AbilityInfo> _abilities = [];
    bool _master, _masterActive, _canTransfer;
    /// <summary>The ability being moved and the items it may go to (legacy-transfer-list).</summary>
    int _moving = -1;
    List<(uint Id, string Name)> _moveItems = [];
    /// <summary>The ability being exchanged and what it may become (legacy-swap-list).</summary>
    int _swapping = -1;
    List<(int Row, string Name, string Desc)> _swapRows = [];

    /// <summary>Lets "Aim" pick a target in the world.</summary>
    public void UseInteraction(Interaction interaction) => _interaction = interaction;

    void ReadAbilities(JsonElement r)
    {
        static bool B(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        static int I(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.TryGetInt32(out int i) ? i : 0;
        static string S(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        _master = B(r, "master"); _masterActive = B(r, "masterActive");
        _swapping = -1; _swapRows = [];
        _remains = r.TryGetProperty("remains", out var left) && left.ValueKind == JsonValueKind.Array
            ? left.EnumerateArray().Select(x => ((uint)I(x, "id"), S(x, "name"), I(x, "tier"), I(x, "cost"), B(x, "can"),
                x.GetProperty("why").EnumerateArray().Select(y => y.GetString() ?? "").ToList(), B(x, "needSave"), I(x, "destroyCost"), B(x, "canDestroy"),
                I(x, "known"), x.GetProperty("studyWhy").EnumerateArray().Select(y => y.GetString() ?? "").ToList())).ToList()
            : [];
        _canTransfer = B(r, "canTransfer"); _moving = -1; _moveItems = [];
        static List<string> L(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [];
        _abilities = r.TryGetProperty("abilities", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(a => new AbilityInfo(I(a, "i"), S(a, "name"), I(a, "level"), B(a, "unlocked"), I(a, "uses"), I(a, "max"), S(a, "kind"), S(a, "desc"),
                B(a, "canSwap"), B(a, "canAdd"), B(a, "lent"), L(a, "picks"), L(a, "chosen"))).ToList()
            : [];
    }

    List<(uint Id, string Name, int Tier, int Cost, bool Can, List<string> Why, bool NeedSave, int DestroyCost, bool CanDestroy, int Known, List<string> StudyWhy)> _remains = [];

    /// <summary>Remains of destroyed legacy items: repaired, they can be reforged with a ritual.</summary>
    void FillRemains()
    {
        foreach (var (id, name, tier, cost, can, why, needSave, destroyCost, canDestroy, known, studyWhy) in _remains)
        {
            var row = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddChild(Ui.Text(UiLanguage.F("Remains of {0}: {1}, {2} gold.", name, UiLanguage.T(TierName(tier)), cost), Ui.TextStyle.Caption));
            OptionButton? save = null;
            if (needSave)
            {
                save = new OptionButton { FitToLongestItem = false };
                foreach (var s in new[] { "Fortitude", "Reflex", "Will" }) save.AddItem(UiLanguage.T(s));
                row.AddChild(save);
            }
            uint item = id; int price = cost;
            var go = Ui.Ghost(UiLanguage.T("Reforge"), () => Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Reforge"),
                UiLanguage.F("Pay {0} gold to reforge the legacy item? Its personal costs are paid again.", price),
                UiLanguage.T("Reforge"), () => _session.Request("legacy-reforge", new { item, save = save == null ? 0 : save.Selected + 1 })));
            go.Disabled = !can;
            row.AddChild(go);
            int end = destroyCost;
            var destroy = Ui.Ghost(UiLanguage.T("Destroy for good"), () => Dialogs.Confirm(GetParent() ?? this, UiLanguage.T("Destroy for good"),
                UiLanguage.F("Pay {0} gold to destroy the remains for good? This cannot be undone.", end),
                UiLanguage.T("Destroy for good"), () => _session.Request("legacy-destroy-remains", new { item })));
            destroy.Disabled = !canDestroy;
            destroy.TooltipText = UiLanguage.F("The least ritual is performed and paid ({0} gold), and the remains are gone past recovery.", end);
            row.AddChild(destroy);
            if (known < 2)
            {
                var study = Ui.Ghost(UiLanguage.T("Study the remains"), () => _session.Request("legacy-study", new { item }));
                study.Disabled = studyWhy.Count > 0;
                study.TooltipText = UiLanguage.T("A Knowledge (history) or bardic knowledge check tells what they are, a second one their ritual.");
                row.AddChild(study);
            }
            _own.AddChild(row);
            foreach (var reason in studyWhy) _own.AddChild(Ui.Text(Reason(reason), Ui.TextStyle.Caption, Palette.Danger));
            foreach (var reason in why) _own.AddChild(Ui.Text(Reason(reason), Ui.TextStyle.Caption, Palette.Danger));
        }
    }

    void SwapListed(JsonElement r)
    {
        _swapping = r.TryGetProperty("i", out var i) ? i.GetInt32() : -1;
        _swapRows = r.GetProperty("rows").EnumerateArray().Select(x => (x.GetProperty("row").GetInt32(), x.GetProperty("name").GetString() ?? "", x.GetProperty("desc").GetString() ?? "")).ToList();
        Fill();
    }

    void MoveListed(JsonElement r)
    {
        _moving = r.TryGetProperty("i", out var i) ? i.GetInt32() : -1;
        _moveItems = r.GetProperty("items").EnumerateArray().Select(x => (x.GetProperty("id").GetUInt32(), x.GetProperty("name").GetString() ?? "")).ToList();
        Fill();
    }

    static string PickName(string feat) => feat switch { "channel" => "Choose to channel", "curative" => "Choose to heal with", "empower" => "Choose to empower", _ => "Choose to quicken" };

    void Use(AbilityInfo a, bool empower = false, bool quicken = false) => _session.Request("legacy-use", new { i = a.Index, empower, quicken });

    void Aim(AbilityInfo a)
    {
        if (_interaction == null) return;
        Visible = false;
        _interaction.Targeting = (target, point) =>
        {
            _interaction.Targeting = null;
            if (target != null) _session.Request("legacy-use", new { i = a.Index, target = target.ObjectId });
            else if (point is { } p) _session.Request("legacy-use", new { i = a.Index, pos = new[] { p.X, p.Y, p.Z } });
            Visible = true;
        };
    }

    /// <summary>The abilities, under the own item's box.</summary>
    void FillAbilities()
    {
        if (_abilities.Count == 0) return;
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 220), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, Name = "LegacyAbilities" };
        var box = Ui.VBox(Palette.Space1);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(box);
        _own.AddChild(scroll);
        if (_master)
        {
            var master = Ui.Ghost(UiLanguage.T(_masterActive ? "Master legacy is in effect" : "Master legacy"), () => _session.Request("legacy-master", new { }));
            master.Disabled = _masterActive;
            box.AddChild(master);
        }
        foreach (var ability in _abilities)
        {
            var a = ability;
            var row = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            string uses = a.Max < 0 ? UiLanguage.T("Always on") : a.Max == 0 ? UiLanguage.T("At will") : UiLanguage.F("{0}/{1} today", a.Uses, a.Max);
            var name = Ui.Text(UiLanguage.F("Level {0}: {1}", a.Level, a.Name) + "  ·  " + (a.Unlocked ? uses : UiLanguage.T("Not woken")), Ui.TextStyle.Caption, a.Unlocked ? null : Palette.TextMuted);
            name.TooltipText = NwnText.Strip(a.Desc);
            name.MouseFilter = MouseFilterEnum.Stop;
            row.AddChild(name);
            void Button(string text, Action pressed, bool enabled = true)
            {
                var b = Ui.Ghost(UiLanguage.T(text), pressed);
                b.Disabled = !enabled;
                row.AddChild(b);
            }
            bool active = a.Unlocked && a.Kind is "spell" or "script" && a.Max >= 0;
            if (active)
            {
                bool ready = a.Max == 0 || a.Uses > 0;
                Button("Use", () => Use(a), ready);
                if (_interaction != null) Button("Aim", () => Aim(a), ready);
                if (a.Chosen.Contains("empower")) Button("Empowered", () => Use(a, empower: true), ready);
                if (a.Chosen.Contains("quicken")) Button("Quickened", () => Use(a, quicken: true), ready);
                if (a.Chosen.Contains("channel")) Button("Channel", () => _session.Request("legacy-channel", new { i = a.Index }), ready);
                if (_canTransfer && !a.Lent && a.Max > 0) Button("Move to an item", () => _session.Request("legacy-transfer-list", new { i = a.Index }), ready);
            }
            foreach (var feat in a.Picks) { string f = feat; Button(PickName(f), () => _session.Request("legacy-feat-pick", new { i = a.Index, feat = f })); }
            if (a.CanSwap) Button("Exchange", () => _session.Request("legacy-swap-list", new { i = a.Index }));
            if (a.CanAdd) Button("One more use", () => _session.Request("legacy-extra", new { i = a.Index }));
            box.AddChild(row);
            if (_moving == a.Index)
            {
                if (_moveItems.Count == 0) box.AddChild(Ui.Text(UiLanguage.T("It needs another magic item."), Ui.TextStyle.Caption, Palette.TextMuted));
                foreach (var (id, text) in _moveItems)
                {
                    uint to = id;
                    box.AddChild(Ui.Ghost("  → " + text, () => Dialogs.Confirm(GetParent() ?? this, text, UiLanguage.F("Move {0} to {1} for a day?", a.Name, text),
                        UiLanguage.T("Move to an item"), () => _session.Request("legacy-transfer", new { i = a.Index, item = to }))));
                }
            }
            if (_swapping != a.Index) continue;
            foreach (var (to, text, desc) in _swapRows)
            {
                int pick = to;
                var b = Ui.Ghost("  → " + text, () => Dialogs.Confirm(GetParent() ?? this, text, UiLanguage.F("Exchange {0} for {1} for good?", a.Name, text),
                    UiLanguage.T("Exchange"), () => _session.Request("legacy-swap", new { i = a.Index, row = pick })));
                b.TooltipText = NwnText.Strip(desc);
                box.AddChild(b);
            }
        }
    }
}
