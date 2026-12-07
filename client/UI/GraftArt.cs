using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// The graft panel's look by kind (the user, 12-04: "构装体的界面感觉可以再提升美化 独特美术?" "移植体优化更好"): each kind of
/// graft has its own hue from what it is made of (an illithid's violet, an aboleth's sea green, silthilar amber chitin, a
/// fiend's ember, an undead's bone, a yuan-ti's emerald, a dragon's scale red) and a drawn emblem. A construct graft (Faith of
/// Eberron) is the odd one out: brass and adamantine, its card riveted like a plate and its emblem a cog.
/// </summary>
public static partial class GraftArt
{
    public enum Kind { None, Illithid, Aboleth, Silthilar, Beholder, Fiendish, Undead, YuanTi, Draconic, Construct }

    public readonly record struct Theme(Color Main, Color Deep, Kind Of)
    {
        public bool Metal => Of == Kind.Construct;
    }

    public static Kind KindOf(string label)
    {
        string k = label.Trim().ToUpperInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
        if (k.Contains("ILLITHID") || k.Contains("MINDFLAYER")) return Kind.Illithid;
        if (k.Contains("ABOLETH")) return Kind.Aboleth;
        if (k.Contains("SILTHILAR")) return Kind.Silthilar;
        if (k.Contains("BEHOLDER")) return Kind.Beholder;
        if (k.Contains("FIEND")) return Kind.Fiendish;
        if (k.Contains("UNDEAD")) return Kind.Undead;
        if (k.Contains("YUANTI")) return Kind.YuanTi;
        if (k.Contains("DRAGON") || k.Contains("DRACONIC")) return Kind.Draconic;
        if (k.Contains("CONSTRUCT")) return Kind.Construct;
        return Kind.None;
    }

    public static Theme Of(string label) => KindOf(label) switch
    {
        Kind.Illithid => new(new Color("b48ad8"), new Color("1d1426"), Kind.Illithid),
        Kind.Aboleth => new(new Color("5fb8a6"), new Color("0f1f1d"), Kind.Aboleth),
        Kind.Silthilar => new(new Color("d9a24c"), new Color("221a0e"), Kind.Silthilar),
        Kind.Beholder => new(new Color("d96a86"), new Color("251119"), Kind.Beholder),
        Kind.Fiendish => new(new Color("e0613e"), new Color("27100b"), Kind.Fiendish),
        Kind.Undead => new(new Color("c9c1a8"), new Color("1b1a16"), Kind.Undead),
        Kind.YuanTi => new(new Color("7cc36b"), new Color("13200f"), Kind.YuanTi),
        Kind.Draconic => new(new Color("d4553f"), new Color("24100c"), Kind.Draconic),
        Kind.Construct => new(new Color("c9a063"), new Color("1a1714"), Kind.Construct),
        _ => new(Palette.Flesh, new Color("1e1416"), Kind.None),
    };

    /// <summary>A graft's card: a dark plate in its kind's colour, a stripe down the left; a construct's plate is riveted metal.</summary>
    public static PanelContainer Card(Theme t, bool dim)
    {
        var card = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Pass, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var bg = t.Deep.Lerp(Palette.Bg2, 0.35f) with { A = dim ? 0.55f : 0.92f };
        var box = Styles.Box(bg, 6, t.Main with { A = dim ? 0.18f : 0.32f }, 1, 12, 9);
        box.BorderWidthLeft = t.Metal ? 7 : 4;
        box.BorderColor = t.Main with { A = dim ? 0.3f : 0.55f };
        if (t.Metal)
        {
            // Brushed metal: the plate lighter at the top, a cooler steel at the foot.
            box.BgColor = new Color("2a2621") with { A = dim ? 0.6f : 0.95f };
            box.BorderColor = t.Main with { A = dim ? 0.35f : 0.7f };
        }
        card.AddThemeStyleboxOverride("panel", box);
        if (t.Metal) card.AddChild(new Rivets { Colour = t.Main, Dim = dim });
        return card;
    }

    /// <summary>A construct card's rivets: a row down the left band and one at each right corner, over the plate.</summary>
    public partial class Rivets : Control
    {
        public Color Colour;
        public bool Dim;

        public Rivets()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            SetAnchorsPreset(LayoutPreset.FullRect);
        }

        public override void _Ready() => GetParent<Control>().Resized += QueueRedraw;

        public override void _Draw()
        {
            // The container lays this child inside its padding: reach back out to the card's edge.
            var card = GetParent<Control>();
            var offset = -Position;
            float h = card.Size.Y, w = card.Size.X;
            var head = Colour.Lightened(0.25f) with { A = Dim ? 0.45f : 0.95f };
            var shade = new Color(0, 0, 0, Dim ? 0.3f : 0.55f);
            void Rivet(Vector2 at)
            {
                DrawCircle(offset + at + new Vector2(0.8f, 1), 2.6f, shade);
                DrawCircle(offset + at, 2.4f, head);
                DrawCircle(offset + at - new Vector2(0.7f, 0.7f), 0.9f, Colors.White with { A = Dim ? 0.2f : 0.55f });
            }
            for (float y = 10; y < h - 6; y += 18) Rivet(new Vector2(3.5f, y));
            Rivet(new Vector2(w - 8, 8));
            Rivet(new Vector2(w - 8, h - 8));
        }
    }

    /// <summary>A kind's emblem in a round socket: what the graft is made from, drawn in its colour.</summary>
    public partial class Emblem : Control
    {
        public Theme Theme;
        public bool Dim;

        public Emblem(Theme theme, bool dim, float size = 44)
        {
            Theme = theme;
            Dim = dim;
            CustomMinimumSize = new Vector2(size, size);
            MouseFilter = MouseFilterEnum.Ignore;
            SizeFlagsVertical = SizeFlags.ShrinkCenter;
        }

        public override void _Draw()
        {
            var c = Size / 2;
            float r = Mathf.Min(Size.X, Size.Y) / 2 - 1.5f;
            var ink = Theme.Main with { A = Dim ? 0.5f : 1f };
            var soft = Theme.Main with { A = Dim ? 0.2f : 0.38f };
            DrawCircle(c, r, Theme.Deep.Lightened(0.06f));
            DrawArc(c, r, 0, Mathf.Tau, 48, ink, 1.6f, true);
            float s = r * 0.62f;
            switch (Theme.Of)
            {
                case Kind.Illithid:
                    // Four tentacles curling down from a crown.
                    DrawArc(c - new Vector2(0, s * 0.35f), s * 0.55f, Mathf.Pi, Mathf.Tau, 20, ink, 1.6f, true);
                    for (int i = 0; i < 4; i++)
                    {
                        float x = -s * 0.45f + i * s * 0.3f;
                        var pts = new Vector2[8];
                        for (int j = 0; j < 8; j++)
                        {
                            float t = j / 7f;
                            pts[j] = c + new Vector2(x + Mathf.Sin(t * 3.4f + i) * s * 0.12f, -s * 0.3f + t * s * 1.15f);
                        }
                        DrawPolyline(pts, ink, 1.4f, true);
                    }
                    break;
                case Kind.Aboleth:
                    // Three eyes stacked, as an aboleth's.
                    for (int i = 0; i < 3; i++)
                    {
                        var e = c + new Vector2(0, (i - 1) * s * 0.55f);
                        DrawArc(e, s * 0.36f, Mathf.Pi * 0.15f, Mathf.Pi * 0.85f, 12, ink, 1.4f, true);
                        DrawArc(e, s * 0.36f, Mathf.Pi * 1.15f, Mathf.Pi * 1.85f, 12, ink, 1.4f, true);
                        DrawCircle(e, s * 0.1f, ink);
                    }
                    break;
                case Kind.Silthilar:
                    // A hexagon of chitin with a cell inside.
                    foreach (float rr in new[] { s, s * 0.5f })
                    {
                        var hex = new Vector2[7];
                        for (int i = 0; i < 7; i++) hex[i] = c + new Vector2(Mathf.Cos(i * Mathf.Tau / 6), Mathf.Sin(i * Mathf.Tau / 6)) * rr;
                        DrawPolyline(hex, rr == s ? ink : soft, 1.5f, true);
                    }
                    break;
                case Kind.Beholder:
                    // A great eye with stalks above it.
                    DrawCircle(c + new Vector2(0, s * 0.2f), s * 0.55f, soft);
                    DrawArc(c + new Vector2(0, s * 0.2f), s * 0.55f, 0, Mathf.Tau, 24, ink, 1.4f, true);
                    DrawCircle(c + new Vector2(0, s * 0.2f), s * 0.18f, ink);
                    for (int i = -2; i <= 2; i++)
                    {
                        var root = c + new Vector2(i * s * 0.2f, -s * 0.3f);
                        var tip = c + new Vector2(i * s * 0.38f, -s * 0.95f);
                        DrawLine(root, tip, ink, 1.2f, true);
                        DrawCircle(tip, s * 0.08f, ink);
                    }
                    break;
                case Kind.Fiendish:
                    // Two horns over a flame.
                    DrawArc(c + new Vector2(-s * 0.55f, -s * 0.05f), s * 0.55f, -Mathf.Pi * 0.5f, 0, 12, ink, 1.6f, true);
                    DrawArc(c + new Vector2(s * 0.55f, -s * 0.05f), s * 0.55f, Mathf.Pi, Mathf.Pi * 1.5f, 12, ink, 1.6f, true);
                    DrawColoredPolygon([c + new Vector2(0, -s * 0.2f), c + new Vector2(s * 0.3f, s * 0.6f), c + new Vector2(0, s * 0.85f), c + new Vector2(-s * 0.3f, s * 0.6f)], soft);
                    DrawPolyline([c + new Vector2(0, -s * 0.2f), c + new Vector2(s * 0.3f, s * 0.6f), c + new Vector2(0, s * 0.85f), c + new Vector2(-s * 0.3f, s * 0.6f), c + new Vector2(0, -s * 0.2f)], ink, 1.3f, true);
                    break;
                case Kind.Undead:
                    // A bone crossed with another.
                    foreach (float a in new[] { Mathf.Pi * 0.25f, -Mathf.Pi * 0.25f })
                    {
                        var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * s * 0.8f;
                        DrawLine(c - d, c + d, ink, 2.2f, true);
                        foreach (var end in new[] { c - d, c + d }) DrawCircle(end, s * 0.14f, ink);
                    }
                    break;
                case Kind.YuanTi:
                {
                    // A serpent in an S.
                    var pts = new Vector2[16];
                    for (int i = 0; i < 16; i++)
                    {
                        float t = i / 15f;
                        pts[i] = c + new Vector2(Mathf.Sin(t * Mathf.Tau) * s * 0.5f, (t - 0.5f) * s * 1.7f);
                    }
                    DrawPolyline(pts, ink, 2f, true);
                    DrawCircle(pts[0], s * 0.15f, ink);
                    break;
                }
                case Kind.Draconic:
                    // Three scales, overlapping.
                    for (int i = 0; i < 3; i++)
                    {
                        var at = c + new Vector2((i - 1) * s * 0.5f, (i == 1 ? -0.25f : 0.15f) * s);
                        DrawArc(at, s * 0.42f, 0, Mathf.Pi, 12, ink, 1.5f, true);
                    }
                    DrawArc(c + new Vector2(0, s * 0.55f), s * 0.42f, 0, Mathf.Pi, 12, soft, 1.5f, true);
                    break;
                case Kind.Construct:
                {
                    // A cog: ten teeth around a hub with a bolt.
                    var teeth = new List<Vector2>();
                    for (int i = 0; i < 40; i++)
                    {
                        float a = i * Mathf.Tau / 40;
                        float rr = (i / 2) % 2 == 0 ? s : s * 0.78f;
                        teeth.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rr);
                    }
                    DrawColoredPolygon(teeth.ToArray(), soft);
                    teeth.Add(teeth[0]);
                    DrawPolyline(teeth.ToArray(), ink, 1.4f, true);
                    DrawCircle(c, s * 0.38f, Theme.Deep.Lightened(0.1f));
                    DrawArc(c, s * 0.38f, 0, Mathf.Tau, 24, ink, 1.4f, true);
                    DrawCircle(c, s * 0.13f, ink);
                    break;
                }
                default:
                    // A stitched seam.
                    DrawLine(c - new Vector2(s * 0.8f, 0), c + new Vector2(s * 0.8f, 0), ink, 1.6f, true);
                    for (int i = -2; i <= 2; i++) DrawLine(c + new Vector2(i * s * 0.32f, -s * 0.25f), c + new Vector2(i * s * 0.32f, s * 0.25f), ink, 1.3f, true);
                    break;
            }
        }
    }
}
