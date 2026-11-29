using Godot;
using OpenWinter.Client.Preferences;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI.Classic.Creation;

/// <summary>
/// 属性点的两种规则：NWN 经典点购（原版）与 D&amp;D 3.5 掷骰（4d6 去最低，掷 6 组，自行分配到属性）。
/// 种族加值照常自动叠加（把 12 放到敏捷、精灵会显示 14）。
/// </summary>
public partial class ClassicCharGen
{
    bool _rollMode;
    readonly List<int> _rollPool = new();
    readonly int[] _rollAssigned = new int[6];

    /// <summary>掷骰模式下的 6 个值来自 4d6 去最低（3.5 标准），按高到低排列。</summary>
    static int[] RollScores()
    {
        var values = new int[6];
        var rng = Random.Shared;
        for (int i = 0; i < 6; i++)
        {
            int a = rng.Next(1, 7), b = rng.Next(1, 7), c = rng.Next(1, 7), d = rng.Next(1, 7);
            int lowest = Math.Min(Math.Min(a, b), Math.Min(c, d));
            values[i] = a + b + c + d - lowest;
        }
        return values.OrderByDescending(v => v).ToArray();
    }

    void RollNow()
    {
        _rollPool.Clear();
        _rollPool.AddRange(RollScores());
        Array.Clear(_rollAssigned);
        SyncAbilitiesFromRoll();
    }

    /// <summary>把掷骰结果同步到 _n.Abilities（未分配的先按最低值占位，OK 由 Ready() 拦住）。</summary>
    void SyncAbilitiesFromRoll()
    {
        var m = Model;
        int min = m?.AbilityMin ?? 3;
        for (int i = 0; i < 6; i++) _n.Abilities[i] = _rollAssigned[i] > 0 ? _rollAssigned[i] : min;
        ResetPicks();
        Validate();
    }

    bool RolledAllAssigned() => _rollAssigned.All(v => v > 0);

    /// <summary>OK 是否可用：点购要把点数花完；掷骰要把 6 个值都放上去。</summary>
    bool AbilitiesReady(int pointsLeft) => !_rollMode ? pointsLeft == 0 : RolledAllAssigned();

    void SetRollMode(bool on)
    {
        if (_rollMode == on) return;
        _rollMode = on;
        Settings.Current.Gameplay.PnpCharGenRule = on ? 1 : 0;
        if (on) RollNow();
        else
        {
            // 回到点购：给一套合法的推荐分配，免得上一个模式留下的非法值卡住
            Array.Clear(_rollAssigned);
            _rollPool.Clear();
            RecommendAbilities();
        }
        RefreshScreen?.Invoke();
    }

    /// <summary>把一个掷骰值放到某个属性（已经有值就先退回池子）。</summary>
    void AssignRoll(int ability)
    {
        if (!_rollMode) return;
        if (_rollAssigned[ability] > 0)
        {
            _rollPool.Add(_rollAssigned[ability]);
            _rollAssigned[ability] = 0;
            _rollPool.Sort((x, y) => y.CompareTo(x));
            SyncAbilitiesFromRoll();
            RefreshScreen?.Invoke();
            return;
        }
        if (_rollPool.Count == 0) return;
        int v = _rollPool[0];
        _rollPool.RemoveAt(0);
        _rollAssigned[ability] = v;
        _abilitySelected = ability;
        SyncAbilitiesFromRoll();
        RefreshScreen?.Invoke();
    }

    // ------------------------------------------------------------------ 叠加界面

    PanelContainer? _rollPanel;
    HBoxContainer? _rollRow;
    Label? _rollHint;

    void EnsureRollUi(Control screen)
    {
        if (_rollPanel != null && IsInstanceValid(_rollPanel)) return;
        _rollPanel = new PanelContainer
        {
            AnchorLeft = 0, AnchorRight = 0, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = 16, OffsetRight = 372, OffsetTop = -150, OffsetBottom = -10,
        };
        _rollPanel.AddThemeStyleboxOverride("panel", Styles.Window(12));
        _rollPanel.MouseFilter = MouseFilterEnum.Stop;
        screen.AddChild(_rollPanel);

        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        _rollPanel.AddChild(col);

        var modes = new HBoxContainer();
        modes.AddThemeConstantOverride("separation", 6);
        col.AddChild(modes);
        var pointBuy = new Button { Text = UiLanguage.T("Ability rule: point buy (NWN)"), Flat = true };
        pointBuy.Pressed += () => SetRollMode(false);
        var rolled = new Button { Text = UiLanguage.T("Ability rule: rolled (3.5)"), Flat = true };
        rolled.Pressed += () => SetRollMode(true);
        modes.AddChild(pointBuy);
        modes.AddChild(rolled);
        _modePointBuy = pointBuy;
        _modeRolled = rolled;

        _rollRow = new HBoxContainer();
        _rollRow.AddThemeConstantOverride("separation", 4);
        col.AddChild(_rollRow);

        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 6);
        col.AddChild(bottom);
        var reroll = new Button { Text = UiLanguage.T("Reroll") };
        reroll.Pressed += () =>
        {
            if (!_rollMode) SetRollMode(true);
            else { RollNow(); RefreshScreen?.Invoke(); }
        };
        bottom.AddChild(reroll);
        _rollHint = new Label { Text = UiLanguage.T("Click an ability name, then a value to place it there; click a placed value to take it back."), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _rollHint.AddThemeFontSizeOverride("font_size", 12);
        bottom.AddChild(_rollHint);
    }

    Button? _modePointBuy, _modeRolled;

    void RefreshRollUi()
    {
        if (_rollPanel == null || !IsInstanceValid(_rollPanel)) return;
        if (_modePointBuy != null) _modePointBuy.Disabled = !_rollMode;
        if (_modeRolled != null) _modeRolled.Disabled = _rollMode;
        if (_rollRow == null) return;
        foreach (var child in _rollRow.GetChildren()) child.QueueFree();
        if (!_rollMode)
        {
            _rollRow.Visible = false;
            if (_rollHint != null) _rollHint.Text = UiLanguage.T("Point buy: spend points by the original rules (adjust with +/- above).");
            return;
        }
        _rollRow.Visible = true;
        if (_rollHint != null)
            _rollHint.Text = _rollPool.Count == 0 ? UiLanguage.T("All 6 values placed; you can go on.") : UiLanguage.T("Click an ability name, then a value to place it there; click a placed value to take it back.");
        // 已分配的也能点回来
        for (int i = 0; i < 6; i++)
            if (_rollAssigned[i] > 0)
            {
                int ability = i;
                var b = new Button { Text = UiLanguage.F("Take back {0}", _rollAssigned[i]) };
                b.Pressed += () => AssignRoll(ability);
                _rollRow.AddChild(b);
                break;
            }
        foreach (int v in _rollPool.ToList())
        {
            int value = v;
            var b = new Button { Text = value.ToString() };
            b.Pressed += () =>
            {
                int target = _abilitySelected >= 0 && _rollAssigned[_abilitySelected] == 0
                    ? _abilitySelected
                    : Array.FindIndex(_rollAssigned, x => x == 0);
                if (target < 0) return;
                _rollPool.Remove(value);
                _rollAssigned[target] = value;
                _abilitySelected = target;
                SyncAbilitiesFromRoll();
                RefreshScreen?.Invoke();
            };
            _rollRow.AddChild(b);
        }
    }
}
