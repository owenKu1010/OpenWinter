using System.Security.Cryptography;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Editor.Storage;

// openwinter-editor-tool roundtrip <module-or-folder>... [--work <folder>] [--out <report.txt>] [--no-probe]
//
// Opens each module read-only and checks that the editor's storage layer would not damage it:
//   - saving with no change gives the same bytes as the file;
//   - every GFF resource parses, and laid out afresh it parses back to the same tree;
//   - (probe) changing one string and saving a copy into the work folder leaves every other
//     resource byte-identical and changes only that string.
// Nothing is ever written beside the modules.

if (args.Length > 0 && args[0] == "set-text") return OpenWinter.Editor.Tool.SetText.Run(args);
if (args.Length > 3 && args[0] == "tiles-check") return OpenWinter.Editor.Tool.TilesCheck.Run(args);
if (args.Length > 0 && args[0] == "convert") return OpenWinter.Editor.Tool.ConvertModule.Run(args);
if (args.Length < 2 || args[0] != "roundtrip")
{
    Console.Error.WriteLine("usage: openwinter-editor-tool roundtrip <module-or-folder>... [--work <folder>] [--out <report.txt>] [--no-probe]");
    Console.Error.WriteLine("       " + OpenWinter.Editor.Tool.SetText.Usage);
    Console.Error.WriteLine("       " + OpenWinter.Editor.Tool.TilesCheck.Usage);
    Console.Error.WriteLine("       " + OpenWinter.Editor.Tool.ConvertModule.Usage);
    return 2;
}

var inputs = new List<string>();
string work = Path.Combine(Path.GetTempPath(), "openwinter-editor-tool");
string? outPath = null;
bool probe = true;
for (int i = 1; i < args.Length; i++)
{
    if (args[i] == "--work") work = args[++i];
    else if (args[i] == "--out") outPath = args[++i];
    else if (args[i] == "--no-probe") probe = false;
    else inputs.Add(args[i]);
}

var files = new List<string>();
foreach (var input in inputs)
{
    if (Directory.Exists(input))
        files.AddRange(Directory.EnumerateFiles(input).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".mod" or ".nwm" or ".erf" or ".hak").OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
    else files.Add(input);
}
Directory.CreateDirectory(work);

var report = new StringBuilder();
void Line(string s)
{
    Console.WriteLine(s);
    report.AppendLine(s);
}

var total = new Tally();
int failedModules = 0;
foreach (var file in files)
{
    var t = new Tally();
    var problems = new List<string>();
    try
    {
        Check(file, t, problems);
    }
    catch (Exception e)
    {
        problems.Add($"cannot open: {e.GetType().Name}: {e.Message}");
        t.Unopened = 1;
    }
    bool ok = problems.Count == 0;
    if (!ok) failedModules++;
    Line($"{(ok ? "OK  " : "FAIL")} {Path.GetFileName(file)}  res={t.Resources} gff={t.Gff} sameLayout={t.GffSameLayout} packed={t.GffPacked} locSize={t.GffLocSize} archive={(t.ArchiveCanonical == 1 ? "canonical" : "kept-as-is")} text[{t.TextSummary()}] => {t.Verdict()}{(t.Probed > 0 ? " probe=ok" : "")}");
    foreach (var p in problems.Take(20)) Line("     " + p);
    if (problems.Count > 20) Line($"     ... and {problems.Count - 20} more");
    total.Add(t);
}

Line("");
Line($"modules {files.Count}, failed {failedModules}, unopened {total.Unopened}");
Line($"resources {total.Resources}, gff {total.Gff}, gff unreadable {total.GffUnreadable}, gff tree changed by rewrite {total.GffTreeDiffers}");
Line($"gff identical after rewrite {total.GffSameLayout} ({Pct(total.GffSameLayout, total.Gff)}), packed field indices {total.GffPacked}, misstated text sizes {total.GffLocSize}");
Line($"archives in canonical layout {total.ArchiveCanonical} of {files.Count - total.Unopened}; no-change save identical {total.NoChangeIdentical} of {files.Count - total.Unopened}");
Line($"edit probes passed {total.Probed}, failed {total.ProbeFailed}, skipped {total.ProbeSkipped}");
Line($"texts: {total.TextSummary()}");
if (outPath != null) File.WriteAllText(outPath, report.ToString(), new UTF8Encoding(false));
return failedModules == 0 ? 0 : 1;

static string Pct(long a, long b) => b == 0 ? "-" : (100.0 * a / b).ToString("0.0") + "%";

static string Hash(Action<Stream> write)
{
    using var sha = SHA256.Create();
    using (var cs = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write)) write(cs);
    return Convert.ToHexString(sha.Hash!);
}

void Check(string file, Tally t, List<string> problems)
{
    var stamp = FileStamp.Of(file);
    using var erf = ErfArchive.Open(file);
    t.Resources = erf.Items.Count;

    if (Hash(s => erf.WriteTo(s)) == stamp.Sha256) t.NoChangeIdentical = 1;
    else problems.Add("saving with no change does not reproduce the file");
    if (Hash(s => erf.WriteTo(s, rebuild: true)) == stamp.Sha256) t.ArchiveCanonical = 1;

    ErfItem? probeItem = null;
    foreach (var item in erf.Items)
    {
        var data = erf.Read(item);
        if (!ModuleFile.LooksLikeGff(data)) continue;
        t.Gff++;
        string name = item.Name + "." + ResType.Extension(item.Type);
        GffDocument doc;
        try
        {
            doc = GffDocument.Load(data);
        }
        catch (GffFormatException e)
        {
            t.GffUnreadable++;
            problems.Add($"{name}: {e.Message}");
            continue;
        }
        if (doc.PackedFieldIndices) t.GffPacked++;
        if (doc.LocSizeMismatches > 0) t.GffLocSize++;
        if (!ReferenceEquals(doc.ToBytes(), data)) problems.Add($"{name}: reads as modified without a change");
        var rewritten = doc.Serialize();
        if (rewritten.AsSpan().SequenceEqual(data)) t.GffSameLayout++;
        try
        {
            var again = GffDocument.Load(rewritten);
            if (again.FileType != doc.FileType || !GffDocument.DeepEquals(again.Root, doc.Root))
            {
                t.GffTreeDiffers++;
                problems.Add($"{name}: rewritten file reads back as a different tree");
            }
        }
        catch (GffFormatException e)
        {
            t.GffTreeDiffers++;
            problems.Add($"{name}: rewritten file does not read back: {e.Message}");
        }
        bool hasText = false;
        foreach (var raw in GffDocument.Texts(doc.Root))
        {
            t.Text[(int)TextCodec.Detect(raw)]++;
            hasText |= raw.Length > 0;
        }
        if (hasText && probeItem == null) probeItem = item;
    }

    if (!probe || probeItem == null || problems.Count > 0) { t.ProbeSkipped = 1; return; }
    try
    {
        Probe(file, probeItem, stamp);
        t.Probed = 1;
    }
    catch (Exception e)
    {
        t.ProbeFailed = 1;
        problems.Add($"edit probe on {probeItem.Name}: {e.GetType().Name}: {e.Message}");
    }
}

// Changes the first non-empty text of one resource, saves a copy, and compares the copy with the original.
void Probe(string file, ErfItem target, FileStamp stamp)
{
    int index = -1;
    string copy = Path.Combine(work, "probe" + Path.GetExtension(file));
    try
    {
        using (var module = ModuleFile.Open(file))
        {
            index = module.Archive.Items.FindIndex(i => i.Type == target.Type && i.NameRaw.AsSpan().SequenceEqual(target.NameRaw));
            Edit(module.Gff(module.Archive.Items[index]).Root);
            var changed = module.ChangedItems();
            if (changed.Count != 1) throw new InvalidDataException($"{changed.Count} resources marked changed, expected 1");
            if (File.Exists(copy)) File.Delete(copy);
            module.SaveCopy(copy);
        }
        if (!stamp.StillMatches(file) || FileStamp.Of(file).Sha256 != stamp.Sha256) throw new InvalidDataException("the original module changed");

        using var was = ErfArchive.Open(file);
        using var now = ErfArchive.Open(copy);
        if (was.Items.Count != now.Items.Count) throw new InvalidDataException("resource count differs");
        for (int i = 0; i < was.Items.Count; i++)
        {
            if (!was.Items[i].NameRaw.AsSpan().SequenceEqual(now.Items[i].NameRaw) || was.Items[i].Type != now.Items[i].Type)
                throw new InvalidDataException($"resource {i} renamed");
            byte[] a = was.Read(was.Items[i]), b = now.Read(now.Items[i]);
            if (i != index)
            {
                if (!a.AsSpan().SequenceEqual(b)) throw new InvalidDataException($"untouched resource '{was.Items[i].Name}' changed");
                continue;
            }
            var expect = GffDocument.Load(a);
            Edit(expect.Root);
            if (!GffDocument.DeepEquals(expect.Root, GffDocument.Load(b).Root)) throw new InvalidDataException("the edited resource differs beyond the edit");
        }
    }
    finally
    {
        if (File.Exists(copy)) File.Delete(copy);
    }
}

static bool Edit(GffStruct node)
{
    foreach (var f in node.Fields)
    {
        switch (f.Value)
        {
            case byte[] raw when f.Type == GffType.String && raw.Length > 0:
                f.Value = Append(raw);
                return true;
            case GffLocString loc:
                foreach (var text in loc.Texts)
                    if (text.Raw.Length > 0) { text.Raw = Append(text.Raw); return true; }
                break;
            case GffStruct s when Edit(s): return true;
            case List<GffStruct> list:
                foreach (var s in list)
                    if (Edit(s)) return true;
                break;
        }
    }
    return false;
}

static byte[] Append(byte[] raw) => [.. raw, (byte)' ', (byte)'+'];

sealed class Tally
{
    public long Resources, Gff, GffUnreadable, GffTreeDiffers, GffSameLayout, GffPacked, GffLocSize;
    public long ArchiveCanonical, NoChangeIdentical, Probed, ProbeFailed, ProbeSkipped, Unopened;
    public long[] Text = new long[7];

    public void Add(Tally o)
    {
        Resources += o.Resources; Gff += o.Gff; GffUnreadable += o.GffUnreadable; GffTreeDiffers += o.GffTreeDiffers;
        GffSameLayout += o.GffSameLayout; GffPacked += o.GffPacked; GffLocSize += o.GffLocSize; ArchiveCanonical += o.ArchiveCanonical;
        NoChangeIdentical += o.NoChangeIdentical; Probed += o.Probed; ProbeFailed += o.ProbeFailed;
        ProbeSkipped += o.ProbeSkipped; Unopened += o.Unopened;
        for (int i = 0; i < Text.Length; i++) Text[i] += o.Text[i];
    }

    public string TextSummary()
    {
        var parts = new List<string>();
        for (int i = 0; i < Text.Length; i++)
            if (Text[i] > 0) parts.Add($"{(TextKind)i}={Text[i]}");
        return string.Join(" ", parts);
    }

    public string Verdict()
    {
        var v = ModuleEncoding.Decide(Text);
        return v.Kind.ToString().ToLowerInvariant() + (v.Certain ? "" : "?");
    }
}
