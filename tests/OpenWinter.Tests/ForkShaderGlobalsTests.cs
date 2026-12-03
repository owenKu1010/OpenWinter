using System.Text.RegularExpressions;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// 发行包沿用上游的 OpenWinter.pck：project.godot 里本分支新增的着色器全局量必须由 ForkShaderGlobals 启动时补声明，
/// 否则打出来的包画面会坏（开发时从源码运行看不出来）。
/// </summary>
public class ForkShaderGlobalsTests
{
    /// <summary>上游 0.2.0 的 pck 里已经有的。换上游基底版本时跟着更新。</summary>
    static readonly string[] Upstream = { "keyhole_view", "keyhole_shape", "keyhole_floor" };

    static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "client", "project.godot"))) dir = dir.Parent;
        return dir!.FullName;
    }

    [Fact]
    public void Every_fork_shader_global_is_declared_at_startup()
    {
        var project = File.ReadAllText(Path.Combine(Root(), "client", "project.godot")).Replace("\r\n", "\n");
        var section = project[(project.IndexOf("[shader_globals]", StringComparison.Ordinal) + "[shader_globals]".Length)..];
        int next = section.IndexOf("\n[", StringComparison.Ordinal);
        if (next >= 0) section = section[..next];
        var declared = Regex.Matches(section, @"^(\w+)=\{\s*\n""type"": ""(\w+)""", RegexOptions.Multiline)
            .Where(m => !Upstream.Contains(m.Groups[1].Value)).ToList();
        Assert.NotEmpty(declared);
        Assert.All(declared, m => Assert.Contains(m.Groups[2].Value, new[] { "vec4", "sampler2D" }));

        var code = File.ReadAllText(Path.Combine(Root(), "client", "Rendering", "ForkShaderGlobals.cs"));
        IEnumerable<string> Ensured(string list) =>
            Regex.Matches(Regex.Match(code, list + @" = \{([^}]*)\}").Groups[1].Value, @"""(\w+)""").Select(m => m.Groups[1].Value);
        Assert.Equal(declared.Where(m => m.Groups[2].Value == "vec4").Select(m => m.Groups[1].Value).Order(), Ensured("Vectors").Order());
        Assert.Equal(declared.Where(m => m.Groups[2].Value == "sampler2D").Select(m => m.Groups[1].Value).Order(), Ensured("Textures").Order());

        Assert.Contains("ForkShaderGlobals.Ensure()", File.ReadAllText(Path.Combine(Root(), "client", "Main.cs")));
    }
}
