using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// A new, empty module: its module.ifo (as the public description of the format gives it) and
/// the five factions every module starts with. It has no area yet; the first area added becomes
/// where players start.
/// </summary>
public static class ModuleNew
{
    /// <summary>A file name for a module: letters, digits, '_', '-' and spaces, 1 to 32.</summary>
    public static bool IsFileName(string name) => name.Length is > 0 and <= 32 && name.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or ' ') && name.Trim() == name;

    static GffLocString Loc(string text) =>
        new() { Texts = text.Length == 0 ? [] : [new GffLocText { Id = 0, Raw = TextCodec.Encode(text, TextCodec.CanEncode(text, TextKind.Ascii) ? TextKind.Ascii : TextKind.Utf8) }] };

    public static GffDocument Info(string name, string tag)
    {
        var doc = new GffDocument { FileType = "IFO " };
        var r = doc.Root;
        r.Set("Mod_ID", GffType.Void, Guid.NewGuid().ToByteArray());
        r.Set("Mod_Creator_ID", GffType.Int, 2u);
        r.Set("Mod_Version", GffType.Dword, 3u);
        r.Set("Mod_Name", GffType.LocString, Loc(name));
        r.Set("Mod_Tag", GffType.String, Encoding.ASCII.GetBytes(tag));
        r.Set("Mod_Description", GffType.LocString, Loc(""));
        r.Set("Mod_IsSaveGame", GffType.Byte, 0u);
        r.Set("Mod_Entry_Area", GffType.ResRef, Array.Empty<byte>());
        foreach (var (f, v) in new[] { ("Mod_Entry_X", 0f), ("Mod_Entry_Y", 0f), ("Mod_Entry_Z", 0f), ("Mod_Entry_Dir_X", 0f), ("Mod_Entry_Dir_Y", 1f) })
            r.Set(f, GffType.Float, BitConverter.SingleToUInt32Bits(v));
        r.Set("Mod_StartMovie", GffType.ResRef, Array.Empty<byte>());
        r.Set("Mod_Hak", GffType.String, Array.Empty<byte>());
        r.Set("Mod_CustomTlk", GffType.String, Array.Empty<byte>());
        r.Set("Mod_XPScale", GffType.Byte, 100u);
        r.Set("Mod_DawnHour", GffType.Byte, 6u);
        r.Set("Mod_DuskHour", GffType.Byte, 18u);
        r.Set("Mod_MinPerHour", GffType.Byte, 2u);
        r.Set("Mod_StartYear", GffType.Dword, 1372u);
        r.Set("Mod_StartMonth", GffType.Byte, 6u);
        r.Set("Mod_StartDay", GffType.Byte, 1u);
        r.Set("Mod_StartHour", GffType.Byte, 13u);
        r.Set("Expansion_Pack", GffType.Word, 0u);
        foreach (string list in new[] { "Mod_Area_list", "Mod_HakList", "Mod_CutSceneList", "Mod_Expan_List", "Mod_GVar_List" })
            r.Set(list, GffType.List, new List<GffStruct>());
        foreach (string script in new[] { "Mod_OnModLoad", "Mod_OnHeartbeat", "Mod_OnClientEntr", "Mod_OnClientLeav", "Mod_OnAcquirItem", "Mod_OnUnAqreItem",
            "Mod_OnActvtItem", "Mod_OnPlrEqItm", "Mod_OnPlrUnEqItm", "Mod_OnPlrDeath", "Mod_OnPlrDying", "Mod_OnSpawnBtnDn", "Mod_OnPlrRest", "Mod_OnPlrLvlUp", "Mod_OnUsrDefined" })
            r.Set(script, GffType.ResRef, Array.Empty<byte>());
        return doc;
    }

    static readonly string[] FactionNames = ["PC", "Hostile", "Commoner", "Merchant", "Defender"];

    /// <summary>How faction <c>seer</c> feels about faction <c>seen</c> at the start: the hostile hate all but their own, the rest like each other and are neutral to players.</summary>
    static uint Feeling(int seer, int seen) =>
        seer == seen ? 100u : seer == 1 || seen == 1 ? 0u : seer == 0 || seen == 0 ? 50u : 100u;

    public static GffDocument Factions()
    {
        var doc = new GffDocument { FileType = "FAC " };
        var list = new List<GffStruct>();
        for (int i = 0; i < FactionNames.Length; i++)
        {
            var f = new GffStruct { Id = (uint)i };
            f.Set(FactionEdit.Name, GffType.String, Encoding.ASCII.GetBytes(FactionNames[i]));
            f.Set(FactionEdit.Global, GffType.Word, i == 0 ? 0u : 1u);
            f.Set(FactionEdit.Parent, GffType.Dword, FactionEdit.NoParent);
            list.Add(f);
        }
        doc.Root.Set(FactionEdit.Factions, GffType.List, list);
        var reps = new List<GffStruct>();
        for (int seer = 1; seer < FactionNames.Length; seer++)
            for (int seen = 0; seen < FactionNames.Length; seen++)
            {
                var e = new GffStruct { Id = (uint)reps.Count };
                e.Set(FactionEdit.Seen, GffType.Dword, (uint)seen);
                e.Set(FactionEdit.Seer, GffType.Dword, (uint)seer);
                e.Set(FactionEdit.Rep, GffType.Dword, Feeling(seer, seen));
                reps.Add(e);
            }
        doc.Root.Set(FactionEdit.Reps, GffType.List, reps);
        return doc;
    }

    /// <summary>Writes the new module. Throws <see cref="IOException"/> when the file is there already or cannot be written.</summary>
    public static void Write(string path, string name)
    {
        if (File.Exists(path)) throw new IOException(path);
        string tag = new string(Path.GetFileNameWithoutExtension(path).Where(c => c < 0x80 && (char.IsLetterOrDigit(c) || c == '_')).ToArray());
        var erf = ErfArchive.FromBytes(ModuleTools.Empty("MOD "));
        erf.Add("module", PlayCopy.Ifo, Info(name, tag.Length > 0 ? tag : "module").Serialize());
        erf.Add(FactionEdit.File, FactionEdit.Fac, Factions().Serialize());
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string part = path + ".part";
        using (var f = File.Create(part)) erf.WriteTo(f);
        File.Move(part, path);
    }
}
