using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Conversion;

/// <summary>What a module is built on, by its hak list.</summary>
public enum ModuleKind
{
    /// <summary>No PRC8 rules hak: the original game's rules, or another rule set.</summary>
    Plain,
    /// <summary>PRC8 with its own rules hak.</summary>
    Prc8,
    /// <summary>PRC8 with the class and race expansion pack in place of the rules hak.</summary>
    Pack,
}

public enum FindingKind
{
    /// <summary>The module has no PRC8 rules hak, so there is nothing to put the pack in place of. Never forced.</summary>
    NotPrc8,
    /// <summary>The module's talk table is neither PRC8's nor the pack's (a merged one): the pack's texts would be missing.</summary>
    OtherTlk,
    /// <summary>A hak listed above the rules hak carries tables the pack changes; the pack's version would be hidden.</summary>
    Shadowed,
    /// <summary>A file the converted module needs is not installed.</summary>
    MissingFile,
    /// <summary>A hak the module already lists is not installed. Told, never blocks.</summary>
    MissingHak,
    /// <summary>Installing PRC8: the module has a talk table of its own, and a module has room for one. Never forced.</summary>
    OwnTlk,
    /// <summary>Installing PRC8: a hak of the module carries tables PRC8 carries too; PRC8's go on top and hide them.</summary>
    Hidden,
    /// <summary>Installing PRC8: the module's talk table is CEP's and is merged with PRC8's into a new one. Told, never blocks.</summary>
    MergedTlk,
    /// <summary>The tables the module's haks and the rules both carry are merged into a hak that goes on top. Told, never blocks.</summary>
    MergedTables,
    /// <summary>Turning the pack on: the module's own talk table, built on PRC8's, gets the pack's under it in a new one. Told, never blocks.</summary>
    MergedUnder,
}

/// <param name="Subject">The hak or talk table the finding is about.</param>
/// <param name="Tables">The tables hidden or merged. For <see cref="FindingKind.MergedTlk"/> and <see cref="FindingKind.MergedUnder"/>: the name of the merged talk table.</param>
/// <param name="Conflicts">Merged tables: cells both sides changed, where the rules' value was kept.</param>
/// <param name="LostRows">Merged tables: rows of the module's that gave way to a row of the rules' at the same number.</param>
public sealed record Finding(FindingKind Kind, string Subject, IReadOnlyList<string> Tables, int Conflicts = 0, int LostRows = 0)
{
    public bool Blocks => Kind is not (FindingKind.MissingHak or FindingKind.MergedTlk or FindingKind.MergedTables or FindingKind.MergedUnder);
    public bool CanForce => Kind is FindingKind.OtherTlk or FindingKind.Shadowed or FindingKind.MissingFile or FindingKind.Hidden;
}

/// <param name="Done">The module is already the way it was asked to be.</param>
public sealed record ModuleCheck(ModuleKind Kind, IReadOnlyList<string> Haks, string Tlk, bool Done, IReadOnlyList<Finding> Findings)
{
    public bool Blocked(bool force) => Findings.Any(f => f.Blocks && !(force && f.CanForce));
}

/// <summary>
/// Turns a PRC8 module into one that uses the class and race expansion pack, and back.
/// The pack is one hak and one talk table that stand in for PRC8's rules hak and talk table,
/// so the whole conversion is two names in module.ifo; nothing else in the module is touched.
/// </summary>
public static class PackSwap
{
    public const string BaseHak = "prc8_2das", PackHak = "prc8_2d5c";
    public const string BaseTlk = "prc8_consortium", PackTlk = "prc8_cons507cls";
    const ushort Ifo = 2014, TwoDa = 2017;

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    static string Text(byte[]? raw) => raw == null ? "" : Encoding.Latin1.GetString(raw).TrimEnd('\0', ' ');

    static GffStruct Root(ModuleFile module)
    {
        var item = module.Archive.Find("module", Ifo) ?? throw new InvalidDataException("the file has no module.ifo");
        return module.Gff(item).Root;
    }

    /// <summary>The fields that name the module's haks, highest priority first.</summary>
    static List<GffField> HakFields(GffStruct root)
    {
        var fields = new List<GffField>();
        foreach (var entry in root.GetList("Mod_HakList"))
            if (entry.Find("Mod_Hak") is { Type: GffType.String } f) fields.Add(f);
        // Modules from before the hak list have one hak, named at the top level.
        if (fields.Count == 0 && root.Find("Mod_Hak") is { Type: GffType.String, Value: byte[] { Length: > 0 } } single) fields.Add(single);
        return fields;
    }

    public static ModuleKind KindOf(IEnumerable<string> haks)
    {
        var kind = ModuleKind.Plain;
        foreach (var h in haks)
        {
            if (Same(h, PackHak)) return ModuleKind.Pack;
            if (Same(h, BaseHak)) kind = ModuleKind.Prc8;
        }
        return kind;
    }

    /// <summary>
    /// Reads the module and says what stands in the way of turning the pack on or off.
    /// <paramref name="findHak"/> and <paramref name="findTlk"/> give the installed file for a name, or null.
    /// </summary>
    public static ModuleCheck Inspect(ModuleFile module, bool pack, Func<string, string?> findHak, Func<string, string?> findTlk)
    {
        var root = Root(module);
        var haks = HakFields(root).Select(f => Text(f.Value as byte[])).ToList();
        string tlk = Text(root.GetRaw("Mod_CustomTlk"));
        var kind = KindOf(haks);
        var findings = new List<Finding>();
        string wantHak = pack ? PackHak : BaseHak, wantTlk = pack ? PackTlk : BaseTlk, fromTlk = pack ? BaseTlk : PackTlk;

        if (kind == ModuleKind.Plain)
        {
            if (pack) findings.Add(new Finding(FindingKind.NotPrc8, "", []));
            return new ModuleCheck(kind, haks, tlk, !pack, findings);
        }
        bool done = kind == (pack ? ModuleKind.Pack : ModuleKind.Prc8) && !Same(tlk, fromTlk);

        foreach (var h in haks.Where(h => !Same(h, BaseHak) && !Same(h, PackHak) && findHak(h) == null).Distinct(StringComparer.OrdinalIgnoreCase))
            findings.Add(new Finding(FindingKind.MissingHak, h, []));
        if (done && !pack) return new ModuleCheck(kind, haks, tlk, true, findings);

        string? wantHakPath = findHak(wantHak);
        if (wantHakPath == null) findings.Add(new Finding(FindingKind.MissingFile, wantHak + ".hak", []));
        if (tlk.Length > 0 && !Same(tlk, BaseTlk) && !Same(tlk, PackTlk)) findings.Add(new Finding(FindingKind.OtherTlk, tlk, []));
        else if (findTlk(wantTlk) == null) findings.Add(new Finding(FindingKind.MissingFile, wantTlk + ".tlk", []));

        if (pack && wantHakPath != null)
        {
            int at = haks.FindIndex(h => Same(h, BaseHak) || Same(h, PackHak));
            findings.AddRange(Shadows(haks.Take(at), wantHakPath, findHak(BaseHak), findHak));
        }
        return new ModuleCheck(kind, haks, tlk, done, findings);
    }

    /// <summary>
    /// Haks above the rules hak that carry a table the pack changed. A table the pack leaves as PRC8
    /// has it is no loss when hidden; without PRC8's hak to compare with, every table of the pack counts.
    /// </summary>
    static IEnumerable<Finding> Shadows(IEnumerable<string> above, string packPath, string? basePath, Func<string, string?> findHak)
    {
        ErfArchive? packHak = null, baseHak = null;
        try
        {
            foreach (var name in above.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (findHak(name) is not { } path) continue;
                var hidden = new List<string>();
                using (var top = ErfArchive.Open(path))
                {
                    packHak ??= ErfArchive.Open(packPath);
                    foreach (var item in top.Items.Where(i => i.Type == TwoDa))
                    {
                        if (packHak.Find(item.Name, TwoDa) is not { } ours) continue;
                        if (basePath != null)
                        {
                            baseHak ??= ErfArchive.Open(basePath);
                            if (baseHak.Find(item.Name, TwoDa) is { } theirs && packHak.Read(ours).AsSpan().SequenceEqual(baseHak.Read(theirs))) continue;
                        }
                        hidden.Add(item.Name.ToLowerInvariant());
                    }
                }
                if (hidden.Count > 0) yield return new Finding(FindingKind.Shadowed, name, hidden.Distinct().Order(StringComparer.Ordinal).ToList());
            }
        }
        finally
        {
            packHak?.Dispose();
            baseHak?.Dispose();
        }
    }

    /// <summary>
    /// Puts the pack's hak and talk table in place of PRC8's (<paramref name="pack"/>), or PRC8's back.
    /// A talk table that is neither is left alone. Returns what changed, as "old -> new"; the caller saves.
    /// </summary>
    public static List<string> Apply(ModuleFile module, bool pack)
    {
        var root = Root(module);
        string fromHak = pack ? BaseHak : PackHak, toHak = pack ? PackHak : BaseHak;
        string fromTlk = pack ? BaseTlk : PackTlk, toTlk = pack ? PackTlk : BaseTlk;
        var changes = new List<string>();
        var fields = HakFields(root);
        foreach (var f in fields)
        {
            string name = Text(f.Value as byte[]);
            if (!Same(name, fromHak)) continue;
            f.Value = Encoding.Latin1.GetBytes(toHak);
            changes.Add($"{name}.hak -> {toHak}.hak");
        }
        if (KindOf(fields.Select(f => Text(f.Value as byte[]))) == ModuleKind.Plain) return changes;
        string tlk = Text(root.GetRaw("Mod_CustomTlk"));
        if (Same(tlk, fromTlk) || tlk.Length == 0)
        {
            root.Set("Mod_CustomTlk", GffType.String, Encoding.Latin1.GetBytes(toTlk));
            changes.Add($"{(tlk.Length == 0 ? "(none)" : tlk + ".tlk")} -> {toTlk}.tlk");
        }
        return changes;
    }
}
