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
    public const string Usage = "openwinter-editor-tool convert <module|folder>... [--prc8] [--pack | --no-pack] [--in-place | --out <folder>] [--force] [--edition] [--user <folder>] [--game <folder>]";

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
          convert <模组>... --edition --game <文件夹>      生成拓展包版副本到 modules/owpack（原文件不动）

          <模组>      .mod 文件的路径，或 modules 文件夹里的模组名；给文件夹就处理里面全部 .mod
          --edition   和开新游戏里勾「使用拓展包」一样：官方战役整套章节、系列模组各章一起另存；
                      游戏自带的没装 PRC8 的 DLC 改用它的 PRC8 版（优先汉化的）
          --force     有警告也照转（见说明文档；转出来的模组可能缺内容）
          --user      用户数据文件夹（默认：文档\Neverwinter Nights）
          --game      游戏安装文件夹（用来找装在游戏目录或创意工坊里的 hak；合并模组和 PRC8 都有的表也要它）
        """;

    public static int Run(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var inputs = new List<string>();
        bool? pack = null;
        bool prc8 = false, inPlace = false, force = false, edition = false;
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
            else if (a == "--edition") edition = true;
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
        if (edition && (prc8 || pack != null || inPlace || outDir != null || force))
            return Fail("--edition 单独用，不和其他转换选项一起。");
        if (edition && game == null) return Fail("--edition 要加 --game <游戏安装文件夹>。");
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
        // The original game's tables, for merging a module's tables with PRC8's; only with the game folder.
        using var baseGame = game == null ? null : new ResMan(paths);
        baseGame?.AddBaseGame(includeUserOverride: false);
        var installed = new InstalledFiles(FindHak, FindTlk, FindErf, baseGame == null ? null : name => baseGame.Read(name, 2017));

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

        if (edition) return Editions(paths, files, installed);

        int converted = 0, already = 0, refused = 0, failed = 0;
        foreach (var file in files)
        {
            Console.WriteLine();
            Console.WriteLine(Path.GetFileName(file));
            try
            {
                using var module = ModuleFile.Open(file);
                // In memory only; nothing is written unless the whole conversion goes through.
                var result = ModuleConversion.Run(module, prc8, pack, force, installed);
                var first = result.Before;
                Console.WriteLine($"  现在：{ConversionText.Kind(first.Kind)}；文本表 {(first.Tlk.Length == 0 ? "（无）" : first.Tlk)}；hak {first.Haks.Count} 个");
                foreach (var n in result.Notes) Console.WriteLine("  " + ConversionText.Line(n));
                if (result.StoppedAt is { } at)
                {
                    refused++;
                    Console.WriteLine(at == ConversionStep.InstallPrc8
                        ? (result.StopIsFinal ? "  不能装 PRC8。" : "  没有装 PRC8（加 --force 可以照装，后果见上）。")
                        : (result.StopIsFinal ? "  不能转换。" : $"  没有{ConversionText.Step(at)}（加 --force 可以照转，后果见上）。"));
                    if (result.Steps.Count > 0) Console.WriteLine("  这个模组整个没有改动。");
                    continue;
                }
                if (result.Already) { already++; Console.WriteLine("  已经是要的样子，不用转。"); continue; }
                string what = ConversionText.Steps(result.Steps);
                var changes = result.Changes;
                if (!write) { converted++; Console.WriteLine($"  可以转换：{what}。"); continue; }

                if (outDir != null)
                {
                    Directory.CreateDirectory(outDir);
                    string target = Path.Combine(outDir, Path.GetFileName(file));
                    if (File.Exists(target)) { refused++; Console.WriteLine($"  没有转换：{target} 已经存在，请先移走。"); continue; }
                    ModuleConversion.WriteFiles(result, paths.UserFolder);
                    module.SaveCopy(target);
                    Console.WriteLine($"  已{what}，另存：{target}");
                }
                else
                {
                    ModuleConversion.WriteFiles(result, paths.UserFolder);
                    var saved = module.Save();
                    Console.WriteLine($"  已{what}。原文件备份在：{saved.Backup}");
                }
                foreach (var c in changes) Console.WriteLine("    " + c);
                foreach (var f in result.Files) Console.WriteLine($"    新文件：{Path.Combine(paths.UserFolder(f.Folder), f.Name)}");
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

    /// <summary>The pack editions of the given modules, as New Game makes them.</summary>
    static int Editions(GamePaths paths, List<string> files, InstalledFiles installed)
    {
        int failed = 0;
        foreach (var file in files)
        {
            Console.WriteLine();
            Console.WriteLine(Path.GetFileName(file));
            try
            {
                var plan = PackEdition.Plan(paths.UserFolder("modules"), paths.GameRoot, file, installed);
                var result = PackEdition.Build(paths.UserFolder, plan, installed, step => Console.WriteLine("  " + step));
                if (result.Problem != null) { failed++; Console.WriteLine("  " + result.Problem); continue; }
                foreach (var w in result.Warnings) Console.WriteLine("  " + w);
                Console.WriteLine(result.Written > 0 ? $"  新生成了 {result.Written} 个模组。" : "  不用生成。");
                Console.WriteLine($"  开这个：{result.Play}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                failed++;
                Console.WriteLine("  出错：" + e.Message);
            }
        }
        return failed > 0 ? 1 : 0;
    }

    static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine("用法：" + Usage);
        return 2;
    }
}
