using System.Text.Json;
using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 灵能与其他系统页（接口 687 K、L）：cheat-systems {target} 回各系统的职业、资源与可选清单；清单用 cheat-list，
/// 直接学会／拿掉用 cheat-know、cheat-forget {target,system,id}。系统名、资源名由服务端给。
/// </summary>
public partial class CheatWindow
{
    /// <summary>The lists whose ids are spells.2da rows, so their rows have an icon and a description.</summary>
    static readonly string[] SpellLists = ["power", "invocation", "maneuver", "vestige", "utterance", "mystery", "runescar"];

    JsonElement? _powers;
    string _system = "psionics";
    VBoxContainer? _powerBox;
    HFlowContainer? _powerChips;
    bool _powerListShown;

    void AskPowers() => _session.Request("cheat-systems", new { target = _target });

    void ReadPowers(string json)
    {
        using var d = JsonDocument.Parse(json);
        var r = d.RootElement.Clone();
        if (!r.TryGetProperty("target", out var t) || t.GetUInt32() != _target) return;
        _powers = r;
        if (!Visible || (Page)_tab != Page.Powers) return;
        // the list below is built once the answer says which one goes with the system
        if (!_powerListShown) Rebuild(); else FillPowers();
    }

    JsonElement? ChosenSystem() => _powers is { } p && p.GetProperty("target").GetUInt32() == _target
        ? Each(p, "systems").Where(s => Str(s, "code") == _system).Select(s => (JsonElement?)s).FirstOrDefault() : null;

    void BuildPowers()
    {
        _powerListShown = false;
        _powerChips = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _body.AddChild(_powerChips);
        _powerBox = Ui.VBox(3);
        _body.AddChild(_powerBox);
        FillPowers();
        if (ChosenSystem() is not { } s || !s.TryGetProperty("pickLists", out var lists) || lists.GetArrayLength() == 0) return;
        _powerListShown = true;
        string list = lists[0].GetString() ?? "";
        _body.AddChild(Ui.Section("Learn directly"));
        _body.AddChild(Note("No prerequisites and no limit on how many are known. Some need a level in a class of that system first.", Palette.TextSecondary));
        _featText = new RichTextLabel { Name = "CheatPowerText", BbcodeEnabled = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 110), Visible = false };
        _body.AddChild(_featText);
        BuildCatalogue(list, sources: false, levels: false, (row, e) =>
        {
            int id = Int(e, "id");
            if (SpellLists.Contains(list))
            {
                row.AddChild(Picture("spells", id, "IconResRef"));
                RowName(row, e, () => _session.Request("chargen-describe", new { kind = "spell", id }));
            }
            else RowName(row, e);
            var learn = Ui.Button("Learn", () => Change("cheat-know", new { target = _target, system = list, id }));
            learn.Name = $"CheatKnow{id}";
            row.AddChild(learn);
            row.AddChild(Ui.Ghost("Forget", () => Change("cheat-forget", new { target = _target, system = list, id })));
        });
    }

    void FillPowers()
    {
        if (_powerBox == null || !IsInstanceValid(_powerBox) || _powerChips == null || !IsInstanceValid(_powerChips)) return;
        Clear(_powerBox);
        Clear(_powerChips);
        if (_powers is not { } p) { _powerBox.AddChild(Note("Waiting for the server's list…", Palette.TextSecondary)); return; }
        foreach (var s in Each(p, "systems"))
        {
            string code = Str(s, "code");
            var chip = Ui.Button(Str(s, "name"), () => { _system = code; Rebuild(); });
            chip.Name = $"CheatSystemCat_{code}";
            chip.ToggleMode = true;
            chip.SetPressedNoSignal(code == _system);
            _powerChips.AddChild(chip);
        }
        if (ChosenSystem() is not { } chosen) return;
        if (Str(chosen, "toggle").Length > 0)
            _powerBox.AddChild(Note(chosen.TryGetProperty("on", out var on) && on.ValueKind == JsonValueKind.True
                ? "The new version of this system is on." : "The new version of this system is off (see the rules options).", Palette.TextSecondary));

        var resources = Each(chosen, "resources").ToList();
        _powerBox.AddChild(Ui.Section("Resources"));
        if (resources.Count == 0) _powerBox.AddChild(Note("This character has nothing to count here.", Palette.TextSecondary));
        foreach (var r in resources)
        {
            int max = Int(r, "max");
            var row = Ui.HBox(Palette.Space2);
            var name = Ui.Text(NwnText.Strip(Str(r, "name")), Ui.TextStyle.Body);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            name.ClipText = true;
            row.AddChild(name);
            row.AddChild(Ui.Text(max < 0 ? Int(r, "now").ToString() : $"{Int(r, "now")} / {max}", Ui.TextStyle.Body));
            _powerBox.AddChild(row);
        }
        var restore = Ui.Button("Restore everything", () => Do("cheat-restore", new { target = _target }));
        restore.Name = "CheatPowerRestore";
        _powerBox.AddChild(restore);

        var classes = Each(chosen, "classes").OrderByDescending(k => Int(k, "level")).ThenBy(k => Str(k, "name"), StringComparer.CurrentCulture).ToList();
        if (classes.Count == 0) return;
        _powerBox.AddChild(Ui.Section("Classes of this system"));
        var pick = Ui.HBox(Palette.Space2);
        var box = new OptionButton { Name = "CheatPowerClass", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
        foreach (var k in classes)
            box.AddItem(Int(k, "level") > 0 ? $"{Str(k, "name")}  ({UiLanguage.F("Level {0}", Int(k, "level"))})" : Str(k, "name"), Int(k, "id"));
        pick.AddChild(box);
        var add = Ui.Button("Add one level", () => Do("cheat-class", new { target = _target, @class = box.GetSelectedId(), levels = 1 }));
        add.Name = "CheatPowerClassAdd";
        pick.AddChild(add);
        _powerBox.AddChild(pick);
    }
}
