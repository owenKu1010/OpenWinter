using OpenWinter.Aurora.Resources;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Tool;

/// <summary>
/// Changes one top-level text field of one resource and saves the module as a copy, for
/// checking by hand that the original toolset and the game still open what the editor saves.
/// The source module is only read.
/// </summary>
static class SetText
{
    public const string Usage = "openwinter-editor-tool set-text <module> <resource.ext> <Label> <text> --out <copy> [--encoding utf8|gbk|big5|western]";

    public static int Run(string[] args)
    {
        var rest = new List<string>();
        string? outPath = null, encoding = null;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length) outPath = args[++i];
            else if (args[i] == "--encoding" && i + 1 < args.Length) encoding = args[++i];
            else rest.Add(args[i]);
        }
        if (rest.Count != 4 || outPath == null)
        {
            Console.Error.WriteLine("usage: " + Usage);
            return 2;
        }
        string source = Path.GetFullPath(rest[0]), target = Path.GetFullPath(outPath);
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("--out must be a different file: this command never writes over its source.");
            return 2;
        }
        if (!ResKey.TryParse(rest[1], out var key))
        {
            Console.Error.WriteLine($"not a resource file name: {rest[1]}");
            return 2;
        }

        using var module = ModuleFile.Open(source);
        var item = module.Archive.Find(key.ResRef, key.Type);
        if (item == null)
        {
            Console.Error.WriteLine($"no resource {rest[1]} in the module");
            return 1;
        }
        TextKind? chosen = encoding?.ToLowerInvariant() switch
        {
            null => null,
            "utf8" or "utf-8" => TextKind.Utf8,
            "gbk" => TextKind.Gbk,
            "big5" => TextKind.Big5,
            "western" => TextKind.Western,
            _ => throw new ArgumentException("unknown encoding: " + encoding),
        };
        if (chosen != null) module.TextEncoding = chosen.Value;
        var verdict = module.Encoding;
        Console.WriteLine($"module text: utf8={verdict.Utf8} gbk={verdict.Gbk} big5={verdict.Big5} gbk-or-big5={verdict.GbkOrBig5} western={verdict.Western} => {verdict.Kind}{(verdict.Certain ? "" : " (uncertain)")}");
        Console.WriteLine($"writing in: {module.TextEncoding}");

        var field = module.Gff(item).Root.Find(rest[2]);
        byte[] raw;
        try
        {
            raw = TextCodec.Encode(rest[3], module.TextEncoding);
        }
        catch (System.Text.EncoderFallbackException)
        {
            Console.Error.WriteLine($"the text has characters {module.TextEncoding} cannot hold; choose another with --encoding");
            return 1;
        }
        switch (field?.Value)
        {
            case byte[] when field.Type == GffType.String:
                field.Value = raw;
                break;
            case GffLocString loc:
                if (loc.Texts.Count > 0) loc.Texts[0].Raw = raw;
                else loc.Texts.Add(new GffLocText { Id = 0, Raw = raw });
                break;
            default:
                Console.Error.WriteLine($"{rest[1]} has no top-level text field '{rest[2]}'");
                return 1;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target)) File.Delete(target);
        module.SaveCopy(target);
        Console.WriteLine($"saved {target} ({new FileInfo(target).Length} bytes); changed resources: {string.Join(", ", module.ChangedItems().Select(i => i.Name + "." + ResType.Extension(i.Type)))}");
        return 0;
    }
}
