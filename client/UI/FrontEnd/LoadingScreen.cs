using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.Views;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI.FrontEnd;

/// <summary>
/// The full-screen loader shown while a module starts, content downloads and areas build: the area's
/// loading art (loadscreens.2da by the area's LoadScreenID, else one for its tileset) with a slow push-in,
/// the area and module names, a hint from loadhints.2da, a progress line (real for downloads, a moving
/// sheen while an area builds) and a spinner. Fades out once the area is ready.
/// </summary>
public partial class LoadingScreen : CanvasLayer
{
    Control _root = null!;
    TextureRect _art = null!;
    Control _frame = null!;
    AspectRatioContainer _frameBox = null!;
    TextureRect[] _shots = null!;
    List<Texture2D> _pictures = new();
    int _picture;
    double _pictureTimer;
    Atmosphere _atmosphere = null!;
    Label _kicker = null!, _title = null!, _status = null!, _hint = null!, _hintHead = null!;
    Control _hintBox = null!;
    ProgressLine _progress = null!;
    Tween? _push, _fadeTween;
    double _shownAt;
    bool _finishing;

    /// <summary>Offered when loading takes very long (a server that does not answer): leave to the main menu.</summary>
    public Action? Abort;
    Button _abort = null!;
    /// <summary>Seconds before the way back is offered.</summary>
    public double AbortAfter = 25;

    /// <summary>True while the loader covers the screen.</summary>
    public bool Showing => _root.Visible;

    // What the loader shows, for the classic interface's loading screen drawn over it.
    public string Kicker => _kicker.Text;
    public string Title => _title.Text;
    public string Status => _status.Text;
    public string Hint => _hintBox.Visible ? _hint.Text : "";
    /// <summary>Progress 0 - 1; negative while unknown.</summary>
    public float Progress => _finishing ? 1 : _progress.Value;
    /// <summary>The loading art's texture (whole, as the game stores it) and the content it comes from; empty for none.</summary>
    public string ArtResRef { get; private set; } = "";
    public ClientContent? ArtContent { get; private set; }

    public override void _Ready()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        Layer = 64;
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Stop, Visible = false, Theme = GameTheme.HudTheme };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        _root.AddChild(new ColorRect { Color = new Color("06070a"), AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore });
        // The art twice: blurred and dark filling the screen, and sharp in a frame.
        _art = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = new ShaderMaterial
            {
                Shader = new Shader
                {
                    Code = "shader_type canvas_item; void fragment() { vec3 c = textureLod(TEXTURE, UV, 3.5).rgb; float l = dot(c, vec3(0.3, 0.59, 0.11)); COLOR = vec4(mix(vec3(l), c, 0.7) * 0.42, 1.0); }",
                },
            },
        };
        _root.AddChild(_art);
        _atmosphere = new Atmosphere { Smoke = 1, LeftShade = 0.45f, Vignette = 0.9f, Embers = 0.7f };
        _root.AddChild(_atmosphere);
        // 居中一列：模组预览图 → 标题 → 提示 → 加载进度
        var column = Ui.VBox(Palette.Space3);
        column.AnchorLeft = column.AnchorRight = 0.5f;
        column.AnchorTop = column.AnchorBottom = 0.5f;
        column.OffsetLeft = -460; column.OffsetRight = 460;
        column.OffsetTop = -330; column.OffsetBottom = 330;
        column.Alignment = BoxContainer.AlignmentMode.Center;
        column.MouseFilter = Control.MouseFilterEnum.Ignore;
        _root.AddChild(column);

        var frameBox = new AspectRatioContainer
        {
            Ratio = 1.92f, StretchMode = AspectRatioContainer.StretchModeEnum.Fit,
            AlignmentVertical = AspectRatioContainer.AlignmentMode.Begin,
            CustomMinimumSize = new Vector2(880, 458),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _frameBox = frameBox;
        column.AddChild(frameBox);
        var frame = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, ClipContents = true };
        var frameStyle = Styles.Box(Colors.Black, 4, Palette.Accent with { A = 0.55f }, 1, 0, shadow: 40, shadowAlpha: 0.7f);
        frame.AddThemeStyleboxOverride("panel", frameStyle);
        frameBox.AddChild(frame);
        _frame = frame;
        _shots = new TextureRect[2];
        for (int i = 0; i < 2; i++)
        {
            _shots[i] = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = Control.MouseFilterEnum.Ignore };
            frame.AddChild(_shots[i]);
        }
        // Inner vignette over the picture.
        frame.AddChild(new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = new ShaderMaterial { Shader = new Shader { Code = "shader_type canvas_item; void fragment() { vec2 d = UV - 0.5; COLOR = vec4(0.0, 0.0, 0.0, smoothstep(0.3, 0.75, length(d * vec2(1.0, 1.6))) * 0.6); }" } },
        });
        // The brass hairline over the picture's edge.
        var rim = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        var rimStyle = Styles.Box(Colors.Transparent, 4, Palette.Accent with { A = 0.6f }, 1, 0);
        rim.AddThemeStyleboxOverride("panel", rimStyle);
        frame.AddChild(rim);

        // 图下：状态行 → 分隔线 → 进度 → 提示（参照原版加载画面）
        _kicker = Ui.Text("", Ui.TextStyle.Caption, Palette.Accent, 12);
        _kicker.AddThemeFontOverride("font", new FontVariation { BaseFont = Fonts.UiBold, SpacingGlyph = 3 });
        _kicker.HorizontalAlignment = HorizontalAlignment.Center;
        _kicker.Visible = false;                                   // 原版不显示模组名，保留供经典界面读取
        column.AddChild(_kicker);
        _title = Ui.Text("", Ui.TextStyle.Display, UiSkin.Active == UiSkin.Original ? new Color("f4dca6") : Palette.Text, 38);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _title.ClipText = true;
        _title.Visible = false;
        column.AddChild(_title);

        _status = Ui.Text("", Ui.TextStyle.Caption, Palette.TextSecondary, 15);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_status);

        column.AddChild(new Divider
        {
            Color = Palette.Accent with { A = 0.55f }, Fade = Divider.FadeMode.None,
            CustomMinimumSize = new Vector2(0, 1),
        });

        // 进度条外面套一圈细金框（和窗口同款配色），紫线在框里走
        var barFrame = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        barFrame.AddThemeStyleboxOverride("panel", Styles.Box(Colors.Transparent, 2, Palette.Accent with { A = 0.75f }, 1, 10, 7));
        column.AddChild(barFrame);
        _progress = new ProgressLine { CustomMinimumSize = new Vector2(0, 7) };
        barFrame.AddChild(_progress);

        _hintBox = Ui.VBox(2);
        _hintBox.MouseFilter = Control.MouseFilterEnum.Ignore;
        _hint = Ui.Text("", Ui.TextStyle.Reading, Palette.Text, 16);
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _hintBox.AddChild(_hint);
        column.AddChild(_hintBox);
        _hintHead = Ui.Text("", Ui.TextStyle.Caption, Palette.Accent);
        _hintHead.Visible = false;
        column.AddChild(_hintHead);

        var statusRow = Ui.HBox(Palette.Space2);
        statusRow.MouseFilter = Control.MouseFilterEnum.Ignore;
        statusRow.Alignment = BoxContainer.AlignmentMode.Center;
        _abort = Ui.Ghost("Back to the main menu", () => Abort?.Invoke());
        _abort.Icon = Icons.Get("exit", 28);
        _abort.Visible = false;
        statusRow.AddChild(_abort);
        column.AddChild(statusRow);
    }


    static readonly Dictionary<string, Texture2D?> ArtCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// NWN loading art is a 512x512 texture with two mirrored 512x256 pictures stacked; the top one is the
    /// picture, trimmed of its baked-in black frame. Cached per path; null when missing or unreadable.
    /// </summary>
    static Texture2D? LoadExternal(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (ArtCache.TryGetValue(path, out var cached)) return cached;
        Texture2D? tex = null;
        if (System.IO.File.Exists(path))
        {
            var img = new Image();
            if (img.Load(path) == Error.Ok)
            {
                if (img.IsCompressed()) img.Decompress();
                int w = img.GetWidth(), h = img.GetHeight();
                // 512x512: 取上半张（下半张是镜像备份）
                int fh = h >= w * 2 - 2 ? h / 2 : h;
                const int trim = 7;                     // 去掉原图自带的黑边
                int tx = Math.Min(trim, w / 4), ty = Math.Min(trim, fh / 4);
                var region = img.GetRegion(new Rect2I(tx, ty, Math.Max(1, w - tx * 2), Math.Max(1, fh - ty * 2)));
                region.GenerateMipmaps();
                tex = ImageTexture.CreateFromImage(region);
            }
        }
        ArtCache[path] = tex;
        return tex;
    }

    /// <summary>The loader's own art: &lt;exe&gt;/ui/loading/ls_load.tga (ls_save.tga for a save), if the skin ships one.</summary>
    public static string? SkinArt(bool saving)
    {
        var dir = System.IO.Path.Combine(OS.GetExecutablePath().GetBaseDir(), "ui", "loading");
        foreach (var name in new[] { saving ? "ls_save" : "ls_load", saving ? "ls_save" : "ls_load" })
        {
            foreach (var ext in new[] { ".png", ".tga", ".TGA", ".jpg" })
            {
                var p = System.IO.Path.Combine(dir, name + ext);
                if (System.IO.File.Exists(p)) return p;
            }
        }
        return null;
    }

    /// <summary>The module folder's override/ls_load.tga (ls_save.tga when loading a save), if it has one.</summary>
    public static string? ModuleArtPath(string modulePath, bool saving)
    {
        try
        {
            if (string.IsNullOrEmpty(modulePath) || !System.IO.Directory.Exists(modulePath)) return null;
            var dir = System.IO.Path.Combine(modulePath, "override");
            foreach (var name in new[] { saving ? "ls_save.tga" : "ls_load.tga", saving ? "ls_save.TGA" : "ls_load.TGA" })
            {
                var p = System.IO.Path.Combine(dir, name);
                if (System.IO.File.Exists(p)) return p;
            }
        }
        catch (Exception e) { GD.PrintErr("[ui] module art: " + e.Message); }
        return null;
    }

    /// <summary>
    /// Shows the loader (or updates it when already up): <paramref name="title"/> large, <paramref name="kicker"/>
    /// above it, art from <paramref name="content"/> (null: the smoke backdrop), a hint when Options allow.
    /// </summary>
    public void Present(string kicker, string title, ClientContent? content, int loadScreen = 0, string tileset = "", bool campaign = false, string status = "Loading…", string? artPath = null, bool savingArt = false)
    {
        _finishing = false;
        _fadeTween?.Kill();
        // Back to opaque if it was fading off the last area (a player can now turn round in the doorway at once).
        if (_root.Visible) _root.Modulate = Colors.White;
        _kicker.Text = NwnText.Strip(kicker).ToUpperInvariant();
        _title.Text = NwnText.Strip(title);
        _status.Text = status;
        _progress.Value = -1;
        // 模组目录里的 override/ls_load.tga（存盘时 ls_save.tga）优先
        var pictures = new List<Texture2D>();
        string artResRef = "";
        if (LoadExternal(artPath) is { } moduleArt) pictures.Add(moduleArt);
        else if (LoadExternal(SkinArt(savingArt)) is { } skin) pictures.Add(skin);
        else
        {
            artResRef = content == null ? "" : FrontEndContent.LoadScreen(content.Resources, loadScreen, tileset, (title + tileset).GetHashCode() & 0x7fffffff);
            if (content != null) pictures = FrontEndContent.LoadScreenShots(content, artResRef);
        }
        if (content != null && artResRef.Length > 0) (ArtContent, ArtResRef) = (content, artResRef);
        else if (!_root.Visible) (ArtContent, ArtResRef) = (null, "");
        var art = pictures.FirstOrDefault();
        if (art != null && art.GetHeight() > 0)
            _frameBox.Ratio = (float)art.GetWidth() / art.GetHeight();
        var hintSource = content?.Resources ?? FrontEndContent.Base?.Resources;
        var hint = Settings.Current.Gameplay.LoadingHints && hintSource != null ? FrontEndContent.Hint(hintSource, campaign) : "";
        if (hint.Length > 0 || !_root.Visible || art != null)
        {
            _hint.Text = hint;
            _hintBox.Visible = hint.Length > 0;
        }
        if (art != null || !_root.Visible)
        {
            _crossfade?.Kill();
            _art.Texture = art;
            _pictures = pictures;
            _picture = 0;
            _pictureTimer = 0;
            _frame.Visible = art != null;
            for (int i = 0; i < 2; i++)
            {
                _shots[i].Texture = i < pictures.Count ? pictures[i] : null;
                _shots[i].Modulate = i == 0 ? Colors.White : Colors.Transparent;
            }
            _atmosphere.Smoke = art == null ? 1 : 0;
            _atmosphere.Refresh();
            // A slow push in on the picture.
            _push?.Kill();
            _push = _frame.CreateTween().SetParallel();
            foreach (var shot in _shots)
            {
                shot.Scale = Vector2.One;
                _push.TweenProperty(shot, "scale", new Vector2(1.08f, 1.08f), 20).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
            }
        }
        if (!_root.Visible)
        {
            _root.Visible = true;
            _root.Modulate = Colors.White;
            _shownAt = Time.GetTicksMsec() / 1000.0;
            _abort.Visible = false;
        }
        PlayerInput.Blocked = true;
    }

    Tween? _crossfade;

    public override void _Process(double delta)
    {
        if (_root.Visible && !_abort.Visible && !_finishing && Abort != null && Time.GetTicksMsec() / 1000.0 - _shownAt > AbortAfter)
        {
            _abort.Visible = true;
            if (_status.Text.EndsWith('…')) _status.Text = _status.Text.TrimEnd('…') + " (this is taking long)";
        }
        foreach (var shot in _shots) shot.PivotOffset = shot.Size / 2;
        // Two pictures: cross-fade between them every few seconds.
        if (!_root.Visible || _pictures.Count < 2) return;
        _pictureTimer += delta;
        if (_pictureTimer < 5.5) return;
        _pictureTimer = 0;
        int next = 1 - _picture;
        _crossfade = _frame.CreateTween().SetParallel();
        _crossfade.TweenProperty(_shots[next], "modulate", Colors.White, 1.2);
        _crossfade.TweenProperty(_shots[_picture], "modulate", Colors.Transparent, 1.2);
        _art.Texture = _pictures[next];
        _picture = next;
    }

    /// <summary>Status text and progress (0 - 1; negative: indeterminate).</summary>
    public void SetStatus(string text, float progress = -1)
    {
        _status.Text = text;
        _progress.Value = progress;
    }

    /// <summary>Loading cannot go on: says why, and offers the way back (<see cref="Abort"/>) at once.</summary>
    public void Fail(string text)
    {
        _status.CustomMinimumSize = new Vector2(760, 0);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        SetStatus(text);
        _abort.Visible = Abort != null;
    }

    /// <summary>Fades the loader out (after it has been up for at least a moment, so it never flashes).</summary>
    public void Finish(double minimum = 0.9, Action? completed = null)
    {
        if (!_root.Visible || _finishing) return;
        _finishing = true;
        _progress.Value = 1;
        double wait = Math.Max(0.15, minimum - (Time.GetTicksMsec() / 1000.0 - _shownAt));
        _fadeTween?.Kill();
        _fadeTween = _root.CreateTween();
        _fadeTween.TweenInterval(wait);
        _fadeTween.TweenProperty(_root, "modulate:a", 0f, 0.45).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        _fadeTween.TweenCallback(Callable.From(() =>
        {
            if (!_finishing) return;
            _root.Visible = false;
            _finishing = false;
            _push?.Kill();
            PlayerInput.Blocked = false;
            completed?.Invoke();
        }));
    }

    /// <summary>Seconds an area's loader stays up at least (from when it appeared) before it fades off the area.</summary>
    public const double AreaMinimum = 0.3;

    /// <summary>
    /// The hint an area's loading screen shows. The original copies it into the chat window on every area load, the
    /// first included: "Loading Screen: &lt;hint&gt;" (dialog.tlk 7166 and a loadhints.2da HINT; loadtips scene).
    /// </summary>
    public event Action<string>? AreaHint;

    /// <summary>Follows a session: downloads, area loads, the character list (which ends the first load).</summary>
    public void Attach(ClientSession session, Func<bool> campaign)
    {
        session.WaitForLoadingScreen = true;
        session.DownloadProgress += (got, total) =>
        {
            if (!Showing) Present(session.ModuleName, session.ModuleName, null, status: "Downloading content");
            float p = total > 0 ? (float)got / total : 1;
            SetStatus($"Downloading module content  ·  {got / 1048576.0:0.0} of {total / 1048576.0:0.0} MB", p);
        };
        session.AreaLoading += area =>
        {
            Present(session.ModuleName, area.Name, session.Content, area.LoadScreen, area.Tileset, campaign(), "Building the area…");
            if (Hint.Length > 0) AreaHint?.Invoke(Hint);
        };
        session.AreaLoaded += () =>
        {
            SetStatus("Entering…", 1);
            // The player has the area as soon as it has drawn under the loader (the original hands a player the next
            // area about 0.3 s after it leaves the last one; docs/INTER_AREA_MOVEMENT.md). The loader then fades off
            // over the live area: keys held through the load (W) drive the player at once, as in the original.
            uint token = session.PresentationToken;
            _ = session.CompleteAfterFrame(token, () => PlayerInput.Blocked = false);
            Finish(AreaMinimum);
        };
        session.CharacterListReceived += _ => Finish(0.6);
    }

    /// <summary>A thin bar: fills to <see cref="Value"/>, or shows a moving sheen when it is negative.</summary>
    partial class ProgressLine : Control
    {
        public float Value = -1;
        float _shown;
        float _creep;                       // 不确定阶段：慢慢爬到 70% 再停住（我们的旧行为）
        public override void _Process(double delta)
        {
            if (Value >= 0) _shown = Mathf.Lerp(_shown, 0.70f + 0.30f * Mathf.Clamp(Value, 0, 1), Math.Clamp((float)delta * 8, 0, 1));
            else if (_creep < 0.70f)
            {
                _creep += (0.70f - _creep) * Math.Min(1f, (float)delta * 0.9f);
                if (_creep > 0.695f) _creep = 0.70f;
                _shown = _creep;
            }
            QueueRedraw();
        }
        public override void _Draw()
        {
            using var hudSurface = Palette.On(Surface.Hud);
            // 未填充部分不画底框（和旧版一致），只在整条下方垫一层很淡的底
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.28f));
            float w = Size.X * Mathf.Clamp(_shown, 0, 1);
            if (w <= 0) return;
            // 发光：外侧一圈半透明紫
            DrawRect(new Rect2(-2, -2, w + 4, Size.Y + 4), new Color(0.55f, 0.35f, 0.98f, 0.22f));
            // 主色 + 上半高光（做出渐变感）
            DrawRect(new Rect2(0, 0, w, Size.Y), new Color(0.55f, 0.35f, 0.98f));
            DrawRect(new Rect2(0, 0, w, Size.Y * 0.45f), new Color(0.80f, 0.68f, 1f, 0.35f));
            // 头部一点亮边
            DrawRect(new Rect2(Mathf.Max(0, w - 12), 0, Mathf.Min(12, w), Size.Y), new Color(0.86f, 0.76f, 1f, 0.55f));
        }
    }

    /// <summary>A small rotating arc.</summary>
    partial class Spinner : Control
    {
        public override void _Process(double delta) => QueueRedraw();
        public override void _Draw()
        {
            using var hudSurface = Palette.On(Surface.Hud);
            float t = (float)(Time.GetTicksMsec() / 1000.0);
            var c = Size / 2;
            float r = Math.Min(Size.X, Size.Y) / 2 - 1.5f;
            DrawArc(c, r, 0, MathF.Tau, 32, new Color(1, 1, 1, 0.12f), 2, true);
            DrawArc(c, r, t * 5, t * 5 + 1.9f, 24, Palette.Accent, 2, true);
        }
    }
}
