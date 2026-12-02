using System.Text;
using OpenWinter.Editor.Storage;

namespace OpenWinter.Editor.Commands;

/// <summary>
/// A copy of a saved module to test-play from another spot: the same module, but its
/// module.ifo starts the players in the area and at the point given. The module itself
/// is not changed.
/// </summary>
public static class PlayCopy
{
    public const ushort Ifo = 2014;

    /// <summary>Writes the copy to <paramref name="dest"/>. Throws when the module has no module.ifo or cannot be written.</summary>
    public static void Write(string source, string dest, string area, float x, float y, float z)
    {
        using var module = ModuleFile.Open(source);
        var ifo = module.Archive.Find("module", Ifo) ?? throw new InvalidDataException("The module has no module.ifo.");
        var root = module.Gff(ifo).Root;
        root.Set("Mod_Entry_Area", GffType.ResRef, Encoding.ASCII.GetBytes(area.ToLowerInvariant()));
        root.Set("Mod_Entry_X", GffType.Float, BitConverter.SingleToUInt32Bits(x));
        root.Set("Mod_Entry_Y", GffType.Float, BitConverter.SingleToUInt32Bits(y));
        root.Set("Mod_Entry_Z", GffType.Float, BitConverter.SingleToUInt32Bits(z));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dest))!);
        module.SaveCopy(dest);
    }
}
