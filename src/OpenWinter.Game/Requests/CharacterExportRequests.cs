using System.IO;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;

namespace OpenWinter.Game.Requests;

/// <summary>
/// 导出角色（暂停菜单 → 导出角色）：把当前操控的角色写成一个 **BIC**，放进
/// <c>&lt;userdata&gt;/localvault/</c>。
///
/// 文件名带**等级 + 日期**（<c>mazov_5_1129.bic</c>），所以同一个角色在不同阶段导出的几份
/// 会并存、互不覆盖；万一同一天同一级导两次，就再补一个字母后缀（a、b、c…）。
/// 名字总长控制在 16 字符以内（NWN 的 resref 上限，作为角色文件引用时不会截断）。
///
/// 别人拿到这个 .bic 丢进自己的 <c>userdata/localvault</c> 就能在角色选择界面里看到并选用
/// （客户端 <c>CharacterSelectPanel.ReadLocalVault</c> 扫的就是这个目录）。
/// </summary>
public static class CharacterExportRequests
{
    public const string LocalVaultFolder = "localvault";

    /// <summary>角色文件名的上限（NWN resref 是 16 字节）。</summary>
    const int MaxNameLength = 16;

    [ClientRequest("export-character")]
    static void Export(Request r)
    {
        var w = r.World;
        var pc = r.Player;
        var c = pc.Player?.PlayerCreature ?? pc;

        // 真实用户目录（不是开发沙箱）：角色选择界面扫的就是这里。
        var dir = Path.Combine(w.Resources.Paths.UserRoot, LocalVaultFolder);
        Directory.CreateDirectory(dir);

        var root = ObjectSerializer.CreatureGff(w, c, 0xFFFFFFFF, asCharacter: true);
        var path = Path.Combine(dir, UniqueName(w, c, dir) + ".bic");
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, Gff.Write(root, "BIC "));
        File.Move(temp, path, overwrite: true);

        w.Output?.SendMessage(pc, $"Character exported: {path}");
    }

    /// <summary>
    /// 文件名：<c>&lt;名字&gt;_&lt;等级&gt;_&lt;月日&gt;</c>，重名时补 a/b/c…
    /// 名字取 ASCII 字母数字（中文名退化成 uuid 前 4 位），整体不超过 16 字符。
    /// </summary>
    static string UniqueName(World w, Creature c, string dir)
    {
        var talk = w.Resources.Talk;
        string raw = c.Name.Resolve(talk);
        var ascii = new string(raw.Where(char.IsAsciiLetterOrDigit).ToArray()).ToLowerInvariant();
        if (ascii.Length == 0)
        {
            string uuid = new(w.System<PersistenceSystem>().GetUuid(c).Where(char.IsAsciiLetterOrDigit).ToArray());
            ascii = uuid.Length >= 4 ? "c" + uuid[..4].ToLowerInvariant() : "char";
        }

        int level = Math.Max(0, c.Classes.Sum(cc => cc.Level));
        string tag = $"_{level}_{DateTime.Now:MMdd}";
        int room = Math.Max(1, MaxNameLength - tag.Length);
        string stem = ascii.Length > room ? ascii[..room] : ascii;
        string name = stem + tag;

        if (!File.Exists(Path.Combine(dir, name + ".bic"))) return name;
        for (char suffix = 'a'; suffix <= 'z'; suffix++)
        {
            string candidate = stem[..Math.Min(stem.Length, MaxNameLength - tag.Length - 1)] + tag + suffix;
            if (!File.Exists(Path.Combine(dir, candidate + ".bic"))) return candidate;
        }
        // 极端的同一天同级反复导出：退回数字序号。
        for (int i = 1; i < 100; i++)
        {
            string prefix = $"{stem}_{i}";
            if (prefix.Length + tag.Length > MaxNameLength) prefix = prefix[..Math.Max(1, MaxNameLength - tag.Length)];
            string candidate = prefix + tag;
            if (!File.Exists(Path.Combine(dir, candidate + ".bic"))) return candidate;
        }
        return name;
    }
}
