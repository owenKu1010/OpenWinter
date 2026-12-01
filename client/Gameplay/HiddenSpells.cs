using Godot;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.Gameplay;

/// <summary>
/// 「收纳」起来的法术 / 灵能 / 招式：法术书、建角与升级的法术步骤、灵能与招式列表都可以把用不上的条目收进去，
/// 列表默认不再显示它们（不然一个好法术表里塞满占位的东西）。设置里按字符键存，例如 <c>s:123</c>（法术/灵能）、
/// <c>m:45</c>（招式/架势）——法术与招式的 id 空间不同，所以分开。
/// </summary>
public static class HiddenSpells
{
    /// <summary>法术与灵能（都是 spells.2da 的行）。</summary>
    public const string Spell = "s";
    /// <summary>招式与架势。</summary>
    public const string Maneuver = "m";

    /// <summary>本会话里是否「展开看已收纳」；不落盘（下次打开要主动点开才看得到）。</summary>
    public static bool Showing { get; set; }

    static string Key(string kind, int id) => $"{kind}:{id}";

    public static bool IsHidden(string kind, int id) => Settings.Current.Interface.HiddenSpells.Contains(Key(kind, id));

    /// <summary>藏起来 / 放出来；返回藏起来了没有。</summary>
    public static bool Toggle(string kind, int id)
    {
        bool hidden = false;
        Settings.Update(s =>
        {
            var list = s.Interface.HiddenSpells;
            string key = Key(kind, id);
            if (list.Contains(key)) list.Remove(key);
            else { list.Add(key); hidden = true; }
        });
        return hidden;
    }

    /// <summary>某一类里被收纳了多少个（用来在界面上显示数字）。</summary>
    public static int Count(string kind) => Settings.Current.Interface.HiddenSpells.Count(k => k.StartsWith(kind + ":", StringComparison.Ordinal));

    /// <summary>
    /// 「已收纳 N / 显示已收纳」那个开关按钮：收到列表头上一行，点它展开或收起。
    /// </summary>
    public static Control ToggleChip(string kind, Action changed)
    {
        int count = Count(kind);
        string text = Showing
            ? UiLanguage.T("Stop showing stored spells")
            : UiLanguage.F("Stored ({0})", count);
        var chip = Ui.Button(text, () =>
        {
            Showing = !Showing;
            changed();
        }, Showing ? "PrimaryButton" : "GhostButton");
        chip.AddThemeFontSizeOverride("font_size", Palette.FontSmall);
        chip.FocusMode = Control.FocusModeEnum.None;
        chip.TooltipText = Showing
            ? UiLanguage.T("Hold Ctrl and click a spell (or maneuver) to put it back into the list.")
            : UiLanguage.T("Hold Ctrl and click a spell (or maneuver) to hide it.");
        return chip;
    }
}
