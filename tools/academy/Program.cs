// Builds the tutorial and test ground module from academy.json and scripts\, and checks it in the engine without a window.
//   academy build <out.mod>            writes the module, and <out>.points.json: every WP_/TG_/BT_ object and where it is
//   academy has <resref>...            says which of them exist as item, placeable, store or creature blueprints
//   academy check <out.mod> <folder>   a character enters, walks, reads the rules board, swims, saves and loads (writes only to <folder>)
// The module names the haks and the event scripts of the pack it runs with; it holds nothing of theirs.
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Content;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length < 2 || args[0] is not ("build" or "check" or "has" or "list") || (args[0] == "check" && args.Length < 3))
{
    Console.Error.WriteLine("academy build <out.mod> | academy check <mod> <folder>");
    return 2;
}
var cfg = LocalConfig.Find() ?? throw new InvalidOperationException("config/local.json not found");
var paths = new GamePaths(cfg.GameRoot, Environment.GetEnvironmentVariable("OW_USER") ?? cfg.UserRoot, "cn");
if (args[0] == "list")
{
    var rm = new ResMan(paths);
    rm.AddBaseGame(includeUserOverride: false);
    foreach (var k in rm.All(ResType.FromExtension(args[1])).Select(k => k.ToString()).Where(n => args.Length < 3 || n.StartsWith(args[2], StringComparison.OrdinalIgnoreCase)).Distinct().Order()) Console.WriteLine(k);
    return 0;
}
if (args[0] == "has")
{
    var rm = new ResMan(paths);
    rm.AddBaseGame(includeUserOverride: false);
    foreach (var name in args.Skip(1))
        foreach (var ext in new[] { "uti", "utp", "utm", "utc" })
            if (rm.Read(name, ResType.FromExtension(ext)) != null) Console.WriteLine($"{name}.{ext}");
    return 0;
}
if (args[0] == "check") return Check.Run(paths, Path.GetFullPath(args[1]), Path.GetFullPath(args[2]));

string source = AppContext.BaseDirectory.TrimEnd('\\', '/');
while (!(File.Exists(Path.Combine(source, "academy.json")) && Directory.Exists(Path.Combine(source, "scripts"))))
    source = Path.GetDirectoryName(source) ?? throw new FileNotFoundException("academy.json");
return Build.Run(paths, source, Path.GetFullPath(args[1]));
