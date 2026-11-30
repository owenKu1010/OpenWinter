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
            // 形态能力不消耗法术位/每日次数；不要画槽位序号，容易被误读成剩余次数。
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
            rows.Add(("目标", TargetText(info.TargetType), null));
            rows.Add(("类型", info.Hostile ? "敌对" : "友好 / 中性", null));
            rows.Add(("来源", "形态能力（polymorph.2da）", null));
        }
        return Tip.Card(look.Name, look.Usable ? "形态能力 · 点击使用" : "形态能力 · 当前不可用",
            "这是当前形态自带的临时能力；变回或换形态后消失。不占用普通法术位。", icon, rows,
            footer: look.Usable ? "点击施放" : "需要合法目标或其他条件");
    }

    static string TargetText(int types) => (types & 0x3F) switch
    {
        0 or 1 => "自身",
        _ when (types & 2) != 0 => "生物",
        _ when (types & 4) != 0 => "地面",
        _ when (types & 8) != 0 => "物品",
        _ when (types & 16) != 0 => "门",
        _ when (types & 32) != 0 => "可互动物件",
        _ => "特殊",
    };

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
