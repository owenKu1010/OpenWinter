using Godot;
using OpenWinter.Client.Gameplay.Logic;
using OpenWinter.Client.UI.Kit;
using Spot = OpenWinter.Client.Gameplay.Logic.GraftOffers.Spot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The graft panel's anatomy chart: an ink outline of a body, the places that already bear a graft marked like healed
/// stitches in flesh red, and the place of the graft the pointer is on ringed in gold (red when that place is taken).
/// Drawn with lines, not a picture, so any Slot the table names can be marked. Grafts of the skin, flesh or bone light
/// the whole outline.
/// </summary>
public partial class GraftBodyChart : Control
{
    const float W = 180, H = 300;

    readonly HashSet<Spot> _worn = new();
    Spot _hover = Spot.None;
    bool _hoverTaken;

    public GraftBodyChart()
    {
        CustomMinimumSize = new Vector2(150, 250);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void SetWorn(IEnumerable<string> slots)
    {
        _worn.Clear();
        foreach (var s in slots) _worn.Add(GraftOffers.SpotOf(s));
        _worn.Remove(Spot.None);
        QueueRedraw();
    }

    /// <summary>Rings the place of the graft the pointer is on (empty: none); red when another graft holds it.</summary>
    public void Point(string slot, bool itsOwn = false)
    {
        var spot = GraftOffers.SpotOf(slot);
        bool taken = !itsOwn && _worn.Contains(spot);
        if (spot == _hover && taken == _hoverTaken) return;
        (_hover, _hoverTaken) = (spot, taken);
        QueueRedraw();
    }

    static readonly Vector2[] Torso = [new(62, 74), new(118, 74), new(125, 102), new(117, 160), new(111, 176), new(69, 176), new(63, 160), new(55, 102)];
    static readonly Vector2[] ArmL = [new(62, 75), new(50, 82), new(39, 128), new(34, 166), new(45, 168), new(52, 132), new(61, 104)];
    static readonly Vector2[] LegL = [new(70, 176), new(89, 176), new(87, 248), new(85, 280), new(72, 280), new(71, 248)];

    static Vector2[] Mirror(Vector2[] p) => p.Select(v => new Vector2(W - v.X, v.Y)).Reverse().ToArray();
    static readonly Vector2[] ArmR = Mirror(ArmL), LegR = Mirror(LegL);

    /// <summary>Where each place sits on the chart (one or two marks).</summary>
    static Vector2[] Marks(Spot s) => s switch
    {
        Spot.Head => [new(90, 26)],
        Spot.Eyes => [new(83, 39), new(97, 39)],
        Spot.Face => [new(90, 50)],
        Spot.Neck => [new(90, 67)],
        Spot.Chest => [new(90, 100)],
        Spot.Belly => [new(90, 142)],
        Spot.Back => [new(72, 84), new(108, 84)],
        Spot.Arms => [new(47, 118), new(133, 118)],
        Spot.Hands => [new(39, 174), new(141, 174)],
        Spot.Legs => [new(79, 226), new(101, 226)],
        Spot.Feet => [new(78, 288), new(102, 288)],
        Spot.Tail => [new(90, 184)],
        _ => [],
    };

    /// <summary>The plate's vellum, its darker edge, the iron-gall ink of its lines, and the red the pointed-at place is ringed in.</summary>
    static readonly Color Vellum = new("cdbb95"), VellumLight = new("e2d4b2"), VellumEdge = new("6b5432"),
        PlateInk = new("4a3522"), PlateHover = new("a8421e");

    public override void _Draw()
    {
        float k = Mathf.Min(Size.X / W, Size.Y / H);
        var origin = (Size - new Vector2(W, H) * k) / 2;
        Vector2 P(Vector2 v) => origin + v * k;
        Vector2[] Ps(Vector2[] v) => v.Select(P).ToArray();

        // The plate: a sheet of vellum, ruled twice at its edge, with a corner mark at each corner, as an anatomist's plate.
        var sheet = new Rect2(Vector2.One * 2, Size - Vector2.One * 4);
        DrawRect(new Rect2(sheet.Position + new Vector2(2, 3), sheet.Size), new Color(0, 0, 0, 0.45f));
        DrawRect(sheet, Vellum);
        for (int i = 0; i < 6; i++)   // the sheet darker toward its edges
            DrawRect(sheet.Grow(-i * 3), VellumEdge with { A = 0.07f }, false, 3);
        DrawRect(sheet.Grow(-7), PlateInk with { A = 0.7f }, false, 1.2f);
        DrawRect(sheet.Grow(-10), PlateInk with { A = 0.35f }, false, 1);
        foreach (var corner in new[] { sheet.Position + new Vector2(14, 14), new Vector2(sheet.End.X - 14, sheet.Position.Y + 14),
                     new Vector2(sheet.Position.X + 14, sheet.End.Y - 14), sheet.End - new Vector2(14, 14) })
        {
            DrawLine(corner - new Vector2(4, 0), corner + new Vector2(4, 0), PlateInk with { A = 0.6f }, 1, true);
            DrawLine(corner - new Vector2(0, 4), corner + new Vector2(0, 4), PlateInk with { A = 0.6f }, 1, true);
        }

        // A graft of the skin, flesh or bone tints the whole body; pointing at one inks the outline red-gold (red: taken).
        bool wholeWorn = _worn.Contains(Spot.Whole), wholeHover = _hover == Spot.Whole;
        var fill = wholeWorn ? Palette.Flesh with { A = 0.28f } : VellumLight with { A = 0.6f };
        var ink = wholeHover ? (_hoverTaken ? Palette.Danger : PlateHover) : PlateInk;
        float width = (wholeHover ? 2.2f : 1.4f) * Mathf.Max(1, k);

        // The body: limbs first, the torso over them, then the head; each part filled, then inked.
        foreach (var part in new[] { ArmL, ArmR, LegL, LegR, Torso })
        {
            var pts = Ps(part);
            DrawColoredPolygon(pts, fill);
            DrawPolyline([.. pts, pts[0]], ink, width, true);
        }
        DrawRect(new Rect2(P(new Vector2(84, 58)), new Vector2(12, 17) * k), fill);
        DrawCircle(P(new Vector2(90, 38)), 20 * k, fill);
        DrawArc(P(new Vector2(90, 38)), 20 * k, 0, Mathf.Tau, 48, ink, width, true);
        foreach (var hand in new[] { new Vector2(39, 174), new Vector2(141, 174) })
        {
            DrawCircle(P(hand), 7 * k, fill);
            DrawArc(P(hand), 7 * k, 0, Mathf.Tau, 24, ink, width, true);
        }
        foreach (var foot in new[] { new Vector2(78, 287), new Vector2(102, 287) })
            DrawLine(P(foot - new Vector2(8, 0)), P(foot + new Vector2(8, 0)), ink, width * 1.6f, true);

        // A few anatomist's lines: the midline and the ribs, faint.
        var faint = PlateInk with { A = 0.3f };
        DrawDashedLine(P(new Vector2(90, 76)), P(new Vector2(90, 172)), faint, Mathf.Max(1, k), 4 * k);
        for (int i = 0; i < 4; i++)
        {
            float y = 90 + i * 12;
            DrawArc(P(new Vector2(90, y - 10)), (26 - i * 2) * k, Mathf.Pi * 0.18f, Mathf.Pi * 0.82f, 16, faint, Mathf.Max(1, k), true);
        }

        // Grafts the body bears: a flesh mark with a dark stitch through it.
        foreach (var spot in _worn)
            foreach (var m in Marks(spot))
            {
                var c = P(m);
                DrawCircle(c, 6.5f * k, Palette.Flesh);
                DrawArc(c, 6.5f * k, 0, Mathf.Tau, 20, Palette.Flesh.Darkened(0.45f), Mathf.Max(1, k), true);
                DrawLine(c - new Vector2(4, 0) * k, c + new Vector2(4, 0) * k, Palette.Flesh.Darkened(0.55f), Mathf.Max(1, k * 0.9f), true);
            }

        // The graft the pointer is on: a ring where it would go.
        foreach (var m in Marks(_hover))
        {
            var ring = _hoverTaken ? Palette.Danger : PlateHover;
            DrawArc(P(m), 11 * k, 0, Mathf.Tau, 32, ring, 2f * Mathf.Max(1, k), true);
            DrawArc(P(m), 15 * k, 0, Mathf.Tau, 32, ring with { A = 0.3f }, Mathf.Max(1, k), true);
        }
    }
}
