using System.Buffers.Binary;
using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Conversion;

/// <summary>
/// Installs PRC8 into a module that runs on the original rules, the way PRC8's own installer
/// (its PRC8.hif) does: the PRC8 haks on top of the hak list, PRC8's talk table, PRC8's handlers on the
/// module events, and PRC8's areas. An event that already has a script gets a small script that runs
/// PRC8's handler and then the module's own, named and written as the installer names and writes it.
/// </summary>
public static class Prc8Install
{
    /// <summary>The PRC8 haks, highest priority first; they go above the module's own.</summary>
    public static readonly string[] Haks =
    [
        "prc8_2das", "prc8_scripts", "prc8_nsb", "prc8_spells", "prc8_epicspells",
        "prc8_psionics", "prc8_race", "prc8_textures", "prc8_misc", "prc8_craft2das",
    ];

    public const string Tlk = "prc8_consortium";
    /// <summary>The archive of PRC8's areas, in the user's erf folder.</summary>
    public const string AreaErf = "prc8_consortium";

    /// <param name="Field">The module.ifo field.</param>
    /// <param name="Name">The event's name, which names the script that joins two handlers.</param>
    /// <param name="Script">PRC8's handler.</param>
    public sealed record Event(string Field, string Name, string Script)
    {
        /// <summary>"hif_" and the event's name, cut to a resource name's 16 characters.</summary>
        public string Joined => ("hif_" + Name) is var n && n.Length > 16 ? n[..16] : "hif_" + Name;
    }

    public static readonly Event[] Events =
    [
        new("Mod_OnAcquirItem", "onacquireitem", "prc_onaquire"),
        new("Mod_OnActvtItem", "onactivateitem", "prc_onactivate"),
        new("Mod_OnClientEntr", "oncliententer", "prc_onenter"),
        new("Mod_OnClientLeav", "onclientleave", "prc_onleave"),
        new("Mod_OnCutsnAbort", "oncutsceneabort", "prc_oncutabort"),
        new("Mod_OnHeartbeat", "onheartbeat", "prc_onheartbeat"),
        new("Mod_OnModLoad", "onmoduleload", "prc_onmodload"),
        new("Mod_OnPlrChat", "onplayerchat", "prc_onplayerchat"),
        new("Mod_OnPlrDeath", "onplayerdeath", "prc_ondeath"),
        new("Mod_OnPlrDying", "onplayerdying", "prc_ondying"),
        new("Mod_OnPlrEqItm", "onplayerequipitem", "prc_equip"),
        new("Mod_OnPlrLvlUp", "onplayerlevelup", "prc_levelup"),
        new("Mod_OnPlrRest", "onplayerrest", "prc_rest"),
        new("Mod_OnSpawnBtnDn", "onplayerrespawn", "prc_onrespawn"),
        new("Mod_OnUnAqreItem", "onunaquireitem", "prc_onunaquire"),
        new("Mod_OnPlrUnEqItm", "onplayerunequipitem", "prc_unequip"),
        new("Mod_OnUsrDefined", "onuserdefined", "prc_onuserdef"),
        // The installer leaves these three to be set by hand; PRC8's own modules have them set.
        new("Mod_OnPlrTarget", "onplayertarget", "prc_onplaytarget"),
        new("Mod_OnPlrGuiEvt", "onplayerguievent", "prc_onplayergui"),
        new("Mod_OnNuiEvent", "onnuievent", "prc_onplayernui"),
    ];

    const ushort Ifo = 2014, TwoDa = 2017, Nss = 2009, Ncs = 2010, Are = 2012;

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    static string Text(byte[]? raw) => raw == null ? "" : Encoding.Latin1.GetString(raw).TrimEnd('\0', ' ');

    internal static GffStruct Root(ModuleFile module)
    {
        var item = module.Archive.Find("module", Ifo) ?? throw new InvalidDataException("the file has no module.ifo");
        return module.Gff(item).Root;
    }

    internal static List<string> HakNames(GffStruct root)
    {
        var haks = root.GetList("Mod_HakList").Select(e => Text(e.GetRaw("Mod_Hak"))).Where(h => h.Length > 0).ToList();
        if (haks.Count == 0 && Text(root.GetRaw("Mod_Hak")) is { Length: > 0 } single) haks.Add(single);
        return haks;
    }

    /// <summary>
    /// Reads the module and says what stands in the way of installing PRC8. A module that already
    /// lists PRC8's rules hak (or the pack's) is done. <paramref name="findErf"/> gives the installed
    /// area archive for its name, or null.
    /// </summary>
    public static ModuleCheck Inspect(ModuleFile module, Func<string, string?> findHak, Func<string, string?> findTlk, Func<string, string?> findErf)
    {
        var root = Root(module);
        var haks = HakNames(root);
        string tlk = Text(root.GetRaw("Mod_CustomTlk"));
        var kind = PackSwap.KindOf(haks);
        var findings = new List<Finding>();
        if (kind != ModuleKind.Plain) return new ModuleCheck(kind, haks, tlk, true, findings);

        foreach (var h in haks.Where(h => findHak(h) == null).Distinct(StringComparer.OrdinalIgnoreCase))
            findings.Add(new Finding(FindingKind.MissingHak, h, []));
        foreach (var h in Haks.Where(h => findHak(h) == null))
            findings.Add(new Finding(FindingKind.MissingFile, h + ".hak", []));
        if (findTlk(Tlk) == null) findings.Add(new Finding(FindingKind.MissingFile, Tlk + ".tlk", []));
        if (findErf(AreaErf) == null) findings.Add(new Finding(FindingKind.MissingFile, AreaErf + ".erf", []));
        if (tlk.Length > 0 && !Same(tlk, Tlk)) findings.Add(new Finding(FindingKind.OwnTlk, tlk, []));
        findings.AddRange(Hidden(haks, findHak));
        return new ModuleCheck(kind, haks, tlk, false, findings);
    }

    /// <summary>The module's haks that carry a table PRC8 also carries: PRC8 goes on top, so theirs is hidden.</summary>
    static IEnumerable<Finding> Hidden(List<string> haks, Func<string, string?> findHak)
    {
        var prc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in Haks)
        {
            if (findHak(h) is not { } path) continue;
            using var hak = ErfArchive.Open(path);
            foreach (var item in hak.Items.Where(i => i.Type == TwoDa)) prc.Add(item.Name);
        }
        if (prc.Count == 0) yield break;
        foreach (var name in haks.Where(h => !Haks.Contains(h, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (findHak(name) is not { } path) continue;
            List<string> hidden;
            using (var hak = ErfArchive.Open(path))
                hidden = hak.Items.Where(i => i.Type == TwoDa && prc.Contains(i.Name)).Select(i => i.Name.ToLowerInvariant()).Distinct().Order(StringComparer.Ordinal).ToList();
            if (hidden.Count > 0) yield return new Finding(FindingKind.Hidden, name, hidden);
        }
    }

    /// <summary>
    /// Installs PRC8 into the module in memory; the caller saves. <paramref name="areaErf"/> is the path of
    /// PRC8's area archive; without it the areas are left out. Returns what changed, one line each.
    /// </summary>
    public static List<string> Apply(ModuleFile module, string? areaErf)
    {
        var root = Root(module);
        var changes = new List<string>();

        // Haks: PRC8's on top, in order; one the module already lists moves up with the rest.
        var old = HakNames(root);
        var list = new List<GffStruct>();
        foreach (var h in Haks.Concat(old.Where(h => !Haks.Contains(h, StringComparer.OrdinalIgnoreCase))))
        {
            var entry = new GffStruct { Id = 8 };
            entry.Set("Mod_Hak", GffType.String, Encoding.Latin1.GetBytes(h));
            list.Add(entry);
        }
        root.Set("Mod_HakList", GffType.List, list);
        if (root.Find("Mod_Hak") is { } single) root.Fields.Remove(single);
        changes.Add($"hak: +{Haks.Length} ({string.Join(", ", Haks)})");

        string tlk = Text(root.GetRaw("Mod_CustomTlk"));
        if (!Same(tlk, Tlk))
        {
            root.Set("Mod_CustomTlk", GffType.String, Encoding.Latin1.GetBytes(Tlk));
            changes.Add($"{(tlk.Length == 0 ? "(none)" : tlk + ".tlk")} -> {Tlk}.tlk");
        }

        foreach (var e in Events)
        {
            string now = Text(root.GetRaw(e.Field)).ToLowerInvariant();
            if (now == e.Script || now == e.Joined) continue;
            string to = e.Script;
            if (now.Length > 0)
            {
                to = e.Joined;
                Put(module.Archive, to, Nss, JoinedSource(e.Name, e.Script, now));
                Put(module.Archive, to, Ncs, JoinedCode(e.Script, now));
            }
            root.Set(e.Field, GffType.ResRef, Encoding.Latin1.GetBytes(to));
            changes.Add($"{e.Field}: {(now.Length == 0 ? "(none)" : now)} -> {to}{(now.Length == 0 ? "" : $" ({e.Script} + {now})")}");
        }

        // Areas: every resource of PRC8's archive the module does not have, and each area into the area list.
        if (areaErf == null) return changes;
        using var erf = ErfArchive.Open(areaErf);
        int added = 0;
        var areas = root.Find("Mod_Area_list")?.Value as List<GffStruct>;
        if (areas == null) root.Set("Mod_Area_list", GffType.List, areas = new List<GffStruct>());
        foreach (var item in erf.Items)
        {
            if (module.Archive.Find(item.Name, item.Type) == null)
            {
                module.Archive.Add(item.Name.ToLowerInvariant(), item.Type, erf.Read(item));
                added++;
            }
            if (item.Type != Are || areas.Any(a => Same(Text(a.GetRaw("Area_Name")), item.Name))) continue;
            var area = new GffStruct { Id = 6 };
            area.Set("Area_Name", GffType.ResRef, Encoding.Latin1.GetBytes(item.Name.ToLowerInvariant()));
            areas.Add(area);
        }
        changes.Add($"{AreaErf}.erf: +{added} resources");
        return changes;
    }

    static void Put(ErfArchive archive, string name, ushort type, byte[] data)
    {
        if (archive.Find(name, type) is { } there) archive.Replace(there, data);
        else archive.Add(name, type, data);
    }

    /// <summary>The source of a script that runs two handlers, as PRC8's installer writes it.</summary>
    public static byte[] JoinedSource(string eventName, string first, string second) => Encoding.Latin1.GetBytes(
        $"// {first},{second}\r\n" +
        "/////////////////////////////////////////////////////////////////////\r\n" +
        "//\r\n" +
        "// This script has been auto-generated by HakInstaller to call\r\n" +
        $"// multiple handlers for the {eventName} event.\r\n" +
        "//\r\n" +
        "/////////////////////////////////////////////////////////////////////\r\n" +
        "\r\n" +
        "void main()\r\n" +
        "{\r\n" +
        $"    ExecuteScript(\"{first}\", OBJECT_SELF);\r\n" +
        $"    ExecuteScript(\"{second}\", OBJECT_SELF);\r\n" +
        "}\r\n");

    /// <summary>
    /// The compiled script that runs the handlers in order: what the game's compiler gives for
    /// <c>void main() { ExecuteScript("a", OBJECT_SELF); ExecuteScript("b", OBJECT_SELF); }</c>.
    /// </summary>
    public static byte[] JoinedCode(params string[] scripts)
    {
        var code = new List<byte>();
        code.AddRange("NCS V1.0"u8.ToArray());
        code.AddRange([0x42, 0, 0, 0, 0]);                  // T and the file's size, filled in below
        code.AddRange([0x1E, 0x00, 0, 0, 0, 8]);            // JSR main
        code.AddRange([0x20, 0x00]);                        // RETN
        foreach (var s in scripts)
        {
            var name = Encoding.Latin1.GetBytes(s);
            code.AddRange([0x04, 0x06, 0, 0, 0, 0]);        // CONST object: OBJECT_SELF
            code.AddRange([0x04, 0x05, (byte)(name.Length >> 8), (byte)name.Length]);   // CONST string
            code.AddRange(name);
            code.AddRange([0x05, 0x00, 0x00, 0x08, 0x02]);  // ACTION ExecuteScript, two arguments
        }
        code.AddRange([0x20, 0x00]);                        // RETN
        var bytes = code.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(9), (uint)bytes.Length);
        return bytes;
    }
}
