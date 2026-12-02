using System;
using System.Collections.Generic;
using System.IO;

namespace OpenWinter.Client;

/// <summary>
/// 客户端侧的「选装 mod」检测：游戏目录（或工作目录）下有 <c>mods/&lt;名字&gt;.txt</c> 即启用。
/// 刻意不做成对 <c>OpenWinter.Game.Mods</c> 的编译期依赖——这样客户端 DLL 与
/// 服务端/游戏 DLL 版本不一致时（有人只替换了一个文件），界面也不会抛 TypeLoadException。
/// </summary>
public static class Mods
{
    /// <summary>掷骰开卡（4d6 去最低）。默认关闭，属于选装 mod。</summary>
    public const string CharGenRoll = "chargen-roll";
    /// <summary>便利性调整（一小组可选规则，默认关）。装了 mods/convenience.txt 才出现。</summary>
    public const string Convenience = "convenience";

    static readonly Dictionary<string, bool> Cache = [];

    /// <summary>Rolling is offered: by the convenience option, or by its old marker file.</summary>
    public static bool MayRoll(Preferences.GameSettings s) => Enabled(CharGenRoll) || Enabled(Convenience) && s.Convenience.CharGenRoll;

    public static bool Enabled(string name)
    {
        if (Cache.TryGetValue(name, out bool on)) return on;
        on = Exists(name);
        Cache[name] = on;
        return on;
    }

    static bool Exists(string name)
    {
        foreach (string dir in Candidates())
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) continue;
                if (File.Exists(Path.Combine(dir, "mods", name + ".txt"))) return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
            }
        }
        return false;
    }

    static IEnumerable<string> Candidates()
    {
        string exe = Environment.ProcessPath ?? "";
        yield return exe.Length > 0 ? Path.GetDirectoryName(exe) ?? "" : "";
        yield return AppContext.BaseDirectory;
        yield return Directory.GetCurrentDirectory();
    }
}
