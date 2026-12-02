using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// New blueprints made from nothing: a store (.utm) with its five empty pages and an
/// encounter (.ute) with no creatures yet, with the fields the public descriptions of the
/// two formats give and values a builder would start from.
/// </summary>
public static class BlueprintNew
{
    /// <summary>Why a blueprint cannot be added under this file name (English); null when it can.</summary>
    public static string? NameRefusal(ErfArchive archive, string name, ushort type)
    {
        if (name.Length == 0) return "Give the blueprint a file name.";
        if (name.Length > ResourceEdit.NameSize || name.Any(c => c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')))
            return "The file name takes letters without accents, digits and the underscore only, 16 at most.";
        return archive.Find(name, type) != null ? "The module already has a blueprint of this name." : null;
    }

    /// <summary>The language the module writes its names in: that of its first area's name, 0 when there is none.</summary>
    public static uint Language(ModuleFile module)
    {
        foreach (var item in module.Archive.Items)
        {
            if (item.Type != AreaEdit.Are) continue;
            try
            {
                var root = module.Opened(item)?.Root ?? GffDocument.Load(module.Archive.Read(item)).Root;
                if (root.Find("Name")?.Value is GffLocString { Texts.Count: > 0 } named) return named.Texts[0].Id;
            }
            catch (Exception e) when (e is GffFormatException or IOException or InvalidDataException or EndOfStreamException) { }
            break;
        }
        return 0;
    }

    static GffLocString Name(ModuleFile module, string name) =>
        new() { Texts = [new GffLocText { Id = Language(module), Raw = TextCodec.Encode(name.Trim(), module.TextEncoding) }] };

    static void Common(GffStruct r, string file)
    {
        r.Set("Tag", GffType.String, Encoding.ASCII.GetBytes(file));
        r.Set("Comment", GffType.String, Array.Empty<byte>());
    }

    /// <summary>A store that sells nothing yet: prices as marked, buys at half, no limit to its gold or to what it pays.</summary>
    public static GffDocument Store(ModuleFile module, string file, string name)
    {
        var doc = new GffDocument { FileType = "UTM " };
        var r = doc.Root;
        r.Set("ResRef", GffType.ResRef, Encoding.ASCII.GetBytes(file));
        r.Set("LocName", GffType.LocString, Name(module, name));
        Common(r, file);
        r.Set("MarkUp", GffType.Int, 100u);
        r.Set("MarkDown", GffType.Int, 50u);
        r.Set("BlackMarket", GffType.Byte, 0u);
        r.Set("BM_MarkDown", GffType.Int, 25u);
        r.Set("IdentifyPrice", GffType.Int, 100u);
        r.Set("MaxBuyPrice", GffType.Int, unchecked((uint)-1));
        r.Set("StoreGold", GffType.Int, unchecked((uint)-1));
        r.Set("OnOpenStore", GffType.ResRef, Array.Empty<byte>());
        r.Set("OnStoreClosed", GffType.ResRef, Array.Empty<byte>());
        r.Set("ID", GffType.Byte, 0u);
        var pages = new List<GffStruct>();
        for (uint page = 0; page < StoreEdit.PageNames.Length; page++)
        {
            var p = new GffStruct { Id = page };
            p.Set(StoreEdit.Goods, GffType.List, new List<GffStruct>());
            pages.Add(p);
        }
        r.Set(StoreEdit.Pages, GffType.List, pages);
        r.Set(StoreEdit.WillNot, GffType.List, new List<GffStruct>());
        r.Set(StoreEdit.WillOnly, GffType.List, new List<GffStruct>());
        return doc;
    }

    /// <summary>An encounter with no creatures yet: hostile, normal difficulty, two to four creatures, once each time it is set off.</summary>
    public static GffDocument Encounter(ModuleFile module, string file, string name)
    {
        var doc = new GffDocument { FileType = "UTE " };
        var r = doc.Root;
        r.Set("TemplateResRef", GffType.ResRef, Encoding.ASCII.GetBytes(file));
        r.Set("LocalizedName", GffType.LocString, Name(module, name));
        Common(r, file);
        r.Set("Active", GffType.Byte, 1u);
        r.Set("DifficultyIndex", GffType.Int, 2u);
        r.Set("Faction", GffType.Dword, 1u); // the standard hostile faction
        r.Set("RecCreatures", GffType.Int, 2u);
        r.Set("MaxCreatures", GffType.Int, 4u);
        r.Set("PlayerOnly", GffType.Byte, 1u);
        r.Set("Reset", GffType.Byte, 1u);
        r.Set("ResetTime", GffType.Int, 60u);
        r.Set("Respawns", GffType.Int, unchecked((uint)-1));
        r.Set("SpawnOption", GffType.Int, 1u);
        foreach (string script in new[] { "OnEntered", "OnExit", "OnExhausted", "OnHeartbeat", "OnUserDefined" })
            r.Set(script, GffType.ResRef, Array.Empty<byte>());
        r.Set("PaletteID", GffType.Byte, 0u);
        r.Set(EncounterEdit.Creatures, GffType.List, new List<GffStruct>());
        return doc;
    }
    /// <summary>
    /// A creature or an item made from one of the game's: its fields as the one it starts from,
    /// with its own file name, tag and name. Throws <see cref="GffFormatException"/> when the bytes are no blueprint.
    /// </summary>
    public static GffDocument FromTemplate(ModuleFile module, byte[] template, string file, string name, bool creature)
    {
        var doc = GffDocument.Load(template);
        var r = doc.Root;
        r.Set("TemplateResRef", GffType.ResRef, Encoding.ASCII.GetBytes(file));
        r.Set("Tag", GffType.String, Encoding.ASCII.GetBytes(file.ToUpperInvariant()));
        if (name.Trim().Length > 0)
        {
            if (creature)
            {
                r.Set("FirstName", GffType.LocString, Name(module, name));
                r.Set("LastName", GffType.LocString, new GffLocString());
            }
            else r.Set("LocalizedName", GffType.LocString, Name(module, name));
        }
        return doc;
    }
}
