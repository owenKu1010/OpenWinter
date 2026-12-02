using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// 哪些界面允许鼠标「穿透」到地面。
///
/// OW 的世界点击走 <c>Interaction._UnhandledInput</c>：只要事件没被控件吃掉，就会去点地面/点物体，
/// 于是角色跑起来。而 <see cref="Control.MouseFilterEnum.Pass"/> / <see cref="Control.MouseFilterEnum.Ignore"/>
/// 的控件恰恰不吃事件——窗口标题栏、对话面板、聊天栏、快捷施法栏都是这样，所以点它们会连带把角色走位。
///
/// 现在的规则：鼠标下面只要有界面（且不是下面这两个），世界点击就不处理。
/// 仍然保留穿透的只有 **快捷施法栏** 与 **聊天栏**（含输入行），做法是给它们打
/// <see cref="PassThroughGroup"/> 标记，子控件自动继承。
/// </summary>
public static class UiPointer
{
    public const string PassThroughGroup = "ui_world_passthrough";
    /// <summary>显式屏蔽穿透：标了这个的子树即使祖先允许穿透，也不穿透（比如快捷施法栏里的按钮）。</summary>
    public const string BlockGroup = "ui_world_block";

    /// <summary>标记这个控件（及其整棵子树）允许点击穿透到地面。</summary>
    public static void MarkPassThrough(Control c) => c.AddToGroup(PassThroughGroup);

    /// <summary>标记这个控件（及其子树）不许穿透，优先于祖先的 <see cref="PassThroughGroup"/>。</summary>
    public static void MarkBlocks(Control c) => c.AddToGroup(BlockGroup);

    /// <summary>鼠标下的控件是否允许穿透（就近的标记优先：屏蔽 &gt; 穿透 &gt; 祖先）。</summary>
    public static bool IsPassThrough(Control? c)
    {
        for (var n = c; n != null; n = n.GetParent() as Control)
        {
            if (n.IsInGroup(BlockGroup)) return false;
            if (n.IsInGroup(PassThroughGroup)) return true;
        }
        return false;
    }

    /// <summary>
    /// 世界点击是否该被界面吃掉。<paramref name="pointerOverride"/> 非空表示这是脚本/测试在指定位置点击，不走遮挡判断。
    /// </summary>
    public static bool BlocksWorld(Control? hovered, Vector2? pointerOverride = null) =>
        pointerOverride == null && hovered != null && !IsPassThrough(hovered);

    /// <summary>
    /// 鼠标下面是否压着界面。滚轮这类「界面优先」的输入用它判断：
    /// 只要指针在界面上，滚轮就不该去缩放 3D 世界（列表滚到顶/底时也一样）。
    /// </summary>
    public static bool IsOverUi(Viewport viewport) => viewport.GuiGetHoveredControl() != null;
}
