using OpenWinter.Client.UI.Kit;
using OpenWinter.Client.Views;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The game-window layer of the UI kit (<see cref="Kit"/>): window frames, item icons and slots.
/// Colour names here are kept for older panels and map onto <see cref="Palette"/>.
/// </summary>
public static partial class UiTheme
{
    public static Color Background => Palette.Bg1;
    public static Color Border => Palette.LineStrong;
    public static Color Title => Palette.AccentBright;
    public static Color Text => Palette.Text;
    public static Color Muted => Palette.TextSecondary;
    public static Color Slot => Palette.Bg0;
    public static Color SlotHover => Palette.Bg3;
    public static Color Gold => Palette.AccentBright;

    public static StyleBoxFlat Frame(Color? bg = null, int margin = 14) =>
        bg is { } c ? Styles.Box(c, Palette.RadiusSmall, Palette.Line, 1, margin, Math.Max(0, margin - 2)) : Styles.Card(margin);

    /// <summary>A label in the interface face; large sizes in the brass title colour use the display face.</summary>
    public static Label Label(string text, int size = 15, Color? color = null)
    {
        var l = new Label { Text = text };
        bool title = color is { } c && c == Palette.AccentBright && size >= 17;
        l.AddThemeFontOverride("font", title ? Fonts.Display : size >= 17 ? Fonts.UiMedium : Fonts.Ui);
        l.AddThemeFontSizeOverride("font_size", Palette.Scaled(size));
        l.AddThemeColorOverride("font_color", color ?? Palette.Text);
        return l;
    }

    static readonly Dictionary<string, string> TitleIcons = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Inventory"] = "inventory", ["Character"] = "character", ["Journal"] = "journal", ["Map"] = "map",
        ["Spellbook"] = "spellbook", ["Store"] = "gold", ["Container"] = "chest", ["Examine"] = "eye",
        ["Save / Load Game"] = "save", ["Level up"] = "levelup", ["New character"] = "character",
        ["Choose a character"] = "party", ["Creator"] = "magic", ["DM Examine"] = "eye", ["Time & Weather"] = "hourglass",
        ["Options"] = "options",
    };

    /// <summary>
    /// A game window: frosted panel, title bar with an icon and close button, a brass hairline, and
    /// a body (<see cref="Window.Body"/>). Drag by the title bar; Esc closes the most recent one;
    /// opening fades it in and brings it to the front.
    /// </summary>
    public partial class Window : PanelContainer
    {
        public VBoxContainer Body = null!;
        public Label TitleLabel = null!;
        /// <summary>Space in the title bar, before the close button, for extra controls (tabs, filters).</summary>
        public HBoxContainer HeaderExtras = null!;
        public Action? Closed;
        /// <summary>Set false for windows that must be answered (death, character selection).</summary>
        public bool Closable = true;
        /// <summary>Lets the player drag the bottom-right corner to resize (the size is remembered).</summary>
        public bool Resizable;
        public Vector2 MinSize = new(320, 200);
        public Vector2 MaxSize = new(4000, 800);
        /// <summary>窗口的整体缩放系数；展开动画会围绕它做 0.97 → 1 的过渡。</summary>
        public float UiScale = 1f;
        bool _resizing;
        Vector2 _resizeFrom, _resizeStart;
        bool _showGrip;
        double _gripLog;
        bool _zoomable;
        HBoxContainer _zoomSlot = null!;
        /// <summary>False for a window that has its own scale control (quick cast) or belongs to the Esc menu (options).</summary>
        protected virtual bool CanZoom => true;
        const float ZoomMin = 0.7f, ZoomMax = 1.6f, ZoomStep = 0.1f;
        TextureRect _icon = null!;
        Button _close = null!;
        bool _drag;
        Vector2 _grab, _from;
        const float HeaderHeight = 54;
        // One remembered place per kind of window (a plain Window is told apart by its title).
        string LayoutKey => "window:" + (GetType() == typeof(Window) ? TitleLabel.Text : GetType().Name);

        public static T Create<T>(string title, Vector2 size, string? icon = null) where T : Window, new()
        {
            var w = new T { CustomMinimumSize = size, Size = size };
            w.AddThemeStyleboxOverride("panel", Styles.Window());
            Styles.ApplyGlass(w, 0.9f);
            var outer = new VBoxContainer();
            outer.AddThemeConstantOverride("separation", 0);
            w.AddChild(outer);

            // 冒险者手册：标题栏是一条深靛布带（HUD 表面的颜色），下面才是角色纸内页。
            bool band = UiSkin.Active == UiSkin.Handbook;
            using var surface = Palette.On(band ? Surface.Hud : Palette.Current);
            var bar = Ui.HBox(10);
            bar.MouseFilter = MouseFilterEnum.Pass;
            var iconName = icon ?? TitleIcons.GetValueOrDefault(title, "");
            w._icon = Icons.Rect(iconName.Length > 0 ? iconName : "book", 22, Palette.Accent);
            w._icon.Visible = iconName.Length > 0;
            bar.AddChild(w._icon);
            w.TitleLabel = Ui.Text(title, Ui.TextStyle.Title);
            w.TitleLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            w.TitleLabel.MouseFilter = MouseFilterEnum.Pass;
            w.TitleLabel.ClipText = true;
            bar.AddChild(w.TitleLabel);
            w.HeaderExtras = Ui.HBox(6);
            bar.AddChild(w.HeaderExtras);
            // －／＋ sit by the close button, after whatever tabs and filters the window adds.
            w._zoomSlot = Ui.HBox(2);
            bar.AddChild(w._zoomSlot);
            w._close = IconButton.Create("close", "Close (Esc)", 30, 12, () => w.Close());
            bar.AddChild(w._close);
            var header = Ui.Pad(bar, 18, 12, 10, 10);
            // 标题栏自己接收拖动；窗口本体设为 Ignore 后，空白处的点击会落到地面
            header.MouseFilter = MouseFilterEnum.Stop;
            header.GuiInput += w.OnHeaderInput;
            if (band)
            {
                var strip = new PanelContainer { MouseFilter = MouseFilterEnum.Pass };
                var stripBox = Styles.Box(Palette.Bg1, 0, null, 0, 0, 0);
                strip.AddThemeStyleboxOverride("panel", stripBox);
                strip.AddChild(header);
                outer.AddChild(strip);
                outer.AddChild(new ColorRect { Color = Palette.Accent, CustomMinimumSize = new Vector2(0, 2), MouseFilter = MouseFilterEnum.Ignore });
            }
            else
            {
                outer.AddChild(header);
                outer.AddChild(new Divider { Color = Palette.AccentDim, Fade = Divider.FadeMode.Both, CustomMinimumSize = new Vector2(0, 1) });
            }
            surface.Dispose();

            w.Body = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            w.Body.AddThemeConstantOverride("separation", 10);
            var body = Ui.Pad(w.Body, 18, 14, 18, 18);
            body.SizeFlagsVertical = SizeFlags.ExpandFill;
            outer.AddChild(body);
            w.Visible = false;
            w.VisibilityChanged += w.OnVisibility;
            if (w.CanZoom) w.AddZoomButtons();
            return w;
        }

        public void SetIcon(string icon)
        {
            _icon.Texture = Icons.Get(icon, 44);
            _icon.Visible = true;
        }

        void OnVisibility()
        {
            if (Visible)
            {
                _close.Visible = Closable;
                WindowStack.Activate(this);
                // Next frame, once sized: keep the window on screen, then fade it in.
                Callable.From(() =>
                {
                    if (!IsInsideTree() || !Visible) return;
                    var view = GetViewportRect().Size;
                    // Where the player last dropped this window; must-answer windows keep their own place.
                    if (Resizable && Closable && UiLayout.Get(LayoutKey + ":size") is { } saved)
                    {
                        var size = new Vector2(
                            Math.Clamp(saved.X, MinSize.X, MaxSize.X),
                            Math.Clamp(saved.Y, MinSize.Y, MaxSize.Y));
                        Size = size; CustomMinimumSize = size;
                    }
                    if (_zoomable) UiScale = Fit(UiLayout.Get(LayoutKey + ":zoom")?.X ?? 1f);
                    var pos = (Closable ? UiLayout.Get(LayoutKey) : null) ?? GlobalPosition;
                    // A zoomed window grows from its top-left corner, so its position stays what the player sees.
                    PivotOffset = UiScale == 1f ? Size / 2 : Vector2.Zero;
                    var clamped = OnScreen(pos);
                    if (clamped != GlobalPosition) GlobalPosition = clamped;
                    var target = new Vector2(UiScale, UiScale);
                    Scale = target * 0.97f;
                    Modulate = Modulate with { A = 0 };
                    var tw = CreateTween().SetParallel().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
                    tw.TweenProperty(this, "modulate:a", 1f, 0.14);
                    tw.TweenProperty(this, "scale", new Vector2(UiScale, UiScale), 0.16);
                }).CallDeferred();
            }
            else WindowStack.Remove(this);
        }

        public override void _Notification(int what)
        {
            if (what == NotificationMouseExit && _showGrip) { _showGrip = false; QueueRedraw(); }
        }

        Vector2 OnScreen(Vector2 pos)
        {
            var room = GetViewportRect().Size - Size * UiScale;
            return new Vector2(Math.Clamp(pos.X, 0, Math.Max(0, room.X)), Math.Clamp(pos.Y, 0, Math.Max(0, room.Y)));
        }

        /// <summary>The size asked for, kept in range and, when enlarging, small enough that the title bar's buttons stay on screen.</summary>
        float Fit(float scale)
        {
            scale = Math.Clamp(scale, ZoomMin, ZoomMax);
            if (scale <= 1f || Size.X < 1 || Size.Y < 1) return scale;
            var view = GetViewportRect().Size;
            return Math.Min(scale, Math.Max(1f, Math.Min(view.X / Size.X, view.Y / Size.Y)));
        }

        /// <summary>Adds the －／＋ buttons to the title bar: the whole window, text and all, drawn smaller or larger (remembered).</summary>
        void AddZoomButtons()
        {
            _zoomable = true;
            Button Small(string text, string tip, float by)
            {
                var b = new Button
                {
                    Text = text, TooltipText = UiLanguage.T(tip), FocusMode = FocusModeEnum.None,
                    ThemeTypeVariation = "GhostButton", CustomMinimumSize = new Vector2(26, 30),
                };
                b.Pressed += () => Zoom(UiScale + by);
                return b;
            }
            _zoomSlot.AddChild(Small("－", "Make smaller", -ZoomStep));
            _zoomSlot.AddChild(Small("＋", "Make larger", ZoomStep));
        }

        /// <summary>Sets how large the window is drawn (1 is as built), keeping its top-left corner where it is when there is room.</summary>
        public void Zoom(float to)
        {
            float next = Fit(MathF.Round(to * 10) / 10);
            Draw(next);
            UiLayout.Set(LayoutKey + ":zoom", new Vector2(next, next));
        }

        /// <summary>Back to the built size at once, without remembering (the arrange mode's "Reset all").</summary>
        public void ResetZoom() { if (_zoomable && UiScale != 1f) Draw(1f); }

        void Draw(float scale)
        {
            var at = GlobalPosition;
            PivotOffset = Vector2.Zero;
            UiScale = scale;
            Scale = new Vector2(scale, scale);
            GlobalPosition = OnScreen(at);
        }

        /// <summary>Sets the window's size, as the corner handle does.</summary>
        public void ResizeTo(Vector2 size) { CustomMinimumSize = size; Size = size; }

        /// <summary>Makes the window resizable by a handle in its bottom-right corner (the size is remembered).</summary>
        public void AddResizeHandle()
        {
            Resizable = true;
            AddChild(new ResizeHandle
            {
                Target = this, CustomMinimumSize = new Vector2(22, 22), MouseDefaultCursorShape = CursorShape.Fdiagsize,
                SizeFlagsHorizontal = SizeFlags.ShrinkEnd, SizeFlagsVertical = SizeFlags.ShrinkEnd,
                Done = () => UiLayout.Set(LayoutKey + ":size", Size),
            });
        }

        public virtual void Close()
        {
            if (!Visible) return;
            Visible = false;
            Closed?.Invoke();
        }

        public override void _GuiInput(InputEvent e) => OnHeaderInput(e);

        /// <summary>标题栏拖动：按下记录抓取点，移动时整体平移，松开写回布局。</summary>
        public void OnHeaderInput(InputEvent e)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
            {
                if (_drag && !mb.Pressed && Closable && GlobalPosition != _from) UiLayout.Set(LayoutKey, GlobalPosition);
                _drag = mb.Pressed;
                if (_drag) (_grab, _from) = (mb.GlobalPosition, GlobalPosition);
                if (mb.Pressed) WindowStack.Activate(this);
            }
            else if (e is InputEventMouseMotion mm && _drag)
            {
                var others = WindowStack.Windows.Where(o => o != this && o.IsVisibleInTree()).Select(o => o.GetGlobalRect())
                    .Concat(UiLayout.Pieces.Where(p => p.Node.IsVisibleInTree()).Select(p => p.Bounds()));
                var to = UiLayout.Snap(GetGlobalRect(), _from + (mm.GlobalPosition - _grab), others, GetViewportRect().Size);
                GlobalPosition = new Vector2(to.X, to.Y);
            }
        }
        /// <summary>
        /// 缩放：走 _Input 而不是 _GuiInput —— 窗口里铺满列表和格子，它们会吃掉鼠标事件，
        /// 窗口自己收不到靠近右下角的移动，手柄也就不会出现。
        /// </summary>
        /// <summary>
        /// 可缩放窗口的最小尺寸由 MinSize 决定，而不是子节点内容：列表/Flow 容器在窄宽度下会报出
        /// 很大的最小高度（把所有图标竖着摞起来），那会把窗口撑到屏幕外。
        /// </summary>
        public override Vector2 _GetMinimumSize() => Resizable ? MinSize : base._GetMinimumSize();
    }

    /// <summary>An item icon: layered textures (composite weapons stack three), with a stack count.</summary>
    public static Control Icon(ClientContent content, IEnumerable<string> layers, int stack = 1, int size = 44)
    {
        var root = new Control { CustomMinimumSize = new Vector2(size, size), MouseFilter = Control.MouseFilterEnum.Ignore };
        bool any = false;
        foreach (var layer in layers)
        {
            if (content.Textures.Get(layer) is not { } tex) continue;
            any = true;
            root.AddChild(new TextureRect
            {
                Texture = tex.Texture, FlipV = tex.FlipV, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore,
                AnchorRight = 1, AnchorBottom = 1,
            });
        }
        if (!any)
        {
            var fallback = Icons.Rect("chest", size / 2, Palette.TextMuted);
            fallback.AnchorRight = fallback.AnchorBottom = 1;
            root.AddChild(fallback);
        }
        if (stack > 1)
        {
            var count = Ui.Overlay(stack.ToString(), 12, Palette.Text);
            count.AddThemeFontSizeOverride("font_size", 12); // sits on a fixed-size icon
            count.AnchorLeft = count.AnchorRight = count.AnchorTop = count.AnchorBottom = 1;
            count.OffsetLeft = -26; count.OffsetTop = -17; count.OffsetRight = -1; count.OffsetBottom = 1;
            count.HorizontalAlignment = HorizontalAlignment.Right;
            root.AddChild(count);
        }
        return root;
    }

    /// <summary>A clickable slot holding an icon (or empty), outlined in brass on hover.</summary>
    public static Button SlotButton(Control? icon, string tooltip, int size = 52, string? placeholder = null)
    {
        var b = new Button { CustomMinimumSize = new Vector2(size, size), TooltipText = tooltip, FocusMode = Control.FocusModeEnum.None };
        b.AddThemeStyleboxOverride("normal", Styles.Slot());
        b.AddThemeStyleboxOverride("hover", Styles.Slot(hover: true));
        b.AddThemeStyleboxOverride("pressed", Styles.Slot(hover: true, active: true));
        b.AddThemeStyleboxOverride("hover_pressed", Styles.Slot(hover: true, active: true));
        // Empty equipment slots show a faint silhouette of what goes there.
        if (icon == null && placeholder != null) icon = Icons.Rect(placeholder, size / 2, new Color(1, 1, 1, 0.13f));
        if (icon != null)
        {
            icon.AnchorRight = icon.AnchorBottom = 1;
            icon.OffsetLeft = icon.OffsetTop = 4; icon.OffsetRight = icon.OffsetBottom = -4;
            b.AddChild(icon);
        }
        return b;
    }
}

/// <summary>Open windows, most recently used last: Esc closes the top one; clicking one raises it.</summary>
public static class WindowStack
{
    static readonly List<UiTheme.Window> Open = new();

    public static IReadOnlyList<UiTheme.Window> Windows => Open;

    public static void Activate(UiTheme.Window w)
    {
        Open.Remove(w);
        Open.Add(w);
        if (w.IsInsideTree()) w.MoveToFront();
    }

    public static void Remove(UiTheme.Window w) => Open.Remove(w);

    /// <summary>Dismisses old-module windows, including nonclosable script/state panels.</summary>
    public static void CloseAll()
    {
        foreach (var window in Open.ToArray())
            if (GodotObject.IsInstanceValid(window)) window.Close();
    }

    /// <summary>Closes the most recent closable window; false when none was open.</summary>
    /// <summary>Classic interface windows close first (they keep their own order); true when one closed.</summary>
    public static Func<bool>? CloseClassic;

    public static bool CloseTop()
    {
        if (CloseClassic?.Invoke() == true) return true;
        for (int i = Open.Count - 1; i >= 0; i--)
        {
            var w = Open[i];
            if (!GodotObject.IsInstanceValid(w) || !w.Visible) { Open.RemoveAt(i); continue; }
            if (!w.Closable) continue;
            w.Close();
            return true;
        }
        return false;
    }
}
