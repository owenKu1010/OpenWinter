using Godot;

namespace OpenWinter.Client.UI.Kit;

/// <summary>
/// 地城石刻皮肤的窗框：程序画的九宫格（CEP／Project Q 没有界面贴图，也不用美术素材）。
/// 板岩底带低对比石纹、内凹斜面（左上受光、右下阴影＝刻进去的感觉）、铜绿细线，四角各一块铁件和两颗铆钉。
/// 中间一格平铺，石纹不会被拉伸；字区对比很低，不影响阅读。
/// </summary>
public static class StoneFrame
{
    const int Size = 128, Margin = 30;
    static ImageTexture? _texture;

    /// <summary>The stone window's nine-slice, with <paramref name="pad"/> extra space inside the frame.</summary>
    public static StyleBoxTexture Box(int pad = 0)
    {
        var box = new StyleBoxTexture
        {
            Texture = Texture,
            AxisStretchHorizontal = StyleBoxTexture.AxisStretchMode.Tile,
            AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Tile,
        };
        box.TextureMarginLeft = box.TextureMarginRight = box.TextureMarginTop = box.TextureMarginBottom = Margin;
        box.ContentMarginLeft = box.ContentMarginRight = box.ContentMarginTop = box.ContentMarginBottom = Math.Max(10, pad);
        return box;
    }

    static ImageTexture Texture => _texture ??= ImageTexture.CreateFromImage(Draw());

    static Image Draw()
    {
        var c = UiSkin.Stone.Window;
        var img = Image.CreateEmpty(Size, Size, false, Image.Format.Rgba8);
        var noise = new FastNoiseLite { Seed = 7, Frequency = 0.09f, FractalOctaves = 3, NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin };
        var cracks = new FastNoiseLite { Seed = 19, Frequency = 0.05f, NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance2Sub };
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                // Tileable grain: sample on a torus so the centre tile repeats without seams.
                float a = x / (float)Size * Mathf.Tau, b = y / (float)Size * Mathf.Tau;
                float n = noise.GetNoise3D(Mathf.Cos(a) * 14, Mathf.Sin(a) * 14, Mathf.Cos(b) * 14 + Mathf.Sin(b) * 9);
                float k = cracks.GetNoise3D(Mathf.Cos(a) * 30, Mathf.Sin(a) * 30, Mathf.Cos(b) * 30 + Mathf.Sin(b) * 17);
                var col = c.Bg1.Lightened(n * 0.06f);
                if (k < -0.92f) col = col.Darkened(0.12f);   // faint seams
                img.SetPixel(x, y, col);
            }

        // The bevel: an outer rim, then light on the top/left inner edge and shadow on the bottom/right.
        var rim = c.Bg0 with { A = 1 };
        var lit = c.Bg1.Lightened(0.16f);
        var shade = c.Bg1.Darkened(0.42f);
        for (int i = 0; i < Size; i++)
        {
            for (int t = 0; t < 3; t++)
            {
                img.SetPixel(i, t, rim); img.SetPixel(i, Size - 1 - t, rim);
                img.SetPixel(t, i, rim); img.SetPixel(Size - 1 - t, i, rim);
            }
            for (int t = 3; t < 6; t++)
            {
                img.SetPixel(i, t, lit); img.SetPixel(t, i, lit);
                img.SetPixel(i, Size - 1 - t, shade); img.SetPixel(Size - 1 - t, i, shade);
            }
            // The patina line inside the bevel.
            var line = c.Secondary with { A = 0.9f };
            int p = 9;
            if (i >= p && i < Size - p) { Blend(img, i, p, line); Blend(img, i, Size - 1 - p, line); Blend(img, p, i, line); Blend(img, Size - 1 - p, i, line); }
        }

        // Iron corner plates with two rivets each.
        var iron = new Color("3a3d42");
        var ironLit = new Color("5d6168");
        var ironDark = new Color("1d1f22");
        foreach (var (cx, cy) in new[] { (0, 0), (Size - 1, 0), (0, Size - 1), (Size - 1, Size - 1) })
        {
            int sx = cx == 0 ? 1 : -1, sy = cy == 0 ? 1 : -1;
            for (int dy = 0; dy < 22; dy++)
                for (int dx = 0; dx < 22; dx++)
                {
                    if (dx + dy > 30) continue;   // a cut corner, so the plate reads as a bracket
                    int x = cx + sx * dx, y = cy + sy * dy;
                    var col = dx == 0 || dy == 0 ? ironDark : dx + dy == 30 ? ironDark : (dx < 2 || dy < 2) ? ironLit : iron;
                    img.SetPixel(x, y, col);
                }
            Rivet(img, cx + sx * 7, cy + sy * 16, ironLit, ironDark);
            Rivet(img, cx + sx * 16, cy + sy * 7, ironLit, ironDark);
        }
        return img;
    }

    static void Rivet(Image img, int x, int y, Color lit, Color dark)
    {
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                if (dx * dx + dy * dy > 5) continue;
                img.SetPixel(x + dx, y + dy, dx + dy < 0 ? lit.Lightened(0.25f) : dx + dy > 1 ? dark : lit);
            }
    }

    static void Blend(Image img, int x, int y, Color c) => img.SetPixel(x, y, img.GetPixel(x, y).Blend(c));
}
