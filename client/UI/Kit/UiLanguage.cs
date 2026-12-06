using Godot;
using OpenWinter.Content;

namespace OpenWinter.Client.UI.Kit;

/// <summary>
/// Translates OpenWinter's own interface text through Godot's TranslationServer: a Label or Button whose whole text is
/// in the table shows the translation by itself. Text drawn with DrawString or built with a format string is not
/// covered, nor are chat lines: those call <see cref="T"/> or <see cref="F"/> where they are made.
/// </summary>
public static class UiLanguage
{
    /// <summary>The table's translation of a text, or the text itself. For what Godot does not translate on its own.</summary>
    public static string T(string text) => text.Length == 0 ? text : TranslationServer.Translate(text).ToString();

    /// <summary>A translated format string, e.g. F("{0} ready", n); the table holds the template with its {0}.</summary>
    public static string F(string template, params object[] args) => string.Format(T(template), args);

    /// <summary>Whether the interface is in Chinese (the game's "cn").</summary>
    public static bool IsChinese => TranslationServer.GetLocale().StartsWith("zh", StringComparison.OrdinalIgnoreCase);

    /// <summary>Loads localization/&lt;language&gt;.tsv from beside the program (or the repository, in development).</summary>
    public static void Install(string language)
    {
        var roots = new[] { System.IO.Path.GetDirectoryName(OS.GetExecutablePath()), ProjectSettings.GlobalizePath("res://") + "/.." };
        var file = roots.Where(r => !string.IsNullOrEmpty(r))
            .Select(r => System.IO.Path.Combine(r!, "localization", language + ".tsv"))
            .FirstOrDefault(System.IO.File.Exists);
        if (file == null) return; // no table: the interface stays English
        // "cn" is the game's folder name for Simplified Chinese; Godot wants a locale.
        string locale = language == "cn" ? "zh_CN" : language;
        var translation = new Translation { Locale = locale };
        var table = UiStrings.Parse(System.IO.File.ReadLines(file));
        foreach (var (source, text) in table) translation.AddMessage(source, text);
        // The reasons a class or feat can't be taken (ClassReasonText): their own keys, read from the same table.
        OpenWinter.Client.Gameplay.ClassReasonText.Lookup = key => table.TryGetValue(key, out var t) ? t : key;
        // Server lines with numbers or names in them are matched against the table's templates (see ChatPhrases.Line); longest first.
        OpenWinter.Client.Gameplay.ChatPhrases.Templates = table.Keys
            .Where(k => System.Text.RegularExpressions.Regex.IsMatch(k, @"\{\d+\}") && k.Length >= 12 && !k.StartsWith("{") && !k.StartsWith(OpenWinter.Client.Gameplay.ClassReasonText.Prefix))
            .OrderByDescending(k => k.Length).ToList();
        // Conversations (request 25) also take the templates that start with a name, if they have words enough of their own.
        OpenWinter.Client.Gameplay.ChatPhrases.DialogTemplates = table.Keys
            .Where(k => System.Text.RegularExpressions.Regex.IsMatch(k, @"\{\d+\}") && OpenWinter.Client.Gameplay.ChatPhrases.Literal(k) >= 4
                && !k.StartsWith(OpenWinter.Client.Gameplay.ClassReasonText.Prefix))
            .OrderByDescending(k => k.Length).ToList();
        TranslationServer.AddTranslation(translation);
        TranslationServer.SetLocale(locale);
    }
}
