using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// A beholder's eye rays (request 183, MM 3.5 p.26): a row of eyes above the quickbar, one per ray of its race. Each eye can
/// fire once a round as a free action, at most three toward any one side. Click an eye, then a target. An eye that can't fire
/// now (a stalk given to spellcasting, already used this round, its side full) is dimmed and its tooltip says why.
///
/// Data: the <c>eye-rays</c> notify {rays: [{ray, spell, name, state, feet}], arcs: [front, left, back, right]} (request 406
/// to J); <c>state</c> is OpenWinter.EyeRayState's (1 ready, 0 none, −1 a stalk, −2 used this round, −7 a stalk still owed).
/// Firing sends the request <c>eye-ray</c> {ray, target}. With no rays the row hides.
/// </summary>
public partial class EyeRayBar : Control
{
    public required ClientSession Session;
    public required SpellCasting Casting;

    public readonly record struct Eye(int Ray, int Spell, string Name, int State, float Feet);

    const float SlotSize = 40f, Gap = 4f;
    Eye[] _eyes = [];
    int[] _arcs = [0, 0, 0, 0];
    int _hover = -1, _aiming = -1;

    public IReadOnlyList<Eye> Eyes => _eyes;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = " ";
        Visible = false;
        Session.NotifyReceived += OnNotify;
        TreeExiting += () => Session.NotifyReceived -= OnNotify;
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "eye-rays" || m.Subject != Session.ControlledId) return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        var eyes = new List<Eye>();
        if (d.TryGetProperty("rays", out var rays) && rays.ValueKind == JsonValueKind.Array)
            foreach (var r in rays.EnumerateArray())
            {
                static int I(JsonElement e, string n, int def) => e.TryGetProperty(n, out var v) && v.TryGetInt32(out int i) ? i : def;
                eyes.Add(new Eye(I(r, "ray", 0), I(r, "spell", -1),
                    r.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String ? nm.GetString() ?? "" : "",
                    I(r, "state", 0), r.TryGetProperty("feet", out var f) && f.TryGetSingle(out float ft) ? ft : 150));
            }
        _eyes = eyes.OrderBy(e => e.Ray).ToArray();
        _arcs = d.TryGetProperty("arcs", out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Select(x => x.TryGetInt32(out int n) ? n : 0).Concat([0, 0, 0, 0]).Take(4).ToArray() : [0, 0, 0, 0];
        Visible = _eyes.Length > 0;
        CustomMinimumSize = new Vector2(Math.Max(1, _eyes.Length) * (SlotSize + Gap) - Gap, SlotSize + 14);
        QueueRedraw();
    }

    static readonly Color Iris = new(0.95f, 0.72f, 0.25f), Lid = new(0.42f, 0.18f, 0.32f), Spent = new(0.42f, 0.40f, 0.44f);

    public override void _Draw()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        for (int i = 0; i < _eyes.Length; i++)
        {
            var eye = _eyes[i];
            var rect = new Rect2(i * (SlotSize + Gap), 0, SlotSize, SlotSize);
            bool ready = eye.State == 1;
            var edge = _aiming == i ? Palette.AccentBright : _hover == i ? Palette.AccentBright : ready ? Lid.Lightened(0.25f) : Palette.AccentDim;
            DrawStyleBox(Styles.Box(Palette.Bg1 with { A = ready ? 0.9f : 0.6f }, (int)(SlotSize / 2), edge, _aiming == i ? 2 : 1, 0), rect);
            var icon = SpellIcon(eye.Spell);
            if (icon != null) DrawTextureRect(icon, rect.Grow(-5), false, ready ? Colors.White : new Color(0.45f, 0.43f, 0.47f));
            else DrawEye(rect, ready);
            if (!ready)
            {
                // A stalk: a closed lid line; spent this round: a dim veil.
                if (eye.State is -1 or -7) DrawLine(rect.Position + new Vector2(8, SlotSize / 2), rect.End - new Vector2(8, SlotSize / 2), Lid.Lightened(0.4f), 3);
                else DrawStyleBox(Styles.Box(new Color(0, 0, 0, 0.45f), (int)(SlotSize / 2), null, 0, 0), rect);
            }
            DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X, SlotSize + 12), (eye.Ray + 1).ToString(), HorizontalAlignment.Center, SlotSize, 11,
                ready ? Palette.TextSecondary : Spent);
        }
    }

    void DrawEye(Rect2 rect, bool ready)
    {
        var c = rect.GetCenter();
        float r = rect.Size.X * 0.3f;
        var white = ready ? new Color(0.92f, 0.88f, 0.8f) : Spent;
        var pts = new List<Vector2>();
        for (int k = 0; k <= 16; k++) { float t = k / 16f * MathF.PI; pts.Add(c + new Vector2(-r + 2 * r * k / 16f, -MathF.Sin(t) * r * 0.6f)); }
        for (int k = 16; k >= 0; k--) { float t = k / 16f * MathF.PI; pts.Add(c + new Vector2(-r + 2 * r * k / 16f, MathF.Sin(t) * r * 0.6f)); }
        DrawColoredPolygon(pts.ToArray(), white);
        DrawCircle(c, r * 0.42f, ready ? Iris : Spent.Darkened(0.2f));
        DrawCircle(c, r * 0.18f, new Color(0.05f, 0.03f, 0.04f));
    }

    Texture2D? SpellIcon(int spell)
    {
        if (spell < 0 || Session.Content is not { } content) return null;
        string icon = content.Resources.TwoDA("spells").Get(spell, "IconResRef");
        return icon.Length > 0 && icon != "****" ? content.Textures.Get(icon)?.Texture : null;
    }

    /// <summary>The eye's name: its spell's, in the game's language; else fork_eyeray's Name (the table's own words, translated if known).</summary>
    string NameOf(Eye eye)
    {
        if (eye.Spell >= 0 && Session.Content is { } content
            && uint.TryParse(content.Resources.TwoDA("spells").Get(eye.Spell, "Name"), out uint strref) && content.Resources.TlkString(strref) is { Length: > 0 } said)
            return said;
        return eye.Name.Length > 0 ? UiLanguage.T(eye.Name) : UiLanguage.F("Eye ray {0}", eye.Ray + 1);
    }

    static string Why(int state) => UiLanguage.T(state switch
    {
        1 => "Ready: a free action, once this round.",
        -1 => "This eye is a spellcasting stalk now.",
        -2 => "This eye has fired this round.",
        -7 => "A stalk is still owed: choose which eye becomes one first.",
        _ => "This eye can't fire.",
    });

    public override GodotObject? _MakeCustomTooltip(string forText)
    {
        if (_hover < 0 || _hover >= _eyes.Length) return null;
        var eye = _eyes[_hover];
        string[] sides = ["front side", "left side", "back side", "right side"];
        var rows = new List<(string Label, string Value, Color? Color)>
        {
            (UiLanguage.T("Range"), UiLanguage.F("{0} ft.", (int)eye.Feet), null),
            (UiLanguage.T("Eyes used this round"), string.Join("  ", sides.Select((s, i) => $"{UiLanguage.T(s)} {_arcs[i]}/3")), null),
        };
        return Tip.Card(NameOf(eye), UiLanguage.T("Eye ray"), Why(eye.State), SpellIcon(eye.Spell), rows,
            footer: eye.State == 1 ? UiLanguage.T("Click, then pick a target (at most three eyes toward one side)") : null);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion motion) { int was = _hover; _hover = IndexAt(motion.Position); if (was != _hover) QueueRedraw(); return; }
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) return;
        int index = IndexAt(click.Position);
        if (index < 0 || index >= _eyes.Length || _eyes[index].State != 1) return;
        Aim(index);
        AcceptEvent();
    }

    /// <summary>Starts aiming an eye: the next click on a creature fires it; a right click lets it be.</summary>
    public void Aim(int index)
    {
        var eye = _eyes[index];
        _aiming = index;
        QueueRedraw();
        Casting.Interaction.Targeting = (target, _) =>
        {
            Casting.Interaction.Targeting = null;
            _aiming = -1;
            QueueRedraw();
            if (target is not Views.CreatureView) return;
            Session.Request("eye-ray", new { ray = eye.Ray, target = target.ObjectId });
            GD.Print($"[eye-ray] ray {eye.Ray} at {target.ObjectId}");
        };
    }

    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit) { _hover = -1; QueueRedraw(); }
    }

    int IndexAt(Vector2 point)
    {
        if (point.Y < 0 || point.Y > SlotSize) return -1;
        int i = (int)(point.X / (SlotSize + Gap));
        return i >= 0 && i < _eyes.Length && point.X - i * (SlotSize + Gap) <= SlotSize ? i : -1;
    }
}
