using Godot;

namespace OpenWinter.Client.UI.Kit;

/// <summary>
/// 界面上一块颜色属于哪种「表面」：窗口内页，还是压在 3D 世界上的 HUD。
/// 冒险者手册皮肤的窗口是浅色角色纸、HUD 是深靛桌布，同一个 <see cref="Palette.Text"/> 在两处颜色不同；
/// 原版、地城石刻两种表面同色。HUD 的建立与刷新包在 <see cref="Palette.On"/> 里。
/// </summary>
public enum Surface { Window, Hud }

/// <summary>一种表面的全套颜色（字段与 <see cref="Palette"/> 的颜色一一对应）。</summary>
public sealed record SkinColors
{
    public Color Bg0, Bg1, Bg2, Bg3, Bg4, Scrim;
    public Color Line, LineStrong;
    public Color Accent, AccentBright, AccentDim, AccentGlow;
    /// <summary>辅色：分隔、分页、次要按钮（地城石刻的铜绿；原版同 AccentDim）。</summary>
    public Color Secondary;
    public Color Text, TextSecondary, TextMuted, TextOnAccent;
    public Color Health, HealthBright, HealthTrail, TempHealth, Mana, Xp, Success, Warning, Danger, Info;
    public Color Hostile, Friendly, Neutral, Magic, Plot, Flesh;
    public Color ChatTalk, ChatShout, ChatWhisper, ChatServer, ChatParty, ChatDm, ChatTell;
}

/// <summary>
/// 现代界面的皮肤（选项 → 界面 → 界面皮肤）：原版（黄铜＋近黑）、冒险者手册（默认）、地城石刻。
/// 一种皮肤＝两种表面的色票＋圆角、边框、字体的取法。「经典」界面（UI/Classic）是另一个开关，不归这里管。
/// <c>Main</c> 在装主题前按设置指定 <see cref="Active"/>；改设置后 <c>GameTheme.Rebuild</c>，已开的窗口重开才换。
/// </summary>
public sealed class UiSkin
{
    public const string OriginalId = Preferences.SkinIds.Original, HandbookId = Preferences.SkinIds.Handbook, StoneId = Preferences.SkinIds.Stone;
    public const string DefaultId = HandbookId;

    public required string Id { get; init; }
    /// <summary>选项里显示的名字（英文原文，经 <see cref="UiLanguage.T"/> 翻译）。</summary>
    public required string Name { get; init; }
    public required SkinColors Window { get; init; }
    public required SkinColors Hud { get; init; }
    /// <summary>圆角上限（0＝直角；-1＝照原值）。</summary>
    public int MaxRadius { get; init; } = -1;
    /// <summary>圆角细分：1＝斜切角（石刻），0＝Godot 默认的圆弧。</summary>
    public int CornerDetail { get; init; }
    /// <summary>面板可以用毛玻璃（纸和石头是不透明的，只有原版用）。</summary>
    public bool Glass { get; init; } = true;
    /// <summary>窗口用皮肤包里的原版双线金框（ui/icons/nwnframe.png，有才用）。</summary>
    public bool FrameArt { get; init; } = true;
    /// <summary>窗口外框颜色与粗细（不用金框时）。</summary>
    public Color WindowBorder { get; init; }
    public int WindowBorderWidth { get; init; } = 1;
    /// <summary>标题字的中文后备用衬线体（宋体类）；原版用黑体。</summary>
    public bool SerifTitles { get; init; }

    public SkinColors For(Surface s) => s == Surface.Hud ? Hud : Window;

    /// <summary>把基准圆角换成这种皮肤的圆角。</summary>
    public int Radius(int r) => MaxRadius < 0 || r <= 0 ? r : Math.Min(r, MaxRadius);

    public static UiSkin Active { get; set; } = null!;

    public static readonly UiSkin Original = MakeOriginal();
    public static readonly UiSkin Handbook = MakeHandbook();
    public static readonly UiSkin Stone = MakeStone();
    public static IReadOnlyList<UiSkin> All { get; } = [Original, Handbook, Stone];

    static UiSkin() => Active = Handbook;

    /// <summary>设置里的字符串 → 皮肤（不认得的退回默认）。</summary>
    public static UiSkin FromId(string? id) => All.FirstOrDefault(s => s.Id == id) ?? Handbook;

    public static string Normalize(string? id) => FromId(id).Id;

    // ---------------------------------------------------------------- 原版：黄铜＋近黑（之前的 Palette 原值照抄）
    static UiSkin MakeOriginal()
    {
        var c = new SkinColors
        {
            Bg0 = new("0a0b0fef"), Bg1 = new("111319"), Bg2 = new("181b23"), Bg3 = new("222632"), Bg4 = new("2c3140"),
            Scrim = new(0, 0, 0, 0.55f),
            Line = new(1, 1, 1, 0.07f), LineStrong = new(1, 1, 1, 0.14f),
            Accent = new("d4a657"), AccentBright = new("f2cf86"), AccentDim = new("8c6c36"), AccentGlow = new(0.83f, 0.65f, 0.34f, 0.18f),
            Secondary = new("8c6c36"),
            Text = new("ece7dc"), TextSecondary = new("aba596"), TextMuted = new("6f6b63"), TextOnAccent = new("1a1408"),
        };
        DarkSemantics(c);
        return new UiSkin { Id = OriginalId, Name = "Original", Window = c, Hud = c, WindowBorder = c.LineStrong };
    }

    // ---------------------------------------------------------------- C 冒险者手册：深靛桌布＋角色纸米白＋宝石红 d20
    static UiSkin MakeHandbook()
    {
        // HUD 与窗口外缘：深靛桌布，字是纸色。
        var hud = new SkinColors
        {
            Bg0 = new("121923ef"), Bg1 = new("1c2633"), Bg2 = new("243041"), Bg3 = new("2d3b50"), Bg4 = new("384962"),
            Scrim = new(0.03f, 0.05f, 0.08f, 0.6f),
            Line = new(0.94f, 0.91f, 0.83f, 0.09f), LineStrong = new(0.94f, 0.91f, 0.83f, 0.18f),
            Accent = new("c8394f"), AccentBright = new("ee8a95"), AccentDim = new("7e2a38"), AccentGlow = new(0.78f, 0.22f, 0.31f, 0.2f),
            Secondary = new("4b5d78"),
            Text = new("efe7d4"), TextSecondary = new("b8b1a0"), TextMuted = new("7c8494"), TextOnAccent = new("fff6ea"),
        };
        DarkSemantics(hud);

        // 窗口内页：印好的角色纸，墨蓝黑字，细印刷线。最暗的 Bg0 仍是深靛（头像、3D 预览、地图的底不跟着变亮）。
        var paper = new SkinColors
        {
            Bg0 = new("1a2330"), Bg1 = new("efe7d4"), Bg2 = new("e6dcc4"), Bg3 = new("dbcfb2"), Bg4 = new("cfc09e"),
            Scrim = new(0.03f, 0.05f, 0.08f, 0.6f),
            Line = new(0.12f, 0.14f, 0.19f, 0.16f), LineStrong = new(0.12f, 0.14f, 0.19f, 0.32f),
            Accent = new("b3263e"), AccentBright = new("8e1b2f"), AccentDim = new("c98a93"), AccentGlow = new(0.70f, 0.15f, 0.24f, 0.12f),
            Secondary = new("5a6578"),
            Text = new("1e2430"), TextSecondary = new("464c58"), TextMuted = new("7a7c82"), TextOnAccent = new("fff6ea"),
            Health = new("a8302a"), HealthBright = new("c0392b"), HealthTrail = new("c98a4a"), TempHealth = new("2f6ea8"),
            Mana = new("2a62a8"), Xp = new("6b4bb0"), Success = new("2e7d32"), Warning = new("9a6200"), Danger = new("b3261e"), Info = new("2b6cb0"),
            Hostile = new("b3261e"), Friendly = new("2e7d32"), Neutral = new("846800"), Magic = new("3355aa"), Plot = new("8a3aa8"), Flesh = new("a84050"),
            ChatTalk = new("1e2430"), ChatShout = new("8a5a00"), ChatWhisper = new("5a5a88"), ChatServer = new("2e6b2e"),
            ChatParty = new("1f5fa0"), ChatDm = new("8a2fa8"), ChatTell = new("00796b"),
        };
        return new UiSkin
        {
            Id = HandbookId, Name = "Adventurer's Handbook", Window = paper, Hud = hud,
            MaxRadius = 2, Glass = false, FrameArt = false, WindowBorder = new("1c2633"), WindowBorderWidth = 3, SerifTitles = true,
        };
    }

    // ---------------------------------------------------------------- B 地城石刻：板岩＋骨白＋铜绿＋火把橙
    static UiSkin MakeStone()
    {
        var c = new SkinColors
        {
            Bg0 = new("1b1d21ef"), Bg1 = new("2b2e33"), Bg2 = new("33373d"), Bg3 = new("3d4249"), Bg4 = new("484e56"),
            Scrim = new(0, 0, 0, 0.6f),
            Line = new(0.90f, 0.88f, 0.82f, 0.08f), LineStrong = new(0.90f, 0.88f, 0.82f, 0.17f),
            Accent = new("e0782e"), AccentBright = new("f5a160"), AccentDim = new("8a4c22"), AccentGlow = new(0.88f, 0.47f, 0.18f, 0.2f),
            Secondary = new("4f6b5a"),
            Text = new("e6e0d2"), TextSecondary = new("b2ac9d"), TextMuted = new("7a776f"), TextOnAccent = new("1e1206"),
        };
        DarkSemantics(c);
        return new UiSkin
        {
            Id = StoneId, Name = "Dungeon Stone", Window = c, Hud = c,
            MaxRadius = 5, CornerDetail = 1, Glass = false, FrameArt = false, WindowBorder = new("4f6b5a"), WindowBorderWidth = 2, SerifTitles = true,
        };
    }

    /// <summary>深色表面的语义色（原版的值）。</summary>
    static void DarkSemantics(SkinColors c)
    {
        c.Health = new("c8463c"); c.HealthBright = new("e8685a"); c.HealthTrail = new("f0c89a"); c.TempHealth = new("6fa8dc");
        c.Mana = new("4a8fd8"); c.Xp = new("b48cf0"); c.Success = new("6fbf73"); c.Warning = new("e0a040"); c.Danger = new("e05a4f"); c.Info = new("7fb0e8");
        c.Hostile = new("e05a4f"); c.Friendly = new("6fbf73"); c.Neutral = new("e0c060"); c.Magic = new("8fb4ff"); c.Plot = new("e7a6ff"); c.Flesh = new("c8606f");
        c.ChatTalk = c.Text; c.ChatShout = new("f0c060"); c.ChatWhisper = new("a8a8cc"); c.ChatServer = new("b0e0b0");
        c.ChatParty = new("80c0ff"); c.ChatDm = new("e090ff"); c.ChatTell = new("6fe0d0");
    }
}
