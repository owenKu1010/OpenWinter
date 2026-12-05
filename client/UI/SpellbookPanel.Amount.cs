using System.Text.Json;
using Godot;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// 接口需求 197（J4，ApiLevel 80）：显能条目的 amount {min,max,value}＝显现时用的数值（XPH 心力回馈：提升多少），在说明下面填，
/// 送 psi-amount {spell,value}。心力回馈另可把这个数分摊到几项属性去烧：六格（力敏体智感魅），总和要等于数值、被提升的那项
/// （选项值 choice 的十位）不能烧，送 psi-split {spell, burn:[6]}；全 0 送空数组＝清除，照旧只烧一项。
/// 条目带 split（"a,b,c,d,e,f"）就是可以分摊；旧服务端没有这栏时，看 spells.2da 标签是不是心力回馈。
/// </summary>
public partial class SpellbookPanel
{
    readonly Dictionary<int, int[]> _burnDraft = new();

    /// <summary>Development runs: the book as the server sent it last, and a way to hand it a changed one.</summary>
    public string? LastBook => _lastJson;
    public void Feed(NotifyMessage m) => OnNotify(m);
    public void SelectForTest(int spell, int classId) => Select(spell, classId, 0);

    static readonly string[] AbilityShort = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];

    /// <summary>The book's entry for this class's spell (null when the book has none).</summary>
    JsonElement? SpellEntry(int cls, int spell)
    {
        if (_doc == null) return null;
        foreach (var c in _doc.RootElement.GetProperty("classes").EnumerateArray())
        {
            if (I(c, "class") != cls) continue;
            foreach (var level in c.GetProperty("levels").EnumerateArray())
                foreach (var s in level.GetProperty("spells").EnumerateArray())
                    if (I(s, "spell") == spell) return s;
        }
        return null;
    }

    void RenderAmount(VBoxContainer into, int cls, int spell)
    {
        if (SpellEntry(cls, spell) is not { } entry || !entry.TryGetProperty("amount", out var amount) || amount.ValueKind != JsonValueKind.Object) return;
        int min = I(amount, "min"), max = I(amount, "max"), value = I(amount, "value");
        if (max < min) max = min;
        var box = Ui.VBox(6);
        into.AddChild(box);
        var row = Ui.HBox(8);
        box.AddChild(row);
        var label = Ui.Text("Amount", Ui.TextStyle.Caption, Palette.TextSecondary);
        label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(label);
        var spin = new SpinBox { Name = "PsiAmount", MinValue = min, MaxValue = max, Step = 1, Value = Math.Clamp(value, min, max), CustomMinimumSize = new Vector2(90, 0) };
        spin.TooltipText = UiLanguage.F("From {0} to {1} (your manifester level sets the most).", min, max);
        row.AddChild(spin);
        row.AddChild(Ui.Text(UiLanguage.F("{0}–{1}", min, max), Ui.TextStyle.Caption, Palette.TextSecondary));
        // Sent when the number settles, not on every arrow click: the server answers each with the whole book.
        var timer = new Godot.Timer { OneShot = true, WaitTime = 0.6 };
        row.AddChild(timer);
        timer.Timeout += () => Session.Request("psi-amount", new { spell, value = (int)spin.Value });
        spin.ValueChanged += _ => timer.Start();

        bool split = entry.TryGetProperty("split", out var sp) && sp.ValueKind == JsonValueKind.String
            || (Session.Content?.Resources.TwoDA("spells").Get(spell, "Label") ?? "").Contains("PSYCHOFEEDBACK", StringComparison.OrdinalIgnoreCase);
        if (!split) return;
        int raised = entry.TryGetProperty("choice", out var ch) && ch.TryGetInt32(out var cv) ? cv / 10 : -1;   // the tens digit: the score raised
        if (!_burnDraft.TryGetValue(spell, out var burn))
        {
            burn = new int[6];
            if (sp.ValueKind == JsonValueKind.String)
            {
                var parts = (sp.GetString() ?? "").Split(',');
                for (int i = 0; i < 6 && i < parts.Length; i++) burn[i] = int.TryParse(parts[i], out var n) ? Math.Max(0, n) : 0;
            }
            _burnDraft[spell] = burn;
        }
        var note = Ui.Text("Burn it from several abilities: the burns must add up to the amount, and the raised ability cannot be burned. All zero burns one ability as before.", Ui.TextStyle.Caption, Palette.TextSecondary);
        note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        note.CustomMinimumSize = new Vector2(240, 0);
        box.AddChild(note);
        var grid = new GridContainer { Columns = 6 };
        grid.AddThemeConstantOverride("h_separation", 4);
        box.AddChild(grid);
        var sum = Ui.Text("", Ui.TextStyle.Caption);
        var save = Ui.Button("Set burns", null);
        save.Name = "PsiSplitSave";
        void Check()
        {
            int total = burn.Sum(), want = (int)spin.Value;
            bool ok = total == 0 || total == want && (raised is < 0 or > 5 || burn[raised] == 0);
            sum.Text = UiLanguage.F("Burned {0} of {1}", total, want) + (total > 0 && raised is >= 0 and <= 5 && burn[raised] > 0 ? "  " + UiLanguage.T("(the raised ability cannot be burned)") : "");
            sum.Modulate = ok ? Colors.White : Palette.Hostile;
            save.Disabled = !ok;
        }
        for (int i = 0; i < 6; i++)
        {
            int at = i;
            var cell = Ui.VBox(2);
            var name = Ui.Text(AbilityShort[i], Ui.TextStyle.Caption, at == raised ? Palette.AccentBright : Palette.TextSecondary);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            cell.AddChild(name);
            var s = new SpinBox { Name = $"PsiBurn{i}", MinValue = 0, MaxValue = Math.Max(0, max), Step = 1, Value = burn[i], CustomMinimumSize = new Vector2(58, 0), Editable = at != raised };
            if (at == raised) s.TooltipText = UiLanguage.T("This is the ability the power raises.");
            s.ValueChanged += v => { burn[at] = (int)v; Check(); };
            cell.AddChild(s);
            grid.AddChild(cell);
        }
        spin.ValueChanged += _ => Check();
        var foot = Ui.HBox(8);
        box.AddChild(foot);
        sum.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foot.AddChild(sum);
        save.Pressed += () => Session.Request("psi-split", new { spell, burn = burn.Sum() == 0 ? Array.Empty<int>() : burn.ToArray() });
        foot.AddChild(save);
        Check();
    }
}
