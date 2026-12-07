using Godot;

namespace OpenWinter.Client.UI.Kit;

/// <summary>
/// Design tokens: every colour, size and spacing the interface uses. The colours come from the active
/// <see cref="UiSkin"/> (Options → Interface → Interface skin) and the current <see cref="Surface"/>:
/// panels, one accent, text in three strengths, semantic colours for health, mana, attitude and rarity.
/// </summary>
public static class Palette
{
    /// <summary>The colours of the active skin on the current surface (see <see cref="On"/>).</summary>
    static SkinColors C => UiSkin.Active.For(Current);

    [ThreadStatic] static Surface? _scope;

    /// <summary>
    /// The surface outside any <see cref="On"/> scope: window pages in game; the HUD surface while the main menu is up
    /// (the front end is drawn straight over its 3D scene, so its screens and windows are the dark table, not paper).
    /// </summary>
    public static Surface Base = Surface.Window;

    /// <summary>The surface colours are being read for.</summary>
    public static Surface Current => _scope ?? Base;

    /// <summary>
    /// Reads colours for <paramref name="surface"/> until disposed: <c>using var _ = Palette.On(Surface.Hud);</c>
    /// at the top of HUD code that builds or recolours controls. Nests; disposing restores the previous surface.
    /// </summary>
    public static SurfaceScope On(Surface surface)
    {
        var scope = new SurfaceScope(_scope);
        _scope = surface;
        return scope;
    }

    public readonly struct SurfaceScope : IDisposable
    {
        readonly Surface? _previous;
        internal SurfaceScope(Surface? previous) => _previous = previous;
        public void Dispose() => _scope = _previous;
    }

    // Surfaces, darkest to lightest.
    public static Color Bg0 => C.Bg0;
    public static Color Bg1 => C.Bg1;
    public static Color Bg2 => C.Bg2;
    public static Color Bg3 => C.Bg3;
    public static Color Bg4 => C.Bg4;
    public static Color Scrim => C.Scrim;

    // Lines.
    public static Color Line => C.Line;
    public static Color LineStrong => C.LineStrong;

    // Accent (the skin's one strong colour: brass, d20 red or torch orange).
    public static Color Accent => C.Accent;
    public static Color AccentBright => C.AccentBright;
    public static Color AccentDim => C.AccentDim;
    public static Color AccentGlow => C.AccentGlow;
    /// <summary>The skin's secondary colour: dividers, tabs, secondary buttons.</summary>
    public static Color Secondary => C.Secondary;

    // Text.
    public static Color Text => C.Text;
    public static Color TextSecondary => C.TextSecondary;
    public static Color TextMuted => C.TextMuted;
    public static Color TextOnAccent => C.TextOnAccent;

    // Semantic.
    public static Color Health => C.Health;
    public static Color HealthBright => C.HealthBright;
    public static Color HealthTrail => C.HealthTrail;
    public static Color TempHealth => C.TempHealth;
    public static Color Mana => C.Mana;
    public static Color Xp => C.Xp;
    public static Color Success => C.Success;
    public static Color Warning => C.Warning;
    public static Color Danger => C.Danger;
    public static Color Info => C.Info;
    public static Color Hostile => C.Hostile;
    public static Color Friendly => C.Friendly;
    public static Color Neutral => C.Neutral;
    public static Color Magic => C.Magic;
    public static Color Plot => C.Plot;
    /// <summary>Living flesh: the graft panel's one accent (where a graft sits on the body).</summary>
    public static Color Flesh => C.Flesh;

    // Chat channels.
    public static Color ChatTalk => C.ChatTalk;
    public static Color ChatShout => C.ChatShout;
    public static Color ChatWhisper => C.ChatWhisper;
    public static Color ChatServer => C.ChatServer;
    public static Color ChatParty => C.ChatParty;
    public static Color ChatDm => C.ChatDm;
    public static Color ChatTell => C.ChatTell;

    // Metrics.
    public const int Radius = 10, RadiusSmall = 6, RadiusLarge = 14;
    public const int Space1 = 4, Space2 = 8, Space3 = 12, Space4 = 16, Space5 = 24, Space6 = 32;

    /// <summary>
    /// 界面字号倍率（选项 → 界面 → 字体大小）。所有字号都从这里过一遍，
    /// 所以改它等于「只放大文字，不动布局」（整体缩放是 <see cref="OpenWinter.Client.Preferences.InterfaceSettings.UiScale"/>）。
    /// 由 <c>Main</c> 在装主题前按设置赋值；改设置后调 <c>GameTheme.Rebuild</c> 让新控件用上新字号。
    /// </summary>
    public static float FontScale = 1f;

    /// <summary>把一个基准字号换算成当前字号（四舍五入，最小 8）。</summary>
    public static int Scaled(int size) => size <= 0 ? size : Math.Max(8, (int)MathF.Round(size * FontScale, MidpointRounding.AwayFromZero));

    public static int FontCaption => Scaled(12);
    public static int FontSmall => Scaled(13);
    public static int FontBody => Scaled(15);
    public static int FontLarge => Scaled(17);
    public static int FontTitle => Scaled(20);
    public static int FontHeading => Scaled(26);
    public static int FontDisplay => Scaled(40);

    public static string Hex(Color c) => "#" + c.ToHtml(false);
}
