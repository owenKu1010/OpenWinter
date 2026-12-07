using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;

namespace OpenWinter.Client.UI;

/// <summary>
/// The moon on the HUD's clock line (request 364): a small round dial drawn in eight phases from the server's "game-time"
/// notify, with a ring in dark red on a full-moon day, and a tooltip for the phase and the days to the next full moon.
/// Drawn from the shipped moon icons (ui/moon, request 475) when they are there, else in code; hidden until the server has sent the moon once (an editor, a headless world).
/// </summary>
public partial class MoonDial : Control
{
    public ClientSession Session = null!;

    // The colours of the plan: moon silver, night blue, and (full-moon days only) dark blood red.
    public static readonly Color Silver = new("C9CCD1"), Night = new("2B3345"), FullRing = new("8C2F2B");
    const float Box = 22;   // changing it is all the HUD needs to show a larger moon: the _l and _xl art is wired

    int _phase;
    bool _full, _known;
    int _toFull = -1, _day;

    /// <summary>The phase names, in the order of the server's 0–7: new moon first, full moon fourth.</summary>
    public static readonly string[] PhaseNames =
        ["New Moon", "Waxing Crescent", "First Quarter", "Waxing Gibbous", "Full Moon", "Waning Gibbous", "Last Quarter", "Waning Crescent"];

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(Box, Box);
        MouseFilter = MouseFilterEnum.Pass;
        Visible = false;
        Session.NotifyReceived += OnNotify;
        TreeExiting += () => Session.NotifyReceived -= OnNotify;
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind != "game-time") return;
        using var doc = JsonDocument.Parse(m.Json);
        var root = doc.RootElement;
        Apply(Int(root, "moonPhase"), root.TryGetProperty("fullMoon", out var f) && f.ValueKind == JsonValueKind.True,
            Int(root, "daysToFullMoon", -1), Int(root, "day"));
    }

    static int Int(JsonElement e, string name, int fallback = 0) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : fallback;

    /// <summary>Takes the moon's state (also what the capture and tests call).</summary>
    public void Apply(int phase, bool full, int daysToFull, int day)
    {
        phase = ((phase % 8) + 8) % 8;
        if (_known && phase == _phase && full == _full && daysToFull == _toFull && day == _day) return;
        _known = true; _phase = phase; _full = full; _toFull = daysToFull; _day = day;
        Visible = true;
        TooltipText = Tip(phase, full, daysToFull);
        QueueRedraw();
    }

    /// <summary>The tooltip: the phase's name, then whether it is a full-moon day or how far the next one is.</summary>
    public static string Tip(int phase, bool full, int daysToFull)
    {
        string name = UiLanguage.T(PhaseNames[((phase % 8) + 8) % 8]);
        if (full) return name + "\n" + UiLanguage.T("Full-moon day");
        if (daysToFull < 0) return name + "\n" + UiLanguage.T("The moon is never full here");
        return name + "\n" + string.Format(UiLanguage.T("{0} days to the full moon"), daysToFull);
    }

    public override void _Draw()
    {
        if (!_known) return;
        // Request 475: the shipped art when the files are there (the Colour icons setting picks the set; a full-moon day adds the ring);
        // else the dial draws itself.
        var (icon, ring) = PackIcons.Moon(_phase, _full, (int)Box);
        if (icon == null) { Paint(this, new Vector2(Box / 2, Box / 2), Box / 2 - 3, _phase, _full); return; }
        DrawTextureRect(icon, new Rect2(0, 0, Box, Box), false);
        if (ring != null) DrawTextureRect(ring, new Rect2(0, 0, Box, Box), false);
    }

    /// <summary>Draws the moon's disc in a phase at a centre (also what the lycanthrope's panel uses).</summary>
    public static void Paint(CanvasItem ci, Vector2 c, float r, int phase, bool full)
    {
        using var hudSurface = Palette.On(Surface.Hud);
        ci.DrawCircle(c, r, Night, true, -1, true);
        DrawLit(ci, c, r, phase);
        ci.DrawArc(c, r, 0, MathF.Tau, 40, Palette.AccentDim, 1f, true);
        if (full) ci.DrawArc(c, r + 2f, 0, MathF.Tau, 40, FullRing, 1.8f, true);
    }

    /// <summary>
    /// The lit part of the disc. The phase's 0–7 is the moon's age in eighths: the lit side grows on the right through the
    /// first half (waxing) and shrinks from the right through the second; the terminator is half an ellipse.
    /// </summary>
    static void DrawLit(CanvasItem ci, Vector2 c, float r, int phase)
    {
        if (phase == 0) return;
        if (phase == 4) { ci.DrawCircle(c, r, Silver, true, -1, true); return; }
        bool waxing = phase < 4;
        float k = MathF.Cos(phase * MathF.PI / 4);   // 1 at new, -1 at full
        const int steps = 24;
        var pts = new List<Vector2>();
        float side = waxing ? 1 : -1;
        for (int i = 0; i <= steps; i++)
        {
            float a = -MathF.PI / 2 + MathF.PI * i / steps;
            pts.Add(c + new Vector2(MathF.Cos(a) * r * side, MathF.Sin(a) * r));
        }
        for (int i = steps; i >= 0; i--)
        {
            float a = -MathF.PI / 2 + MathF.PI * i / steps;
            pts.Add(c + new Vector2(MathF.Cos(a) * r * k * side, MathF.Sin(a) * r));
        }
        ci.DrawColoredPolygon(pts.ToArray(), Silver);
    }
}
