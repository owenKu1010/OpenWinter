using System.Text.RegularExpressions;
using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The rite card's art (the user, 12-04: "都太单调了 而且对话文字太多这样放好丑 再优化美化 独特一点 特色"):
/// each system's own seal drawn large beside the rite's name and faint behind the card — a binder's pact seal, incarnum's
/// soul flame, the nine disciplines' crossed blades, a portal, a shifter's claw marks, an invoker's eye in the flame, a
/// truename's rune, a shadow's eclipse. A vestige gets a seal of its own (drawn from its name, as each has its own sign),
/// a chakra is shown where it sits on a body; a long description is read as a codex: its name, its numbers as chips,
/// its parts under their own headings.
/// </summary>
public partial class DialogPanel
{
    /// <summary>A system's seal; <see cref="Seed"/> varies a binder's into one vestige's own.</summary>
    sealed partial class RiteSeal : Control
    {
        public string Kind = "";
        public RiteTheme Theme;
        public int Seed;
        public float Alpha = 1;
        bool _lit;
        public bool Lit { get => _lit; set { _lit = value; QueueRedraw(); } }

        public RiteSeal() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Draw()
        {
            var c = Size / 2;
            float r = Math.Min(Size.X, Size.Y) / 2 - 2;
            if (r <= 2) return;
            var main = Theme.Main with { A = Alpha * (_lit ? 1 : 0.85f) };
            var soft = Theme.Main with { A = Alpha * 0.35f };
            var ember = Theme.Ember with { A = Alpha * (_lit ? 1 : 0.8f) };
            float w = Math.Max(1, r / 22);
            if (Alpha >= 1) DrawCircle(c, r, Theme.Main with { A = _lit ? 0.16f : 0.07f });
            DrawArc(c, r, 0, Mathf.Tau, 64, main, 1.4f * w, true);
            DrawArc(c, r * 0.9f, 0, Mathf.Tau, 64, soft, w, true);
            Vector2 P(float angle, float radius) => c + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            switch (Kind)
            {
                case "binder":
                {
                    // A pact seal: a star of n points joined every k-th, small rings on some points, a bar through it.
                    var rng = new Random(Seed);
                    int n = 5 + rng.Next(4), k = n == 6 ? 1 : 2 + (n > 6 ? rng.Next(2) : 0);
                    float turn = (float)rng.NextDouble() * Mathf.Tau / n - Mathf.Pi / 2;
                    var pts = Enumerable.Range(0, n).Select(i => P(turn + i * Mathf.Tau / n, r * 0.72f)).ToArray();
                    for (int i = 0; i < n; i++) DrawLine(pts[i], pts[(i + k) % n], main, w * 1.2f, true);
                    for (int i = 0; i < n; i++) if (rng.Next(2) == 0) DrawArc(pts[i], r * 0.09f, 0, Mathf.Tau, 16, ember, w, true);
                    float bar = turn + Mathf.Pi / n * rng.Next(1, 3);
                    DrawLine(P(bar, r * 0.86f), P(bar + Mathf.Pi, r * 0.86f), soft, w, true);
                    DrawCircle(c, r * 0.08f, ember);
                    break;
                }
                case "incarnum":
                    // The soul's flame: three nested tongues, a bead of light at the heart.
                    foreach (float s in new[] { 1f, 0.7f, 0.42f })
                        DrawPolyline(Flame(c + new Vector2(0, r * 0.12f), r * 0.62f * s), s == 1 ? main : s > 0.5f ? soft with { A = Alpha * 0.7f } : ember, w * 1.3f, true);
                    DrawCircle(c + new Vector2(0, r * 0.22f), r * 0.1f, ember);
                    break;
                case "maneuver":
                    // The nine disciplines: nine notches round two crossed blades.
                    for (int i = 0; i < 9; i++) DrawLine(P(i * Mathf.Tau / 9 - Mathf.Pi / 2, r * 0.8f), P(i * Mathf.Tau / 9 - Mathf.Pi / 2, r * 0.9f), main, w * 1.5f, true);
                    foreach (float a in new[] { Mathf.Pi * 0.25f, Mathf.Pi * 0.75f })
                    {
                        var tip = P(a - Mathf.Pi, r * 0.66f);
                        var pommel = P(a, r * 0.66f);
                        DrawLine(tip, pommel, ember, w * 2.2f, true);
                        var guard = pommel.Lerp(tip, 0.25f);
                        var across = new Vector2(Mathf.Cos(a + Mathf.Pi / 2), Mathf.Sin(a + Mathf.Pi / 2)) * r * 0.16f;
                        DrawLine(guard - across, guard + across, main, w * 2f, true);
                    }
                    break;
                case "teleport":
                    // A portal: three arcs turning in, a point of arrival.
                    for (int i = 0; i < 3; i++)
                        DrawArc(c, r * (0.72f - i * 0.2f), i * 2.1f, i * 2.1f + Mathf.Pi * 1.3f, 24, i == 0 ? main : i == 1 ? soft with { A = Alpha * 0.8f } : ember, w * 1.6f, true);
                    DrawCircle(c, r * 0.1f, ember);
                    break;
                case "shift":
                    // Three claw marks raked across.
                    for (int i = -1; i <= 1; i++)
                    {
                        var pts = new Vector2[10];
                        for (int j = 0; j < 10; j++)
                        {
                            float t = j / 9f;
                            pts[j] = c + new Vector2(i * r * 0.28f + (t - 0.5f) * r * 0.5f, (t - 0.5f) * r * 1.3f) + new Vector2(Mathf.Sin(t * Mathf.Pi) * r * 0.1f, 0);
                        }
                        DrawPolyline(pts, i == 0 ? ember : main, w * (2.4f - Math.Abs(i) * 0.6f), true);
                    }
                    break;
                case "invocation":
                    // An eye in a flame.
                    DrawPolyline(Flame(c + new Vector2(0, r * 0.1f), r * 0.66f), main, w * 1.3f, true);
                    DrawArc(c + new Vector2(0, r * 0.18f), r * 0.24f, Mathf.Pi * 0.1f, Mathf.Pi * 0.9f, 12, ember, w * 1.2f, true);
                    DrawArc(c + new Vector2(0, r * 0.18f), r * 0.24f, Mathf.Pi * 1.1f, Mathf.Pi * 1.9f, 12, ember, w * 1.2f, true);
                    DrawCircle(c + new Vector2(0, r * 0.18f), r * 0.08f, ember);
                    break;
                case "utterance":
                    // A rune of the true speech: a stave with three branches.
                    DrawLine(c - new Vector2(0, r * 0.6f), c + new Vector2(0, r * 0.6f), ember, w * 2, true);
                    DrawLine(c - new Vector2(0, r * 0.4f), c + new Vector2(r * 0.35f, -r * 0.1f), main, w * 1.6f, true);
                    DrawLine(c - new Vector2(0, r * 0.05f), c + new Vector2(-r * 0.35f, r * 0.25f), main, w * 1.6f, true);
                    DrawLine(c + new Vector2(0, r * 0.3f), c + new Vector2(r * 0.35f, r * 0.6f), main, w * 1.6f, true);
                    break;
                case "mystery":
                    // An eclipse: the shadow's disc over the light's.
                    DrawCircle(c, r * 0.5f, ember with { A = Alpha * 0.85f });
                    DrawCircle(c + new Vector2(r * 0.18f, -r * 0.1f), r * 0.46f, Theme.Deep with { A = 1 });
                    DrawArc(c, r * 0.5f, 0, Mathf.Tau, 32, main, w, true);
                    break;
                case "divine":
                    // A sunburst: twelve rays, long and short by turns, round a holy disc.
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * Mathf.Tau / 12 - Mathf.Pi / 2;
                        DrawLine(P(a, r * 0.3f), P(a, r * (i % 2 == 0 ? 0.8f : 0.6f)), i % 2 == 0 ? main : soft with { A = Alpha * 0.8f }, w * (i % 2 == 0 ? 1.8f : 1.2f), true);
                    }
                    DrawCircle(c, r * 0.24f, ember);
                    DrawArc(c, r * 0.24f, 0, Mathf.Tau, 24, main, w, true);
                    break;
                case "psionic":
                    // A crystal: an elongated hexagon cut through, a mind's eye at its heart.
                    {
                        var hex = new[] { P(-Mathf.Pi / 2, r * 0.72f), c + new Vector2(r * 0.34f, -r * 0.3f), c + new Vector2(r * 0.34f, r * 0.3f), P(Mathf.Pi / 2, r * 0.72f), c + new Vector2(-r * 0.34f, r * 0.3f), c + new Vector2(-r * 0.34f, -r * 0.3f) };
                        DrawPolyline(hex.Append(hex[0]).ToArray(), main, w * 1.5f, true);
                        DrawLine(hex[0], hex[3], soft, w, true);
                        DrawLine(hex[5], hex[2], soft, w, true);
                        DrawLine(hex[1], hex[4], soft, w, true);
                        DrawCircle(c, r * 0.12f, ember);
                    }
                    break;
                case "exalted":
                    // A halo over two spread wings.
                    DrawArc(c - new Vector2(0, r * 0.42f), r * 0.26f, 0, Mathf.Tau, 24, ember, w * 1.6f, true);
                    foreach (int side in new[] { -1, 1 })
                        for (int f = 0; f < 4; f++)
                        {
                            var root = c + new Vector2(side * r * 0.08f, r * 0.05f);
                            float a = Mathf.Pi / 2 + side * (Mathf.Pi * 0.38f + f * 0.2f);
                            var tip = root + new Vector2(-Mathf.Cos(a), -Mathf.Sin(a)) * r * (0.7f - f * 0.1f) * new Vector2(1, 0.8f);
                            DrawLine(root, tip, f == 0 ? main : soft with { A = Alpha * (0.9f - f * 0.15f) }, w * (1.8f - f * 0.3f), true);
                        }
                    break;
                case "forsaker":
                    // A broken chain: two links pulled apart, a crack between.
                    DrawArc(c + new Vector2(-r * 0.34f, 0), r * 0.26f, Mathf.Pi * 0.25f, Mathf.Pi * 1.75f, 18, main, w * 1.8f, true);
                    DrawArc(c + new Vector2(r * 0.34f, 0), r * 0.26f, -Mathf.Pi * 0.75f, Mathf.Pi * 0.75f, 18, main, w * 1.8f, true);
                    DrawPolyline(new[] { c + new Vector2(-r * 0.04f, -r * 0.5f), c + new Vector2(r * 0.06f, -r * 0.18f), c + new Vector2(-r * 0.05f, r * 0.12f), c + new Vector2(r * 0.04f, r * 0.5f) }, ember, w * 1.4f, true);
                    break;
                case "heritage":
                    // A tree of the bloodline: a trunk, three branches, roots below.
                    DrawLine(c + new Vector2(0, r * 0.45f), c - new Vector2(0, r * 0.25f), ember, w * 2.2f, true);
                    foreach (int side in new[] { -1, 0, 1 })
                    {
                        var end = c + new Vector2(side * r * 0.42f, -r * (side == 0 ? 0.62f : 0.42f));
                        DrawLine(c - new Vector2(0, r * 0.1f), end, main, w * 1.5f, true);
                        DrawCircle(end, r * 0.09f, side == 0 ? ember : main);
                        DrawLine(c + new Vector2(0, r * 0.45f), c + new Vector2(side * r * 0.3f, r * 0.62f), soft, w * 1.2f, true);
                    }
                    break;
                case "factotum":
                    // A key over a cog: a little of every trade.
                    for (int i = 0; i < 8; i++) { float a = i * Mathf.Tau / 8; DrawLine(P(a, r * 0.5f), P(a, r * 0.66f), soft with { A = Alpha * 0.8f }, w * 3f, true); }
                    DrawArc(c, r * 0.5f, 0, Mathf.Tau, 32, main, w * 1.4f, true);
                    DrawArc(c + new Vector2(-r * 0.18f, -r * 0.18f), r * 0.16f, 0, Mathf.Tau, 18, ember, w * 1.6f, true);
                    DrawLine(c + new Vector2(-r * 0.06f, -r * 0.06f), c + new Vector2(r * 0.36f, r * 0.36f), ember, w * 1.8f, true);
                    DrawLine(c + new Vector2(r * 0.22f, r * 0.22f), c + new Vector2(r * 0.32f, r * 0.12f), ember, w * 1.6f, true);
                    DrawLine(c + new Vector2(r * 0.3f, r * 0.3f), c + new Vector2(r * 0.4f, r * 0.2f), ember, w * 1.6f, true);
                    break;
                case "options":
                    // A compass rose: the handbook points the way to every choice.
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.Tau / 8 - Mathf.Pi / 2, len = i % 2 == 0 ? r * 0.78f : r * 0.42f;
                        var tip = P(a, len);
                        var l = P(a - 0.32f, r * 0.16f); var rr = P(a + 0.32f, r * 0.16f);
                        DrawColoredPolygon(new[] { tip, l, c }, i % 2 == 0 ? main : main with { A = main.A * 0.6f });
                        DrawColoredPolygon(new[] { tip, c, rr }, i % 2 == 0 ? ember : ember with { A = ember.A * 0.6f });
                    }
                    DrawCircle(c, r * 0.1f, ember);
                    break;
                case "vampire":
                    // A drop of blood under two fangs.
                    foreach (int side in new[] { -1, 1 })
                        DrawColoredPolygon(new[] { c + new Vector2(side * r * 0.42f, -r * 0.42f), c + new Vector2(side * r * 0.14f, -r * 0.42f), c + new Vector2(side * r * 0.3f, -r * 0.02f) }, main);
                    DrawLine(c + new Vector2(-r * 0.55f, -r * 0.42f), c + new Vector2(r * 0.55f, -r * 0.42f), main, w * 1.4f, true);
                    DrawPolyline(Flame(c + new Vector2(0, r * 0.3f), r * 0.38f).Select(v => new Vector2(v.X, 2 * (c.Y + r * 0.3f) - v.Y)).ToArray(), ember, w * 1.4f, true);
                    break;
                case "arcane" or "spellbook":
                {
                    // An open spellbook: two pages bowed from the spine, lines of script, a four-pointed star risen over it.
                    var spine = c + new Vector2(0, r * 0.42f);
                    foreach (int side in new[] { -1, 1 })
                    {
                        var page = new Vector2[9];
                        for (int j = 0; j < 9; j++)
                        {
                            float t = j / 8f;
                            page[j] = spine + new Vector2(side * r * 0.62f * t, -r * 0.1f - Mathf.Sin(t * Mathf.Pi) * r * 0.12f + t * r * 0.04f);
                        }
                        DrawPolyline(page, main, w * 1.5f, true);
                        DrawLine(page[8], page[8] + new Vector2(0, -r * 0.34f), main, w * 1.3f, true);
                        DrawLine(spine, spine + new Vector2(0, -r * 0.34f), main, w * 1.3f, true);
                        for (int l = 0; l < 3; l++)
                        {
                            float y = -r * (0.2f + l * 0.07f) - r * 0.1f;
                            DrawLine(spine + new Vector2(side * r * 0.12f, y), spine + new Vector2(side * r * (0.5f - l * 0.06f), y), soft with { A = Alpha * 0.8f }, w, true);
                        }
                    }
                    var star = c - new Vector2(0, r * 0.32f);
                    float big = r * 0.3f, small = r * 0.08f;
                    var pts = new Vector2[8];
                    for (int i = 0; i < 8; i++) pts[i] = star + new Vector2(Mathf.Cos(i * Mathf.Pi / 4 - Mathf.Pi / 2), Mathf.Sin(i * Mathf.Pi / 4 - Mathf.Pi / 2)) * (i % 2 == 0 ? big : small);
                    DrawColoredPolygon(pts, ember);
                    break;
                }
                case "craft":
                {
                    // A hammer struck on an anvil, three sparks flying.
                    var face = c + new Vector2(-r * 0.5f, r * 0.12f);
                    DrawColoredPolygon(new[] { face, face + new Vector2(r * 1.0f, 0), face + new Vector2(r * 0.8f, r * 0.16f), face + new Vector2(r * 0.62f, r * 0.16f),
                        face + new Vector2(r * 0.62f, r * 0.42f), face + new Vector2(r * 0.38f, r * 0.42f), face + new Vector2(r * 0.38f, r * 0.16f), face + new Vector2(r * 0.16f, r * 0.16f) }, main);
                    var head = c + new Vector2(r * 0.08f, -r * 0.34f);
                    DrawLine(head + new Vector2(r * 0.08f, -r * 0.02f), head + new Vector2(r * 0.46f, -r * 0.38f), main, w * 2.2f, true);
                    DrawColoredPolygon(new[] { head + new Vector2(-r * 0.16f, -r * 0.08f), head + new Vector2(r * 0.04f, -r * 0.24f), head + new Vector2(r * 0.2f, -r * 0.04f), head + new Vector2(0, r * 0.12f) }, ember);
                    foreach (var (dx, dy) in new[] { (-0.3f, -0.12f), (-0.2f, -0.28f), (0.28f, -0.06f) })
                        DrawLine(c + new Vector2(dx * r * 0.6f, r * 0.02f), c + new Vector2(dx * r, dy * r), ember, w * 1.3f, true);
                    break;
                }
                case "choice":
                {
                    // One of many: a cut gem lit at the heart, six dim stones set round it.
                    for (int i = 0; i < 6; i++)
                        DrawArc(P(i * Mathf.Tau / 6 - Mathf.Pi / 2, r * 0.64f), r * 0.08f, 0, Mathf.Tau, 16, soft with { A = Alpha * 0.85f }, w * 1.2f, true);
                    float gw = r * 0.3f, top = r * 0.16f, bottom = r * 0.4f;
                    var crownL = c + new Vector2(-gw, -top * 0.2f); var crownR = c + new Vector2(gw, -top * 0.2f);
                    var tableL = c + new Vector2(-gw * 0.55f, -top * 1.4f); var tableR = c + new Vector2(gw * 0.55f, -top * 1.4f);
                    var culet = c + new Vector2(0, bottom);
                    DrawColoredPolygon(new[] { tableL, tableR, crownR, culet, crownL }, ember with { A = ember.A * 0.85f });
                    DrawPolyline(new[] { tableL, tableR, crownR, culet, crownL, tableL }, main, w * 1.3f, true);
                    DrawLine(crownL, crownR, main, w, true);
                    DrawLine(tableL, c + new Vector2(-gw * 0.2f, -top * 0.2f), main, w, true);
                    DrawLine(tableR, c + new Vector2(gw * 0.2f, -top * 0.2f), main, w, true);
                    DrawLine(c + new Vector2(-gw * 0.2f, -top * 0.2f), culet, main with { A = main.A * 0.6f }, w, true);
                    DrawLine(c + new Vector2(gw * 0.2f, -top * 0.2f), culet, main with { A = main.A * 0.6f }, w, true);
                    break;
                }
                default:
                    for (int i = 0; i < 12; i++) DrawLine(P(i * Mathf.Tau / 12, r * 0.6f), P(i * Mathf.Tau / 12, r * 0.78f), main, w, true);
                    DrawCircle(c, r * 0.14f, ember);
                    break;
            }
        }

        static Vector2[] Flame(Vector2 at, float h)
        {
            var pts = new Vector2[25];
            for (int i = 0; i < 25; i++)
            {
                float t = i / 24f * Mathf.Tau;
                // A teardrop pointing up: wide at the foot, drawn to a point at the top.
                float x = Mathf.Sin(t) * h * 0.5f * (1 - 0.55f * (1 - Mathf.Cos(t)) / 2);
                float y = -Mathf.Cos(t) * h * 0.6f;
                x *= 0.55f + 0.45f * (y > 0 ? 1 : 1 + y / (h * 0.6f));
                pts[i] = at + new Vector2(x, y + h * 0.1f);
            }
            return pts;
        }
    }

    /// <summary>
    /// An ability score as a choice (a Forsaker's, a Vow of Poverty's boost): its first character large in a ringed seal,
    /// each in a hue of its own — strength's red, dexterity's green, constitution's amber, intelligence's blue, wisdom's
    /// silver, charisma's violet.
    /// </summary>
    sealed partial class AbilityMark : Control
    {
        static readonly (string[] Names, string Glyph, Color Hue)[] Abilities =
        [
            (["力量", "Strength"], "力", new Color("d0563c")), (["敏捷", "Dexterity"], "敏", new Color("6fae5a")),
            (["体质", "Constitution"], "体", new Color("d99a3c")), (["智力", "Intelligence"], "智", new Color("4f9fe0")),
            (["感知", "Wisdom"], "感", new Color("b8c4cc")), (["魅力", "Charisma"], "魅", new Color("b073d8")),
        ];

        /// <summary>The ability a choice names (its words begin with the name), or -1.</summary>
        public static int Of(string text)
        {
            var t = NwnText.Strip(text).Trim();
            for (int i = 0; i < Abilities.Length; i++)
                if (Abilities[i].Names.Any(n => t.StartsWith(n, StringComparison.OrdinalIgnoreCase) && t.Length <= n.Length + 8)) return i;
            return -1;
        }

        public int Ability;
        public RiteTheme Theme;
        bool _lit;
        public bool Lit { get => _lit; set { _lit = value; QueueRedraw(); } }

        public AbilityMark() => MouseFilter = MouseFilterEnum.Ignore;

        public override void _Draw()
        {
            var c = Size / 2;
            float r = Math.Min(Size.X, Size.Y) / 2 - 2;
            if (r <= 4) return;
            var (_, glyph, hue) = Abilities[Ability];
            DrawCircle(c, r, hue with { A = _lit ? 0.3f : 0.14f });
            DrawArc(c, r, 0, Mathf.Tau, 48, hue with { A = _lit ? 1 : 0.8f }, 2, true);
            DrawArc(c, r * 0.84f, 0, Mathf.Tau, 48, Theme.Main with { A = 0.45f }, 1, true);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.Tau / 6 - Mathf.Pi / 2;
                var at = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 0.92f;
                DrawCircle(at, i == Ability ? r * 0.07f : r * 0.04f, i == Ability ? Theme.Ember : hue with { A = 0.6f });
            }
            var font = Fonts.DisplayBold;
            int size = (int)(r * 1.05f);
            var w = font.GetStringSize(glyph, HorizontalAlignment.Left, -1, size);
            DrawString(font, new Vector2(c.X - w.X / 2, c.Y + font.GetAscent(size) / 2 - size * 0.08f), glyph, HorizontalAlignment.Left, -1, size,
                _lit ? Theme.Ember : hue.Lightened(0.35f));
        }
    }

    /// <summary>A chakra where it sits on a body (incarnum's choices of a chakra), lit gold; a doubled one ringed twice.</summary>
    sealed partial class ChakraFigure : Control
    {
        public RiteTheme Theme;
        public string Chakra = "";
        bool _lit;
        public bool Lit { get => _lit; set { _lit = value; QueueRedraw(); } }

        public ChakraFigure() => MouseFilter = MouseFilterEnum.Ignore;

        public static bool Knows(string text) => Spot(text) != null || text.Contains("灵魂") || text.Contains("图腾");

        static Vector2? Spot(string t) =>
            t.Contains("头部") ? new(0, -0.92f) : t.Contains("额头") ? new(0, -0.74f) : t.Contains("颈部") ? new(0, -0.52f)
            : t.Contains("肩部") ? new(0.28f, -0.42f) : t.Contains("手臂") ? new(0.42f, -0.18f) : t.Contains("手部") ? new(0.5f, 0.08f)
            : t.Contains("心脏") ? new(0.06f, -0.28f) : t.Contains("腰部") ? new(0, 0.02f) : t.Contains("足部") ? new(0.2f, 0.9f) : null;

        public override void _Draw()
        {
            var c = Size / 2;
            float s = Math.Min(Size.X, Size.Y) / 2 - 2;
            var ink = Theme.Main with { A = _lit ? 0.95f : 0.6f };
            var glow = Theme.Ember;
            float w = Math.Max(1, s / 18);
            Vector2 P(float x, float y) => c + new Vector2(x, y) * s;
            // The body: head, spine, arms and legs, as a figure in a meditation's stance.
            DrawArc(P(0, -0.74f), s * 0.16f, 0, Mathf.Tau, 20, ink, w, true);
            DrawLine(P(0, -0.58f), P(0, 0.12f), ink, w, true);
            DrawPolyline([P(-0.5f, 0.08f), P(-0.42f, -0.18f), P(-0.28f, -0.42f), P(0.28f, -0.42f), P(0.42f, -0.18f), P(0.5f, 0.08f)], ink, w, true);
            DrawPolyline([P(-0.2f, 0.9f), P(-0.16f, 0.48f), P(0, 0.12f), P(0.16f, 0.48f), P(0.2f, 0.9f)], ink, w, true);
            bool twice = Chakra.Contains("双重");
            void Mark(Vector2 at)
            {
                DrawCircle(at, s * 0.22f, glow with { A = _lit ? 0.4f : 0.25f });
                DrawCircle(at, s * 0.12f, glow);
                if (twice) DrawArc(at, s * 0.28f, 0, Mathf.Tau, 20, glow, w * 1.3f, true);
            }
            if (Spot(Chakra) is { } spot)
            {
                Mark(P(spot.X, spot.Y));
                // A pair (shoulders, arms, hands, feet) is lit on both sides.
                if (spot.X > 0.1f && !Chakra.Contains("心脏")) Mark(P(-spot.X, spot.Y));
            }
            else if (Chakra.Contains("灵魂")) DrawArc(c, s * 0.98f, 0, Mathf.Tau, 40, glow, w * 1.6f, true);
            else if (Chakra.Contains("图腾")) { DrawArc(c, s * 0.98f, Mathf.Pi * 0.15f, Mathf.Pi * 0.85f, 20, glow, w * 1.6f, true); DrawCircle(P(0, 0.98f), s * 0.08f, glow); }
        }
    }

    static int SeedOf(string text) { unchecked { int h = 17; foreach (var ch in text) h = h * 31 + ch; return h; } }

    // ── the codex ────────────────────────────────────────────────────────────────────────────────────────────────

    static readonly Regex StatLine = new(@"^([^：:]{1,8})[：:]\s*([^：:。，,]{1,14})$");
    static readonly Regex HeadLine = new(@"^([^：:。，,]{1,10})[：:]\s*(.*)$");

    /// <summary>A long line read as a codex; false (nothing added) when the text is short enough to stand as it is.</summary>
    static bool IsLong(string text) => text.Length > 180 || text.Count(ch => ch == '\n') > 6;

    /// <summary>
    /// A long description as a codex in <paramref name="into"/>: the opening line small, the name large in the system's
    /// colour, short "key：value" lines as chips, "heading：" lines as headings over their paragraphs, the closing question in
    /// the ember colour.
    /// </summary>
    void BuildCodex(string text, RiteTheme theme, VBoxContainer into)
    {
        var lines = text.Replace("\r", "").Split('\n').Select(l => l.Trim()).ToList();
        string question = "";
        if (lines.LastOrDefault(l => l.Length > 0) is { } last && (last.EndsWith('？') || last.EndsWith('?')) && last.Length <= 20)
        {
            question = last;
            lines.RemoveAt(lines.LastIndexOf(last));
        }
        HFlowContainer? chips = null;
        RichTextLabel? para = null;
        bool named = false;
        int i = 0;
        // The opening ("你选择了：") as a caption, the line after it (a short one) as the name.
        while (i < lines.Count && lines[i].Length == 0) i++;
        if (i < lines.Count && (lines[i].EndsWith('：') || lines[i].EndsWith(':')) && lines[i].Length <= 12)
        {
            into.AddChild(Ui.Text(lines[i].TrimEnd('：', ':'), Ui.TextStyle.Caption, theme.Main, 12));
            i++;
            while (i < lines.Count && lines[i].Length == 0) i++;
            if (i < lines.Count && lines[i].Length <= 24)
            {
                // The name beside its own mark (a vestige's seal is the one its card in the list had).
                var row = Ui.HBox(12);
                var mark = Glyph(lines[i], theme, 52);
                if (mark is RiteSeal seal) seal.Lit = true; else if (mark is ChakraFigure fig) fig.Lit = true;
                row.AddChild(mark);
                var name = Ui.Text(lines[i], Ui.TextStyle.Heading, theme.Ember, 26);
                name.AddThemeFontOverride("font", Fonts.DisplayBold);
                name.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(name);
                into.AddChild(row);
                named = true;
                i++;
            }
        }
        if (named) into.AddChild(new Divider { Fade = Divider.FadeMode.End, Color = theme.Main with { A = 0.4f }, CustomMinimumSize = new Vector2(0, 1) });
        for (; i < lines.Count; i++)
        {
            string line = lines[i];
            if (line.Length == 0) { para = null; continue; }
            if (StatLine.Match(line) is { Success: true } stat)
            {
                if (chips == null)
                {
                    chips = new HFlowContainer();
                    chips.AddThemeConstantOverride("h_separation", 6);
                    chips.AddThemeConstantOverride("v_separation", 6);
                    into.AddChild(chips);
                }
                chips.AddChild(StatChip(stat.Groups[1].Value, stat.Groups[2].Value, theme));
                para = null;
                continue;
            }
            if (HeadLine.Match(line) is { Success: true } head)
            {
                var h = Ui.HBox(6);
                h.AddChild(new RiteSeal { Kind = "", Theme = theme, CustomMinimumSize = new Vector2(12, 12), SizeFlagsVertical = SizeFlags.ShrinkCenter, Alpha = 0.9f });
                var label = Ui.Text(head.Groups[1].Value, Ui.TextStyle.Strong, theme.Main.Lightened(0.2f), 15);
                label.AddThemeFontOverride("font", Fonts.DisplayBold);
                h.AddChild(label);
                into.AddChild(Ui.Pad(h, 0, 6, 0, 0));
                para = null;
                if (head.Groups[2].Value.Length == 0) continue;
                line = head.Groups[2].Value;
            }
            if (para == null)
            {
                para = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Pass, SelectionEnabled = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                ReadingFonts(para, 15);
                para.AddThemeColorOverride("default_color", Palette.TextSecondary);
                into.AddChild(para);
                para.Text = Markup(line);
            }
            else para.Text += "\n" + Markup(line);
        }
        if (question.Length > 0)
        {
            var q = Ui.Text(question, Ui.TextStyle.Strong, theme.Ember, 16);
            into.AddChild(Ui.Pad(q, 0, 8, 0, 0));
        }
    }

    /// <summary>A number of the codex: its name small over its value large, in a framed chip.</summary>
    static Control StatChip(string key, string value, RiteTheme theme)
    {
        var chip = new PanelContainer();
        chip.AddThemeStyleboxOverride("panel", Styles.Box(theme.Main with { A = 0.1f }, 3, theme.Main with { A = 0.4f }, 1, 10, 4));
        var box = Ui.VBox(0);
        chip.AddChild(box);
        box.AddChild(Ui.Text(key, Ui.TextStyle.Caption, Palette.TextMuted, 11));
        var v = Ui.Text(value, Ui.TextStyle.Strong, theme.Ember, 17);
        v.AddThemeFontOverride("font", Fonts.DisplayBold);
        box.AddChild(v);
        return chip;
    }

    /// <summary>The card's backdrop: the system's seal drawn large and faint in its right half.</summary>
    sealed partial class RiteBackdrop : Control
    {
        public RiteSeal Seal = new() { Alpha = 0.07f };

        public RiteBackdrop()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            ClipContents = true;
            AddChild(Seal);
            Resized += Place;
        }

        void Place()
        {
            float d = Math.Min(Size.Y * 1.1f, 520);
            Seal.Size = new Vector2(d, d);
            Seal.Position = new Vector2(Size.X - d * 0.72f, -d * 0.18f);
            Seal.QueueRedraw();
        }
    }

    // ── the circle ───────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A short menu as a ritual circle (the user, 12-04: a few choices need no big panel, or should be more special): the
    /// system's seal in the middle, a ring through the choices, each choice a medallion on the ring — its mark and its words.
    /// </summary>
    Control RiteCircle(List<(int Index, string Text)> cards, RiteTheme theme)
    {
        const float Ring = 150, MedalW = 118, MedalH = 104;
        // As tall as its lowest medallion reaches: the centre sits a ring below the top one, the lowest hangs its words below.
        float lowest = cards.Count == 2 ? 0 : Enumerable.Range(0, cards.Count).Max(i => Mathf.Sin(-Mathf.Pi / 2 + i * Mathf.Tau / cards.Count));
        var circle = new CircleBoard { Theme = theme, Ring = Ring, CustomMinimumSize = new Vector2(Ring * 2 + MedalW + 8, Math.Max(46 + Ring + 70, 46 + Ring + Ring * lowest + 84)), SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        var heart = new RiteSeal { Kind = _riteKind, Theme = theme, Seed = SeedOf(_riteTitle), CustomMinimumSize = new Vector2(112, 112), Size = new Vector2(112, 112) };
        circle.AddChild(heart);
        circle.Heart = heart;
        foreach (var (index, text) in cards)
        {
            var medal = Medallion(index, text, theme, MedalW);
            medal.Size = new Vector2(MedalW, MedalH);
            circle.AddChild(medal);
            circle.Medals.Add(medal);
            medal.MouseEntered += () => { circle.Pointed = circle.Medals.IndexOf(medal); circle.QueueRedraw(); heart.Lit = true; };
            medal.MouseExited += () => { circle.Pointed = -1; circle.QueueRedraw(); heart.Lit = false; };
        }
        return circle;
    }

    /// <summary>A choice on the circle: its mark in a ring, its words under, lit in the ember colour when pointed at.</summary>
    Control Medallion(int index, string text, RiteTheme theme, float width)
    {
        var medal = new VBoxContainer { MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand };
        medal.AddThemeConstantOverride("separation", 4);
        Control mark = SpellIcon(index) == null && AbilityMark.Of(text) >= 0 || SpellIcon(index) == null && _riteKind is "binder" or "maneuver" or "teleport" or "shift" or "divine" or "psionic" or "exalted" or "forsaker" or "heritage" or "factotum" or "vampire" or "arcane" or "choice" or "spellbook" or "craft" && IconOf(text) == "aura"
            ? Glyph(text, theme, 58)
            : new RuneSigilBox(IconOf(text), theme, SpellIcon(index));
        mark.CustomMinimumSize = new Vector2(58, 58);
        mark.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        medal.AddChild(mark);
        var label = Ui.Text(text, Ui.TextStyle.Body, Palette.Text, 14);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.AutowrapMode = TextServer.AutowrapMode.Arbitrary;
        label.CustomMinimumSize = new Vector2(width, 0);
        label.MouseFilter = MouseFilterEnum.Ignore;
        medal.AddChild(label);
        medal.MouseEntered += () => { label.AddThemeColorOverride("font_color", theme.Ember); LightAny(mark, true); };
        medal.MouseExited += () => { label.AddThemeColorOverride("font_color", Palette.Text); LightAny(mark, false); };
        medal.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && RiteSettled) Reply?.Invoke(index); };
        return medal;
    }

    /// <summary>The board of the circle: the ring and its spokes drawn, the seal and the medallions placed on it.</summary>
    sealed partial class CircleBoard : Control
    {
        public RiteTheme Theme;
        public float Ring;
        public Control? Heart;
        public readonly List<Control> Medals = new();
        public int Pointed = -1;

        public CircleBoard()
        {
            MouseFilter = MouseFilterEnum.Pass;
            Resized += Place;
            Ready += () => Callable.From(Place).CallDeferred();
        }

        Vector2 Centre => new(Size.X / 2, Ring + 46);

        Vector2 At(int i) => Centre + new Vector2(Mathf.Cos(Angle(i)), Mathf.Sin(Angle(i))) * Ring;

        // The first choice at the top, the rest round clockwise; two face each other across the seal.
        float Angle(int i) => Medals.Count == 2 ? Mathf.Pi * i : -Mathf.Pi / 2 + i * Mathf.Tau / Medals.Count;

        void Place()
        {
            if (Heart != null) Heart.Position = Centre - Heart.Size / 2;
            for (int i = 0; i < Medals.Count; i++)
                Medals[i].Position = At(i) - new Vector2(Medals[i].Size.X / 2, 30);   // the mark's middle on the ring
            QueueRedraw();
        }

        public override void _Draw()
        {
            var c = Centre;
            DrawArc(c, Ring, 0, Mathf.Tau, 96, Theme.Main with { A = 0.35f }, 1.5f, true);
            DrawArc(c, Ring - 8, 0, Mathf.Tau, 96, Theme.Main with { A = 0.15f }, 1, true);
            for (int i = 0; i < 48; i++)
            {
                float a = i * Mathf.Tau / 48;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                DrawLine(c + d * (Ring - 8), c + d * (Ring - (i % 4 == 0 ? 16 : 12)), Theme.Main with { A = 0.3f }, 1, true);
            }
            for (int i = 0; i < Medals.Count; i++)
            {
                var d = (At(i) - c).Normalized();
                bool lit = i == Pointed;
                DrawLine(c + d * 60, c + d * (Ring - 32), lit ? Theme.Ember : Theme.Main with { A = 0.25f }, lit ? 2 : 1, true);
                if (lit) DrawCircle(At(i), 34, Theme.Main with { A = 0.14f });
            }
        }
    }

    /// <summary>The kit icon or a spell's own icon in the system's ring, as a medallion's mark.</summary>
    sealed partial class RuneSigilBox : Control
    {
        readonly string _icon;
        readonly RiteTheme _theme;
        readonly Texture2D? _picture;
        public bool Lit;

        public RuneSigilBox(string icon, RiteTheme theme, Texture2D? picture)
        {
            _icon = icon; _theme = theme; _picture = picture;
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Draw()
        {
            var c = Size / 2;
            float r = Math.Min(Size.X, Size.Y) / 2 - 2;
            DrawCircle(c, r, _theme.Deep with { A = 0.9f });
            DrawCircle(c, r, _theme.Main with { A = Lit ? 0.22f : 0.08f });
            DrawArc(c, r, 0, Mathf.Tau, 40, _theme.Main with { A = 0.85f }, 1.5f, true);
            DrawArc(c, r * 0.8f, 0, Mathf.Tau, 32, _theme.Main with { A = 0.35f }, 1, true);
            if (_picture != null)
            {
                float d = r * 1.3f;
                DrawTextureRect(_picture, new Rect2(c - new Vector2(d, d) / 2, new Vector2(d, d)), false, Lit ? Colors.White : new Color(1, 1, 1, 0.88f));
            }
            else if (Icons.Get(_icon, 28) is { } tex)
                DrawTextureRect(tex, new Rect2(c - tex.GetSize() / 2, tex.GetSize()), false, Lit ? Colors.White : _theme.Ember);
        }
    }

    static void LightAny(Control mark, bool on)
    {
        if (mark is RuneSigilBox b) { b.Lit = on; b.QueueRedraw(); }
        else if (mark is RuneSigil r) Light(r, on);
        else SetLit(mark, on);
    }
}
