// Builds the tutorial and test ground module from academy.json and scripts\, and checks it in the engine without a window.
//   academy build <out.mod>            writes the module, and <out>.points.json: every WP_/TG_/BT_ object and where it is
//   academy check <out.mod> <folder>   a character enters, walks, reads the rules board, swims, saves and loads (writes only to <folder>)
// The module names the haks and the event scripts of the pack it runs with; it holds nothing of theirs.
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Content;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length < 2 || args[0] is not ("build" or "check") || (args[0] == "check" && args.Length < 3))
{
    Console.Error.WriteLine("academy build <out.mod> | academy check <mod> <folder>");
    return 2;
}
var cfg = LocalConfig.Find() ?? throw new InvalidOperationException("config/local.json not found");
var paths = new GamePaths(cfg.GameRoot, Environment.GetEnvironmentVariable("OW_USER") ?? cfg.UserRoot, "cn");
if (args[0] == "check") return Check.Run(paths, Path.GetFullPath(args[1]), Path.GetFullPath(args[2]));

string source = AppContext.BaseDirectory.TrimEnd('\\', '/');
while (!(File.Exists(Path.Combine(source, "academy.json")) && Directory.Exists(Path.Combine(source, "scripts"))))
    source = Path.GetDirectoryName(source) ?? throw new FileNotFoundException("academy.json");
return Build.Run(paths, source, Path.GetFullPath(args[1]));
