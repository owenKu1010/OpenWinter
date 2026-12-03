using Godot;

namespace OpenWinter.Client.Rendering;

/// <summary>
/// 本分支新增的着色器全局量。发行包沿用上游的 OpenWinter.pck（build/zh/make-release.ps1 只换 .NET 组件），
/// 写在 project.godot [shader_globals] 里的新项目到不了玩家手上：用到它的材质会读到别的数据（湿地面变成大片
/// 绿色色块、雾的尽头失效）。所以缺哪个就在启动时补声明哪个，要在任何材质编译之前。
/// 在 project.godot 里新增全局量时，这里要一起加（ForkShaderGlobalsTests 会检查）。
/// </summary>
public static class ForkShaderGlobals
{
    static readonly string[] Vectors = { "fog_cut", "ground_wet", "rain_cover_box" };
    static readonly string[] Textures = { "rain_cover" };

    public static void Ensure()
    {
        foreach (var name in Vectors)
            if (!ProjectSettings.HasSetting("shader_globals/" + name))
                RenderingServer.GlobalShaderParameterAdd(name, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        foreach (var name in Textures)
            if (!ProjectSettings.HasSetting("shader_globals/" + name))
                RenderingServer.GlobalShaderParameterAdd(name, RenderingServer.GlobalShaderParameterType.Sampler2D, new Variant());
    }
}
