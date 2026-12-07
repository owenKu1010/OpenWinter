using Godot;

namespace OpenWinter.Client.UI.Kit;

/// <summary>Style boxes for the kit's surfaces, and the frosted-glass material panels draw with.</summary>
public static class Styles
{
    /// <summary>Panels blur what's behind them (Options → Interface can turn it off).</summary>
    public static bool GlassEnabled = true;

    /// <summary>The window's double-line frame as a nine-slice, for rows and panels that should match it.</summary>
    public static StyleBox NwnFrameBox(int padX = 14, int padY = 6, Color? modulate = null)
    {
        // 手册、石刻皮肤不用原版金框：一道细线框（同皮肤的卡片线）。
        if (!UiSkin.Active.FrameArt) return Box(Colors.Transparent, Palette.RadiusSmall, Palette.LineStrong, 1, padX, padY);
        // 双线金框（OpenDragonUI 皮肤）：ui/icons/nwnframe.png；皮肤没提供时退回 Windows 的单线框 nwnframe1
        var box = new StyleBoxTexture
        {
            Texture = Icons.Get("nwnframe", 256) ?? Icons.Get("nwnframe1", 256),
        };
        box.TextureMarginLeft = box.TextureMarginRight = 12;
        box.TextureMarginTop = box.TextureMarginBottom = 12;
        box.ContentMarginLeft = box.ContentMarginRight = padX;
        box.ContentMarginTop = box.ContentMarginBottom = padY;
        box.ModulateColor = modulate ?? new Color(0.80f, 0.68f, 0.42f);
        return box;
    }

    /// <summary>Gives a button the original's double-line frame (gold for primary, dark for secondary).</summary>
    public static void NwnButtonFrame(Button b, bool primary)
    {
        // 手册、石刻皮肤：按钮照主题（主按钮＝强调色），不套原版金框和浅色字。
        if (!UiSkin.Active.FrameArt) { b.ThemeTypeVariation = primary ? "PrimaryButton" : ""; return; }
        string tex = primary ? "btnframe_black" : "btnframe_dark";
        string texHover = tex + "_hover";
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
        {
            bool lit = state is "hover" or "pressed" or "hover_pressed" or "focus";
            var box = new StyleBoxTexture { Texture = Icons.Get(lit ? texHover : tex, 128) };
            box.TextureMarginLeft = box.TextureMarginRight = box.TextureMarginTop = box.TextureMarginBottom = 10;
            box.ContentMarginLeft = box.ContentMarginRight = 18;
            box.ContentMarginTop = box.ContentMarginBottom = 6;
            if (state is "hover" or "hover_pressed") box.ModulateColor = new Color(1.18f, 1.18f, 1.12f);
            else if (state == "pressed") box.ModulateColor = new Color(0.88f, 0.88f, 0.84f);
            else if (state == "disabled") box.ModulateColor = new Color(0.62f, 0.62f, 0.60f, 0.65f);
            b.AddThemeStyleboxOverride(state, box);
        }
        // 主按钮常态黑底浅金字，悬停/按下变金底深字；次按钮一直浅字
        var textIdle = new Color(0.93f, 0.88f, 0.76f);
        var textLit = primary ? new Color(0.14f, 0.11f, 0.06f) : new Color(0.93f, 0.88f, 0.76f);
        b.AddThemeColorOverride("font_color", textIdle);
        b.AddThemeColorOverride("font_hover_color", textLit);
        b.AddThemeColorOverride("font_pressed_color", textLit);
        b.AddThemeColorOverride("font_focus_color", textLit);
        b.AddThemeColorOverride("font_disabled_color", new Color(textIdle.R, textIdle.G, textIdle.B, 0.55f));
    }

    public static StyleBoxFlat Box(Color bg, int radius = Palette.Radius, Color? border = null, int borderWidth = 1, int padX = 12, int padY = -1,
        int shadow = 0, float shadowAlpha = 0.45f)
    {
        var s = new StyleBoxFlat
        {
            BgColor = bg, BorderColor = border ?? Colors.Transparent, AntiAliasing = true,
            ContentMarginLeft = padX, ContentMarginRight = padX, ContentMarginTop = padY < 0 ? padX : padY, ContentMarginBottom = padY < 0 ? padX : padY,
        };
        if (border != null) s.SetBorderWidthAll(borderWidth);
        s.SetCornerRadiusAll(UiSkin.Active.Radius(radius));
        if (UiSkin.Active.CornerDetail > 0) s.CornerDetail = UiSkin.Active.CornerDetail;
        if (shadow > 0)
        {
            s.ShadowColor = new Color(0, 0, 0, shadowAlpha);
            s.ShadowSize = shadow;
            s.ShadowOffset = new Vector2(0, shadow / 3f);
        }
        return s;
    }

    /// <summary>
    /// A window or floating panel: the original's double-line gold frame when the skin provides it
    /// (<c>ui/icons/nwnframe.png</c>), otherwise the dark glass window.
    /// </summary>
    public static StyleBox Window(int pad = 0)
    {
        if (HasFrameArt) return NwnFrameBox(padX: Math.Max(18, pad), padY: Math.Max(18, pad));
        var skin = UiSkin.Active;
        if (skin == UiSkin.Original)
            return Box(GlassEnabled ? Palette.Bg1 : Palette.Bg1 with { A = 0.96f }, Palette.RadiusLarge, Palette.LineStrong, 1, pad, pad, shadow: 22, shadowAlpha: 0.5f);
        // 手册：角色纸内页＋深靛外框；石刻：板岩＋铜绿斜切框。都不透明。
        if (skin == UiSkin.Stone) return StoneFrame.Box(pad);
        // On the front end (HUD surface) the window is the dark table too; its frame then is the secondary colour.
        bool dark = Palette.Current == Surface.Hud && skin.Hud != skin.Window;
        return Box(Palette.Bg1, Palette.RadiusLarge, dark ? Palette.Secondary : skin.WindowBorder, skin.WindowBorderWidth, pad, pad, shadow: 22, shadowAlpha: 0.55f);
    }

    /// <summary>True when the skin ships the frame art (and the active skin uses it); the plain styles are used without it.</summary>
    public static bool HasFrameArt => UiSkin.Active.FrameArt && Icons.Get("nwnframe", 256) != null;

    /// <summary>A HUD element: lighter glass, no heavy shadow. Always in the HUD surface's colours.</summary>
    public static StyleBoxFlat Hud(int pad = 8, int radius = Palette.Radius)
    {
        using var _ = Palette.On(Surface.Hud);
        bool opaque = !GlassEnabled || !UiSkin.Active.Glass;
        return Box(opaque ? Palette.Bg1 with { A = UiSkin.Active.Glass ? 0.86f : 0.94f } : Palette.Bg1, radius, Palette.Line, 1, pad, pad, shadow: 8, shadowAlpha: 0.3f);
    }

    /// <summary>A raised card inside a window.</summary>
    public static StyleBoxFlat Card(int pad = 12) => Box(Palette.Bg2, Palette.Radius, Palette.Line, 1, pad);

    /// <summary>A sunken well (lists, text areas).</summary>
    public static StyleBoxFlat Inset(int pad = 10) => Box(Well, Palette.RadiusSmall, Palette.Line, 1, pad);

    /// <summary>The fill of a sunken well: darkens a dark surface, shades paper a little.</summary>
    public static Color Well => IsLight ? new Color(0.12f, 0.14f, 0.19f, 0.07f) : new Color(0, 0, 0, 0.28f);

    /// <summary>True when the current surface is light (the handbook's paper pages): ink text, shaded wells.</summary>
    public static bool IsLight => Palette.Bg1.Luminance > 0.5f;

    /// <summary>Item / ability slot states.</summary>
    public static StyleBoxFlat Slot(bool hover = false, bool active = false)
    {
        // Slots stay dark on every surface (item icons are drawn for a dark ground).
        var idle = UiSkin.Active == UiSkin.Original ? new Color(0.04f, 0.045f, 0.06f, 0.85f) : UiSkin.Active.Hud.Bg0 with { A = 0.9f };
        var s = Box(hover ? (IsLight ? UiSkin.Active.Hud.Bg3 : Palette.Bg3) : idle, Palette.RadiusSmall,
            active ? Palette.Accent : hover ? Palette.AccentDim : Palette.LineStrong, active ? 2 : 1, 3);
        return s;
    }

    public static StyleBoxFlat Tooltip() => UiSkin.Active == UiSkin.Original
        ? Box(new Color("0d0f14f5"), 8, Palette.AccentDim with { A = 0.6f }, 1, 12, 10, shadow: 14)
        : Box(Palette.Bg1 with { A = 0.98f }, 8, UiSkin.Active == UiSkin.Handbook ? UiSkin.Active.WindowBorder : Palette.Secondary, UiSkin.Active == UiSkin.Handbook ? 2 : 1, 12, 10, shadow: 14);

    static ShaderMaterial? _glass;

    /// <summary>
    /// Blurs the screen behind whatever draws with it, then lays its own colour over that at
    /// <c>opacity</c>. Applied to panels so their style box (fill, border, rounded corners) becomes frosted glass.
    /// </summary>
    public static ShaderMaterial? Glass
    {
        get
        {
            if (!GlassEnabled || !UiSkin.Active.Glass) return null;
            if (_glass != null) return _glass;
            var shader = new Shader
            {
                Code = """
                shader_type canvas_item;
                uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
                uniform float blur = 3.0;
                uniform float opacity = 0.84;
                void fragment() {
                    vec2 o = SCREEN_PIXEL_SIZE * 6.0;
                    vec3 b = textureLod(screen_tex, SCREEN_UV, blur).rgb * 0.28;
                    b += textureLod(screen_tex, SCREEN_UV + vec2(o.x, o.y), blur).rgb * 0.18;
                    b += textureLod(screen_tex, SCREEN_UV + vec2(-o.x, o.y), blur).rgb * 0.18;
                    b += textureLod(screen_tex, SCREEN_UV + vec2(o.x, -o.y), blur).rgb * 0.18;
                    b += textureLod(screen_tex, SCREEN_UV + vec2(-o.x, -o.y), blur).rgb * 0.18;
                    // Darken and desaturate what shows through so text on top stays readable.
                    float l = dot(b, vec3(0.299, 0.587, 0.114));
                    b = mix(vec3(l), b, 0.6) * 0.55;
                    COLOR = vec4(mix(b, COLOR.rgb, opacity), COLOR.a);
                }
                """,
            };
            _glass = new ShaderMaterial { Shader = shader };
            return _glass;
        }
    }

    /// <summary>True for the frosted-glass material (or a copy of it with another opacity).</summary>
    public static bool IsGlass(Material? m) => m is ShaderMaterial sm && _glass != null && sm.Shader == _glass.Shader;

    /// <summary>Makes a control's own background (its style box) frosted glass; children are unaffected.</summary>
    public static void ApplyGlass(CanvasItem item, float opacity = 0.84f)
    {
        if (Glass is not { } baseMat) return;
        if (Math.Abs(opacity - 0.84f) < 0.001f) { item.Material = baseMat; return; }
        var m = (ShaderMaterial)baseMat.Duplicate();
        m.SetShaderParameter("opacity", opacity);
        item.Material = m;
    }
}
