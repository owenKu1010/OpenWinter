using Godot;
using OpenWinter.Client.Gameplay;

namespace OpenWinter.Client.UI;

/// <summary>
/// 回合制行动范围（脚下半透明圆）：**两段**。数据来自状态通道（<see cref="TurnFeed"/> 的 turn:move 行）。
/// 构想取自贡献者 woodheader358 的 TurnRange，按本分支的移动预算重写；走完额度（含标准动作那一段）就锁 WASD 和按住鼠标走位，并把踏步动作切回站立（使用者 2026-12-05 要求）；服务端另有挡回原位。
/// <list type="bullet">
/// <item>内圈 = 这一回合「移动动作」还能走的距离；</item>
/// <item>外圈 = 再加上「标准动作」还能换来的那一次（移动动作没用完时几乎看不见；标准动作一旦用掉就整段消失）。</item>
/// </list>
/// 移动动作用完、标准动作还在时，外圈整段**亮起来**（这时再走就会花标准动作）。
/// <para>
/// 观感参数是主人按实机调好的固定值（选项里的滑杆已删除）。
/// 尺寸是**一次性**算出来的：每回合只在「轮次/行动者变了」时重新锚定，之后每帧按玩家实际走开的距离扣减，
/// 不会再被 0.2 秒一次的推送反复重建（那样看起来像「构建两次」）。
/// </para>
/// </summary>
public partial class TurnRange : Node
{
    public required ClientSession Session;
    const float MetresPerFoot = 0.3048f;

    // 观感参数（主人调好的值）
    /// <summary>圆盘离地高度（米）。</summary>
    const float Lift = 0.10f;
    /// <summary>内圈（移动动作）描边亮度。</summary>
    const float RingAlpha = 0.05f;
    /// <summary>内圈填充亮度（0 = 不填）。</summary>
    const float FillAlpha = 0f;
    /// <summary>外圈没激活（还留着标准动作那一段）时的整体透明度。</summary>
    const float DimAlpha = 0.15f;
    /// <summary>外圈激活（移动动作真用完）时的整体透明度。</summary>
    const float LitAlpha = 0.99f;
    /// <summary>圆环描边的粗细（占半径的比例）。</summary>
    const float RingWidth = 0.015f;

    MeshInstance3D? _inner, _outer;
    float _moveFeet, _totalFeet;
    bool _active, _standard;

    /// <summary>本回合的锚：收到这份数据时玩家站在哪、还剩多少。只在换回合/换人时重置。</summary>
    Vector3 _anchor;
    float _anchorMove, _anchorTotal;
    /// <summary>当前锚定的回合（行动者 id + 轮次），变了才重新锚定。</summary>
    string _anchorKey = "";

    static readonly Shader Code = new()
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
            uniform vec4 tint : source_color = vec4(1.0, 1.0, 1.0, 1.0);
            uniform float ring_alpha = 0.05;
            uniform float fill_alpha = 0.0;
            uniform float ring_width = 0.015;

            void fragment() {
                vec2 d = UV - 0.5;
                float r = length(d) * 2.0;
                float inner = 1.0 - ring_width;
                float ring = smoothstep(inner, inner + ring_width * 0.5, r) * (1.0 - smoothstep(1.0 - ring_width * 0.5, 1.0, r));
                float fill = (1.0 - smoothstep(0.0, 1.0, r)) * fill_alpha * 3.0 + (1.0 - smoothstep(0.85, 1.0, r)) * fill_alpha * 2.0;
                ALBEDO = tint.rgb;
                ALPHA = max(ring * ring_alpha, fill) * tint.a;
            }
            """,
    };

    public override void _Ready()
    {
        TurnFeed.Changed += OnFeed;
        _inner = MakeDisc(new Color(1f, 1f, 1f));
        _outer = MakeDisc(new Color(0.78f, 0.78f, 0.78f));
    }

    public override void _ExitTree()
    {
        Gameplay.PlayerInput.MovementLock = false;
        TurnFeed.Changed -= OnFeed;
        _inner?.QueueFree();
        _outer?.QueueFree();
    }

    MeshInstance3D MakeDisc(Color tint)
    {
        var material = new ShaderMaterial { Shader = Code };
        material.SetShaderParameter("tint", tint);
        material.SetShaderParameter("ring_alpha", RingAlpha);
        material.SetShaderParameter("fill_alpha", FillAlpha);
        material.SetShaderParameter("ring_width", RingWidth);
        var node = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(1, 1) },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        Session.Space.AddChild(node);
        return node;
    }

    void OnFeed()
    {
        var mv = TurnFeed.Move;
        _active = TurnFeed.Active && mv != null && (mv.Arg & TurnFeed.MyTurn) != 0;
        _moveFeet = mv != null ? (float)mv.Current : 0f;
        _totalFeet = mv != null ? (float)mv.Max : 0f;
        _standard = mv != null && (mv.Arg & TurnFeed.StandardFree) != 0;
        if (!_active) { _anchorKey = ""; return; }
        // Anchored once a turn (whose turn, which round); later messages only correct upwards, so the ring does not jump.
        uint who = TurnFeed.Order.Where(r => (r.Arg & TurnFeed.RowCurrent) != 0).Select(r => r.Objects.FirstOrDefault()).FirstOrDefault();
        int round = (int)(TurnFeed.Order.FirstOrDefault()?.Sub ?? 0);
        string key = $"{who}:{round}";
        var pos = Session.Controlled is { } view && IsInstanceValid(view) ? view.Position : Vector3.Zero;
        if (key != _anchorKey)
        {
            _anchorKey = key;
            _anchor = pos;
            _anchorMove = _moveFeet;
            _anchorTotal = _totalFeet;
            return;
        }
        float walked = _anchor == Vector3.Zero ? 0f : (pos - _anchor).Length() / MetresPerFoot;
        if (_moveFeet > Math.Max(0f, _anchorMove - walked) + 0.5f || _totalFeet > Math.Max(0f, _anchorTotal - walked) + 0.5f)
        {
            _anchor = pos;
            _anchorMove = _moveFeet;
            _anchorTotal = _totalFeet;
        }
    }

    public override void _Process(double delta)
    {
        var me = Session.Controlled;
        if (me == null || !IsInstanceValid(me))
        {
            Gameplay.PlayerInput.MovementLock = false;
            if (_inner != null) _inner.Visible = false;
            if (_outer != null) _outer.Visible = false;
            return;
        }
        float walked = _anchor == Vector3.Zero ? 0f : (me.Position - _anchor).Length() / MetresPerFoot;
        float moveFeet = Math.Max(0f, _anchorMove - walked);
        float totalFeet = Math.Max(0f, _anchorTotal - walked);
        // Out of movement altogether (the standard action's second move included): no more walking input, and the stepping stops
        // at once, in the combat stance.
        bool lockNow = _active && totalFeet <= 0.05f;
        if (lockNow && !Gameplay.PlayerInput.MovementLock && me is Views.CreatureView cv && cv.Animator is { } an)
        {
            an.SetDrive(Net.MovementMode.Stand);
            an.StopGesture();
        }
        Gameplay.PlayerInput.MovementLock = lockNow;
        if (_inner == null || _outer == null) return;
        bool show = _active && totalFeet > 0.05f && me.Visible;
        var basis = new Basis(new Vector3(1, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 1, 0));
        var at = me.Position + new Vector3(0, 0, Lift);
        bool outerLit = moveFeet <= 0.05f;   // 移动动作真的用完才点亮外圈
        // 外圈：含标准动作的总距离
        if (show && _standard && totalFeet > moveFeet + 0.05f)
        {
            _outer!.Visible = true;
            _outer.Basis = basis;
            _outer.Scale = new Vector3(totalFeet * MetresPerFoot * 2f, 1f, totalFeet * MetresPerFoot * 2f);
            _outer.Position = at;
            if (_outer.MaterialOverride is ShaderMaterial om)
                om.SetShaderParameter("tint", outerLit ? new Color(1f, 1f, 1f, LitAlpha) : new Color(0.78f, 0.78f, 0.78f, DimAlpha));
        }
        else _outer!.Visible = false;
        // 内圈：只剩移动动作的那一段
        if (show && moveFeet > 0.05f)
        {
            _inner!.Visible = true;
            _inner.Basis = basis;
            _inner.Scale = new Vector3(moveFeet * MetresPerFoot * 2f, 1f, moveFeet * MetresPerFoot * 2f);
            _inner.Position = at;
        }
        else _inner!.Visible = false;
    }
}
