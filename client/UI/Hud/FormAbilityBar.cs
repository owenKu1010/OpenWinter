using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Net;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// The form's spell-like abilities (polymorph.2da SPELL1-3), shown as three slots above the quickbar while
/// polymorphed. They are deliberately not normal quickbar slots: they exist only for the current form and are
/// refreshed from AbilityBook.FormAbilities when the form changes.
/// </summary>
public partial class FormAbilityBar : Control
{
    public required ClientSession Session;
    public required SpellCasting Casting;

    const float SlotSize = 52f, Gap = 5f;
    AbilityBook _book = null!;
    AbilityUser _user = null!;
    int _last = int.MinValue;
    int _hover = -1;

    public override void _Ready()
    {
        (_book, _user) = AbilityServices.For(Session, Casting);
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = " ";
        CustomMinimumSize = new Vector2(SlotSize * 3 + Gap * 2, SlotSize);
        _book.Changed += QueueRedraw;
        TreeExiting += () => _book.Changed -= QueueRedraw;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        int state = HashCode.Combine(_book.Polymorphed, _book.FormAbilities.Length,
            _book.FormAbilities.ElementAtOrDefault(0), _book.FormAbilities.ElementAtOrDefault(1), _book.FormAbilities.ElementAtOrDefault(2));
        if (state != _last)
        {
            _last = state;
            Visible = _book.Polymorphed;
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        using var hudSurface = Palette.On(Surface.Hud);
        for (int i = 0; i < 3; i++)
        {
            int spell = i < _book.FormAbilities.Length ? _book.FormAbilities[i] : -1;
            var rect = new Rect2(i * (SlotSize + Gap), 0, SlotSize, SlotSize);
            var bg = spell >= 0
                ? Palette.Bg1 with { A = _hover == i ? 0.98f : 0.86f }
                : Palette.Bg0 with { A = 0.55f };
            DrawStyleBox(Styles.Box(bg, Palette.RadiusSmall, _hover == i ? Palette.AccentBright : Palette.AccentDim, 1, 2), rect);
            if (spell < 0) continue;
            var slot = new BarSlot { Kind = "spell", Id = spell, Class = 255, Arg = "form" };
            var look = _user.Look(slot);
            SlotArt.DrawIcon(this, Session.Content, look, rect.Grow(-3), look.Usable ? Colors.White : new Color(0.55f, 0.52f, 0.5f));
            // No slot number: it would read as uses left.
            if (look.Uses < 0)
                DrawString(ThemeDB.FallbackFont, rect.Position + new Vector2(rect.Size.X - 15, rect.Size.Y - 6), "∞",
                    HorizontalAlignment.Left, -1, 15, Palette.TextSecondary);
            if (!look.Usable)
                DrawStyleBox(Styles.Box(new Color(0, 0, 0, 0.42f), Palette.RadiusSmall - 2, null, 0, 0), rect.Grow(-3));
        }
    }

    public override GodotObject? _MakeCustomTooltip(string forText)
    {
        if (_hover < 0 || _hover >= _book.FormAbilities.Length) return null;
        int spell = _book.FormAbilities[_hover];
        if (spell < 0) return null;
        var slot = new BarSlot { Kind = "spell", Id = spell, Class = 255, Arg = "form" };
        var look = _user.Look(slot);
        var info = Casting.Info.GetValueOrDefault(spell);
        Texture2D? icon = null;
        if (look.Icons.Length > 0 && Session.Content?.Textures.Get(look.Icons[0]) is { } tex) icon = tex.Texture;
        var rows = new List<(string Label, string Value, Color? Color)>();
        if (info != null)
        {
            rows.Add((UiLanguage.T("Target"), TargetText(info.TargetType), null));
            rows.Add((UiLanguage.T("Type"), UiLanguage.T(info.Hostile ? "Hostile" : "Friendly or neutral"), null));
        }
        return Tip.Card(look.Name, UiLanguage.T(look.Usable ? "Form ability" : "Form ability (can't be used now)"),
            UiLanguage.T("This form's own ability; it goes when you change back or change form. It uses no spell slots."), icon, rows,
            footer: look.Usable ? UiLanguage.T("Click to cast") : null);
    }

    static string TargetText(int types) => UiLanguage.T((types & 0x3F) switch
    {
        0 or 1 => "Yourself",
        var t when (t & 2) != 0 => "creature",
        var t when (t & 4) != 0 => "area",
        var t when (t & 8) != 0 => "item",
        var t when (t & 16) != 0 => "door",
        _ => "placeable",
    });

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion motion) { _hover = IndexAt(motion.Position); QueueRedraw(); return; }
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) return;
        int index = IndexAt(click.Position);
        if (index < 0 || index >= _book.FormAbilities.Length) return;
        int spell = _book.FormAbilities[index];
        if (spell < 0) return;
        _user.Use(new BarSlot { Kind = "spell", Id = spell, Class = 255, Arg = "form" });
        AcceptEvent();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit) { _hover = -1; QueueRedraw(); }
    }

    int IndexAt(Vector2 point)
    {
        if (point.Y < 0 || point.Y > SlotSize) return -1;
        int i = (int)(point.X / (SlotSize + Gap));
        return i is >= 0 and < 3 && point.X - i * (SlotSize + Gap) <= SlotSize ? i : -1;
    }
}
