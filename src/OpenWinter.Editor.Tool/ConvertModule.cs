using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Editor.Conversion;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Tool;

/// <summary>
/// The player's module converter: turns the class and race expansion pack on or off in PRC8 modules.
/// Without --pack or --no-pack it only reads and reports. What it prints is for players, so it is in Chinese.
/// </summary>
static class ConvertModule
{
    public const string Usage = "openwinter-editor-tool convert <module|folder>... [--prc8] [--pack | --no-pack] [--in-place | --out <folder>] [--force] [--user <folder>] [--game <folder>]";

    const string Help = """
        模组转换工具：把现有模组改成我们的版本。两个选项可以单独勾，也可以一起勾：

          --prc8      给原版规则的模组装上 PRC8（已经是 PRC8 的模组不受影响）
          --pack      开启「3版职业和种族拓展包」（模组要是 PRC8 的；和 --prc8 一起用就一步到位）
          --no-pack   关闭拓展包，改回 PRC8 原样

          convert <模组或文件夹>...                        只检查，不改任何文件
          convert <模组>... --prc8 --pack --in-place      装 PRC8 并开启拓展包，直接改原文件（先自动备份）
          convert <模组>... --prc8 --out <文件夹>          只装 PRC8，另存到别的文件夹（原文件不动）
          convert <模组>... --pack --in-place             PRC8 模组开启拓展包
          convert <模组>... --no-pack --in-place          关闭拓展包

          <模组>      .mod 文件的路径，或 modules 文件夹里的模组名；给文件夹就处理里面全部 .mod
          --force     有警告也照转（见说明文档；转出来的模组可能缺内容）
          --user      用户数据文件夹（默认：文档\Neverwinter Nights）
          --game      游戏安装文件夹（用来找装在游戏目录或创意工坊里的 hak）
        """;

    public static int Run(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var inputs = new List<string>();
        bool? pack = null;
        bool prc8 = false, inPlace = false, force = false;
        string? outDir = null, game = null;
        string user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Neverwinter Nights");
        for (int i = 1; i < args.Length; i++)
        {
            string a = args[i];
            if (a == "--pack") pack = true;
            else if (a == "--no-pack") pack = false;
            else if (a == "--prc8") prc8 = true;
            else if (a == "--in-place") inPlace = true;
            else if (a == "--force") force = true;
            else if (a == "--out" && i + 1 < args.Length) outDir = Path.GetFullPath(args[++i]);
            else if (a == "--user" && i + 1 < args.Length) user = Path.GetFullPath(args[++i]);
            else if (a == "--game" && i + 1 < args.Length) game = Path.GetFullPath(args[++i]);
            else if (a.StartsWith("--")) return Fail($"不认识的选项：{a}");
            else inputs.Add(a);
        }
        if (inputs.Count == 0)
        {
            Console.WriteLine(Help);
            return 2;
        }
        bool chosen = prc8 || pack != null;
        bool write = chosen && (inPlace || outDir != null);
        if (chosen && !write) return Fail("要转换请再加 --in-place（改原文件，自动备份）或 --out <文件夹>（另存）。三个选项都不加就只检查。");
        if (!chosen && (inPlace || outDir != null)) return Fail("请用 --prc8（装 PRC8）、--pack（开启拓展包）或 --no-pack（关闭拓展包）说明要转成哪一种。");
        if (inPlace && outDir != null) return Fail("--in-place 和 --out 只能选一个。");
        // Only checking: show what both options together would do.
        if (!chosen) { prc8 = true; pack = true; }

        var paths = new GamePaths(game ?? "", user);
        string? FindHak(string name) => paths.Hak(name) is { Length: > 0 } p && File.Exists(p) ? p : null;
        string? FindTlk(string name) => paths.Tlk(name) is { } p && File.Exists(p) ? p : null;
        string? FindErf(string name) => GamePaths.Find(paths.UserFolder("erf"), name + ".erf");

        var files = new List<string>();
        foreach (var input in inputs)
        {
            if (Directory.Exists(input))
                files.AddRange(Directory.EnumerateFiles(input, "*.mod").OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
            else if (File.Exists(input)) files.Add(Path.GetFullPath(input));
            else if (GamePaths.Find(paths.UserFolder("modules"), input.EndsWith(".mod", StringComparison.OrdinalIgnoreCase) ? input : input + ".mod") is { } named) files.Add(named);
            else return Fail($"找不到模组：{input}");
        }
        if (files.Count == 0) return Fail("没有找到任何 .mod 文件。");
        if (outDir != null && files.Any(f => string.Equals(Path.GetDirectoryName(Path.GetFullPath(f)), outDir, StringComparison.OrdinalIgnoreCase)))
            return Fail("--out 不能是模组原来所在的文件夹（会盖掉原文件）。要直接改原文件请用 --in-place。");

        int converted = 0, already = 0, refused = 0, failed = 0;
        foreach (var file in files)
        {
            Console.WriteLine();
            Console.WriteLine(Path.GetFileName(file));
            try
            {
                using var module = ModuleFile.Open(file);
                var changes = new List<string>();
                var steps = new List<string>();
                bool stopped = false;

                var first = Prc8Install.Inspect(module, FindHak, FindTlk, FindErf);
                Console.WriteLine($"  现在：{KindText(first.Kind)}；文本表 {(first.Tlk.Length == 0 ? "（无）" : first.Tlk)}；hak {first.Haks.Count} 个");
                if (prc8 && !first.Done)
                {
                    foreach (var f in first.Findings) Console.WriteLine("  " + (f.Blocks ? "问题：" : "提示：") + FindingText(f, true, true));
                    if (first.Blocked(force))
                    {
                        stopped = true;
                        Console.WriteLine(first.Findings.Any(f => f.Blocks && !f.CanForce) ? "  不能装 PRC8。" : "  没有装 PRC8（加 --force 可以照装，后果见上）。");
                    }
                    else
                    {
                        // In memory only; nothing is written unless the whole conversion goes through.
                        changes.AddRange(Prc8Install.Apply(module, FindErf(Prc8Install.AreaErf)));
                        steps.Add("装 PRC8");
                    }
                }
                if (!stopped && pack is { } want)
                {
                    var check = PackSwap.Inspect(module, want, FindHak, FindTlk);
                    foreach (var f in check.Findings.Where(f => f.Kind != FindingKind.MissingHak || first.Done))
                        Console.WriteLine("  " + (f.Blocks ? "问题：" : "提示：") + FindingText(f, want, false));
                    if (check.Done) { }
                    else if (check.Blocked(force))
                    {
                        stopped = true;
                        Console.WriteLine(check.Findings.Any(f => f.Blocks && !f.CanForce) ? "  不能转换。" : $"  没有{(want ? "开启" : "关闭")}拓展包（加 --force 可以照转，后果见上）。");
                    }
                    else
                    {
                        changes.AddRange(PackSwap.Apply(module, want));
                        steps.Add(want ? "开启拓展包" : "关闭拓展包");
                    }
                }
                if (stopped) { refused++; if (steps.Count > 0) Console.WriteLine("  这个模组整个没有改动。"); continue; }
                if (steps.Count == 0) { already++; Console.WriteLine("  已经是要的样子，不用转。"); continue; }
                string what = string.Join("、", steps);
                if (!write) { converted++; Console.WriteLine($"  可以转换：{what}。"); continue; }

                if (outDir != null)
                {
                    Directory.CreateDirectory(outDir);
                    string target = Path.Combine(outDir, Path.GetFileName(file));
                    if (File.Exists(target)) { refused++; Console.WriteLine($"  没有转换：{target} 已经存在，请先移走。"); continue; }
                    module.SaveCopy(target);
                    Console.WriteLine($"  已{what}，另存：{target}");
                }
                else
                {
                    var saved = module.Save();
                    Console.WriteLine($"  已{what}。原文件备份在：{saved.Backup}");
                }
                foreach (var c in changes) Console.WriteLine("    " + c);
                converted++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ErfFormatException or GffFormatException or SaveException or ArgumentException)
            {
                failed++;
                Console.WriteLine($"  出错，这个模组没有改动：{e.Message}");
            }
        }
        Console.WriteLine();
        Console.WriteLine($"共 {files.Count} 个模组：{(write ? "已转换" : "可以转换")} {converted}，本来就是 {already}，没有转换 {refused}，出错 {failed}。");
        if (write && converted > 0)
            Console.WriteLine("注意：转换前存的档里带着旧的模组内容，读旧档不会用到新转换的版本；要用新版本请开新游戏。");
        return failed > 0 ? 1 : refused > 0 ? 3 : 0;
    }

    static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine("用法：" + Usage);
        return 2;
    }

    static string KindText(ModuleKind kind) => kind switch
    {
        ModuleKind.Pack => "PRC8 + 拓展包",
        ModuleKind.Prc8 => "PRC8（没有拓展包）",
        _ => "原版规则（没有 PRC8）",
    };

    /// <param name="prc8">The finding is from installing PRC8, not from turning the pack on or off.</param>
    static string FindingText(Finding f, bool pack, bool prc8) => f.Kind switch
    {
        FindingKind.NotPrc8 => "这个模组没有用 PRC8（hak 列表里没有 prc8_2das）。拓展包是接在 PRC8 上的：请加 --prc8 先装 PRC8，或者用这个模组现成的 PRC8 版本。",
        FindingKind.OtherTlk => $"模组用的是自己合并过的文本表 {f.Subject}.tlk，不是 PRC8 的 {PackSwap.BaseTlk}.tlk。{(pack ? "照转的话文本表不会换，拓展包的职业、种族、专长名称和说明会显示成空白或错字。" : "文本表不会动。")}",
        FindingKind.Shadowed => $"排在前面的 {f.Subject}.hak 自带 {f.Tables.Count} 张拓展包改过的表（{Tables(f)}），游戏会用它的版本：拓展包在这些表里加的内容不会生效，可能和别的表对不上。",
        FindingKind.OwnTlk => $"模组有自己的文本表 {f.Subject}.tlk。一个模组只能用一个文本表，要装 PRC8 得先把它和 PRC8 的文本表合并成一个（本工具不做）。",
        FindingKind.Hidden => $"模组自己的 {f.Subject}.hak 带了 {f.Tables.Count} 张 PRC8 也有的表（{Tables(f)}）。PRC8 的 hak 排在最前面，游戏会用 PRC8 的版本：模组在这些表里加的东西（外观、物品、专长等）可能不见或对不上。",
        FindingKind.MissingFile => $"没有找到 {f.Subject}。{(prc8 ? "请先装好 PRC8（hak 放进 hak 文件夹、tlk 放进 tlk 文件夹、erf 放进 erf 文件夹）" : pack ? "请先装好拓展包（把 hak 放进 hak 文件夹、tlk 放进 tlk 文件夹）" : "请先装好 PRC8")}，否则转出来的模组开不了。",
        FindingKind.MissingHak => $"模组本来就要的 {f.Subject}.hak 没有找到（和这次转换无关，但缺了它模组内容会不全）。",
        _ => f.Kind.ToString(),
    };

    static string Tables(Finding f) => string.Join("、", f.Tables.Take(12)) + (f.Tables.Count > 12 ? " 等" : "");
}
