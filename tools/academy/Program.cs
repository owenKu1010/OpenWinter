// Builds the tutorial and test ground module from academy.json and scripts\, and checks it in the engine without a window.
//   academy build <out.mod>            writes the module, and <out>.points.json: every WP_/TG_/BT_ object and where it is
//   academy has <resref>...            says which of them exist as item, placeable, store or creature blueprints
//   academy list <ext> [prefix]         the original game's blueprints of a kind
//   academy show <resref>...            an item's name, a store's stock, or what a creature is
//   academy 2da <table>                the original game's table
//   academy stagecheck <stage.mod>    the stage templates: points on the ground, routes with a choice, copies, the scene table
//   academy check <out.mod> <folder>   a character enters, walks, reads the rules board, swims, saves and loads (writes only to <folder>)
// The module names the haks and the event scripts of the pack it runs with; it holds nothing of theirs.
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Content;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length < 2 || args[0] is not ("build" or "check" or "has" or "list" or "show" or "2da" or "corners" or "cat" or "stagecheck") || (args[0] == "check" && args.Length < 3))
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
if (args[0] == "show")
{
    var rm = new ResMan(paths);
    rm.AddBaseGame(includeUserOverride: false);
    string Item(string name) => rm.Read(name, ResType.FromExtension("uti")) is { } raw
        ? OpenWinter.Aurora.Formats.Gff.Read(raw) is var g ? $"{name}={g.GetLocString("LocalizedName").Resolve(rm.Talk)}" : "" : name + "=?";
    foreach (var name in args.Skip(1))
        if (rm.Read(name, ResType.FromExtension("utm")) is { } raw)
        {
            var g = OpenWinter.Aurora.Formats.Gff.Read(raw);
            Console.WriteLine($"{name} {g.GetLocString("LocName").Resolve(rm.Talk)}: " + string.Join(" | ", g.GetList("StoreList").Select(l =>
                string.Join(", ", l.GetList("ItemList").Select(i => i.GetString("InventoryRes")).Select(Item).Select(t => t[(t.IndexOf('=') + 1)..])))));
        }
        else if (rm.Read(name, ResType.FromExtension("utc")) is { } creature)
        {
            var g = OpenWinter.Aurora.Formats.Gff.Read(creature);
            var look = rm.TwoDA("appearance");
            int row = (int)g.GetInt("Appearance_Type");
            Console.WriteLine($"{name} {g.GetLocString("FirstName").Resolve(rm.Talk)}: race {g.GetInt("Race")}, size {look.Get(row, "SIZECATEGORY")}, look {row} {look.Get(row, "LABEL")}, classes " +
                string.Join(" ", g.GetList("ClassList").Select(c => $"{c.GetInt("Class")}:{c.GetInt("ClassLevel")}")) +
                $", hp {g.GetInt("HitPoints")}, Str {g.GetInt("Str")} Dex {g.GetInt("Dex")} Con {g.GetInt("Con")}, carries {string.Join(" ", g.GetList("Equip_ItemList").Select(i => $"{i.StructType}={i.GetString("EquippedRes")}"))}, scripts {g.GetString("ScriptSpawn")}/{g.GetString("ScriptAttacked")}");
        }
        else Console.WriteLine(Item(name));
    return 0;
}
if (args[0] == "2da")   // the original game's table
{
    var rm = new ResMan(paths);
    rm.AddBaseGame(includeUserOverride: false);
    var t = rm.TwoDA(args[1]);
    for (int r = 0; r < t.RowCount; r++) Console.WriteLine($"{r} " + string.Join(" ", t.Columns.Select(c => t.Get(r, c))));
    return 0;
}
if (args[0] == "corners")
{
    var rm = new ResMan(paths);
    rm.AddBaseGame(includeUserOverride: false);
    foreach (var k in Build.TilesByCorners(rm, args[1]).Keys.Where(k => k.Split(',').Distinct().Count() == 1)) Console.WriteLine(k);
    return 0;
}
if (args[0] == "cat")
{
    // academy cat <out-folder> <name.ext>...: copies base game resources out, to read a tileset's .set and the like.
    var rm = new ResMan(paths);
    rm.AddBaseGame(includeUserOverride: false);
    foreach (var name in args.Skip(2))
        if (rm.Read(Path.GetFileNameWithoutExtension(name), ResType.FromExtension(Path.GetExtension(name).TrimStart('.'))) is { } raw)
            File.WriteAllBytes(Path.Combine(args[1], name), raw);
        else Console.WriteLine(name + " missing");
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
if (args[0] == "stagecheck") return StageCheck.Run(paths, Path.GetFullPath(args[1]));
if (args[0] == "check") return Check.Run(paths, Path.GetFullPath(args[1]), Path.GetFullPath(args[2]));

string source = AppContext.BaseDirectory.TrimEnd('\\', '/');
while (!(File.Exists(Path.Combine(source, "academy.json")) && Directory.Exists(Path.Combine(source, "scripts"))))
    source = Path.GetDirectoryName(source) ?? throw new FileNotFoundException("academy.json");
return Build.Run(paths, source, Path.GetFullPath(args[1]), args.Length > 2 ? args[2] : "academy.json");
