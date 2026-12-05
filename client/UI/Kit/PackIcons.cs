using Godot;
using OpenWinter.Client.Gameplay;
using System.IO;

namespace OpenWinter.Client.UI.Kit;

/// <summary>
/// 接口 336: loads the small icons the client ships itself (PNG files, never put in a hak) for names a 2DA gives that no
/// game resource answers; the names, sets and sizes are in <see cref="PackIconNames"/>. Which set is shown follows
/// <c>InterfaceSettings.ColourIcons</c> (the same setting as the status icons, 接口 55) and is read on every call, so a
/// change shows the next time an icon is drawn. A file in <c>&lt;exe&gt;/ui/&lt;folder&gt;/</c> wins over the one built in
/// (<c>res://Assets/ui/&lt;folder&gt;/</c>), so new art can be tried without a new build.
/// </summary>
public static class PackIcons
{
    static readonly Dictionary<string, Texture2D?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the name is one of the shipped sets' names (tm_..., tmc_...).</summary>
    public static bool Handles(string? name) => PackIconNames.Handles(name);

    /// <summary>
    /// The icon for a name (<c>tm_claws</c> or <c>tmc_claws</c>: the setting picks the set either way) drawn at about
    /// <paramref name="pixels"/> (0: the 32x32 one); null when no file of the set has it.
    /// </summary>
    public static Texture2D? Get(string? name, int pixels = 0)
    {
        if (!PackIconNames.Parse(name, out var set, out var code)) return null;
        bool colour = Settings.Current.Interface.ColourIcons;
        foreach (var file in PackIconNames.Candidates(set, code, colour, pixels))
            if (Load(set.Folder, file) is { } tex) return tex;
        return null;
    }

    /// <summary>The icon of a creature template on the character creation template step (<c>celestial</c>, <c>halfdragon</c>, ...).</summary>
    public static Texture2D? Template(string code, int pixels = 0) => Get("tm_" + code, pixels);

    static Texture2D? Load(string folder, string file)
    {
        string key = folder + "/" + file;
        if (Cache.TryGetValue(key, out var cached)) return cached;
        Texture2D? tex = null;
        var outside = Path.Combine(OS.GetExecutablePath().GetBaseDir(), "ui", folder, file + ".png");
        if (System.IO.File.Exists(outside)) tex = FromImage(Image.LoadFromFile(outside));
        var res = $"res://Assets/ui/{folder}/{file}.png";
        // An exported build has the imported texture; the editor before an import, and a loose copy, have the PNG itself.
        if (tex == null && ResourceLoader.Exists(res) && GD.Load(res) is Texture2D imported) tex = imported;
        if (tex == null && Godot.FileAccess.FileExists(res))
        {
            var img = new Image();
            if (img.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(res)) == Error.Ok) tex = FromImage(img);
        }
        Cache[key] = tex;
        return tex;
    }

    static Texture2D? FromImage(Image? img)
    {
        if (img == null || img.IsEmpty()) return null;
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
}
