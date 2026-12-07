using Godot;

namespace OpenWinter.Client.UI.Kit;

/// <summary>
/// The three typefaces (all SIL Open Font License, in Assets/Fonts): Cinzel for titles, Inter for
/// the interface, EB Garamond for things meant to be read (dialogue, journal, descriptions).
/// Variable fonts, so each weight is a <see cref="FontVariation"/> of one file.
/// </summary>
public static class Fonts
{
    static readonly Dictionary<string, FontFile?> Files = new();
    static readonly Dictionary<(string, int, float, bool), Font> Variants = new();

    /// <summary>Titles. In skins with serif titles (handbook, stone) Chinese falls back to a Song/serif face, not the sans.</summary>
    public static Font Display => Get("Cinzel.ttf", 600, 1.2f, UiSkin.Active.SerifTitles);
    public static Font DisplayBold => Get("Cinzel.ttf", 700, 1.5f, UiSkin.Active.SerifTitles);
    public static Font Ui => Get("Inter.ttf", 440);
    public static Font UiMedium => Get("Inter.ttf", 520);
    public static Font UiBold => Get("Inter.ttf", 650);
    public static Font Reading => Get("EBGaramond.ttf", 430);
    public static Font ReadingBold => Get("EBGaramond.ttf", 620);
    public static Font ReadingItalic => Get("EBGaramond-Italic.ttf", 430);

    static Font Get(string file, int weight, float tracking = 0, bool serifCjk = false)
    {
        if (Variants.TryGetValue((file, weight, tracking, serifCjk), out var cached)) return cached;
        Font result;
        if (LoadFile(file) is { } baseFont)
        {
            var v = new FontVariation { BaseFont = baseFont };
            var ts = TextServerManager.GetPrimaryInterface();
            v.VariationOpentype = new Godot.Collections.Dictionary { { ts.NameToTag("wght"), weight } };
            if (tracking != 0) v.SpacingGlyph = (int)Math.Round(tracking);
            // A variation with fallbacks of its own uses those instead of its base font's.
            if (serifCjk && Override == null) v.Fallbacks = SerifFallbacks(weight);
            result = v;
        }
        else result = ThemeDB.FallbackFont;
        Variants[(file, weight, tracking, serifCjk)] = result;
        return result;
    }

    /// <summary>
    /// Chinese title faces: Noto Serif SC Bold, shipped in Assets/Fonts (NotoSerifSC-Bold.otf: the characters of cn.tsv, the Chinese dialog.tlk and GB2312,
    /// OFL; Source Han Serif under its Google name, which reserves no font name), else the system's serif CJK face (SimSun is on every Windows), then the sans for anything missing.
    /// </summary>
    static Godot.Collections.Array<Font> SerifFallbacks(int weight)
    {
        var list = new Godot.Collections.Array<Font>();
        if (LoadFile("NotoSerifSC-Bold.otf", quiet: true) is { } shipped)
        {
            var v = new FontVariation { BaseFont = shipped };
            v.VariationOpentype = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("wght"), weight } };
            list.Add(v);
        }
        list.Add(new SystemFont
        {
            FontNames = new[] { "Source Han Serif SC", "Noto Serif CJK SC", "Noto Serif SC", "SimSun", "NSimSun", "Songti SC" },
            FontWeight = weight >= 650 ? 700 : 600,
        });
        list.Add(new SystemFont { FontNames = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC" } });
        list.Add(ThemeDB.FallbackFont);
        return list;
    }

    static bool _overrideChecked;
    static FontFile? _override;

    /// <summary>A font dropped in &lt;exe&gt;/ui/fonts/ui.ttf replaces every interface face (skin support).</summary>
    static FontFile? Override
    {
        get
        {
            if (_overrideChecked) return _override;
            _overrideChecked = true;
            var dir = System.IO.Path.Combine(OS.GetExecutablePath().GetBaseDir(), "ui", "fonts");
            foreach (var name in new[] { "ui.ttf", "ui.otf", "ui.ttc" })
            {
                var path = System.IO.Path.Combine(dir, name);
                if (!System.IO.File.Exists(path)) continue;
                var font = new FontFile();
                if (font.LoadDynamicFont(path) == Error.Ok) { _override = font; break; }
            }
            return _override;
        }
    }

    static FontFile? LoadFile(string file, bool quiet = false)
    {
        if (Override is { } skin) return skin;
        if (Files.TryGetValue(file, out var f)) return f;
        string res = "res://Assets/Fonts/" + file;
        FontFile? font = null;
        if (ResourceLoader.Exists(res)) font = ResourceLoader.Load<FontFile>(res);
        else
        {
            var path = ProjectSettings.GlobalizePath(res);
            if (System.IO.File.Exists(path))
            {
                font = new FontFile();
                if (font.LoadDynamicFont(path) != Error.Ok) font = null;
            }
        }
        if (font != null)
        {
            font.Antialiasing = TextServer.FontAntialiasing.Gray;
            font.Hinting = TextServer.Hinting.Light;
            font.SubpixelPositioning = TextServer.SubpixelPositioning.Auto;
            font.GenerateMipmaps = true;
            // Symbols the text faces lack (arrows, check marks, other scripts) come from the system.
            // Chinese (translated TLKs and modules) from the system's CJK face.
            var cjk = new SystemFont { FontNames = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC" } };
            font.Fallbacks = new Godot.Collections.Array<Font> { cjk, ThemeDB.FallbackFont };
        }
        else if (!quiet) GD.PrintErr($"[ui] font {file} not found; using the default");
        Files[file] = font;
        return font;
    }
}
