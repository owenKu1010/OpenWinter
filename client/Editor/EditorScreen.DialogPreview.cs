using OpenWinter.Client.UI;
using OpenWinter.Client.UI.Kit;
using OpenWinter.Content;
using OpenWinter.Editor.Commands;
using Godot;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// Under a conversation line's text: the line as the game shows it, with the tokens
/// (&lt;FirstName&gt;, &lt;he/she&gt;, &lt;StartAction&gt;…) put in for a made-up player character, and a
/// word about the tokens the game does not know. It follows the text as it is typed.
/// </summary>
public partial class EditorScreen
{
    /// <summary>The made-up character the preview speaks to. The words are English, as the game's own token words are.</summary>
    sealed class SampleListener : ITokenSubject
    {
        public bool Female { get; set; }
        public string FirstName => Female ? "Mira" : "Aldric";
        public string LastName => "Vane";
        public string FullName => FirstName + " " + LastName;
        public string PlayerName => "Player";
        public string ClassName(string column) => column switch { "Lower" => "fighter", "Plural" => "Fighters", _ => "Fighter" };
        public string RaceName(string column) => column switch { "ConverNameLower" => "human", "NamePlural" => "Humans", _ => "Human" };
        public string Subrace => "";
        public string Deity => "Tyr";
        public int Level => 5;
        public int GoodEvil => 85;
        public int LawChaos => 85;
        public bool IsDay => true;
        public int Hour => 13;
        public int Minute => 0;
        public int Year => 1372;
        public int Month => 6;
        public string Custom(int number) => $"⟨CUSTOM{number}⟩";
    }

    readonly SampleListener _listener = new();
    Control _previewRow = null!;
    RichTextLabel _preview = null!;
    Label _previewNote = null!;
    CheckBox _previewFemale = null!;

    /// <summary>The row under the line's text; it shows only while the text has a token.</summary>
    Control LinePreviewRow()
    {
        var row = Ui.HBox(8);
        row.Visible = false;
        _previewRow = row;
        var caption = Ui.Text("In the game", Ui.TextStyle.Small, Palette.TextSecondary);
        caption.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(caption);
        var col = Ui.VBox(2);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(col);
        _preview = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false, SelectionEnabled = false, AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = T("The line with its tokens put in for a made-up player character. <CUSTOM…> tokens are set by scripts, so they show as they are."),
        };
        _preview.AddThemeFontSizeOverride("normal_font_size", 15);
        _preview.AddThemeFontSizeOverride("italics_font_size", 15);
        col.AddChild(_preview);
        _previewNote = Data(Ui.Text("", Ui.TextStyle.Small, Palette.Warning));
        _previewNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _previewNote.Visible = false;
        col.AddChild(_previewNote);
        _previewFemale = new CheckBox { Text = T("As a woman"), TooltipText = T("Shows the line as said to a woman: <he/she>, <sir/madam> and the like take their second word."), FocusMode = FocusModeEnum.None };
        _previewFemale.AddThemeFontSizeOverride("font_size", 14);
        _previewFemale.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        _previewFemale.Toggled += on => { _listener.Female = on; RefreshLinePreview(); };
        row.AddChild(_previewFemale);
        return row;
    }

    /// <summary>What the game makes of a line's text for the made-up character, and the tokens it leaves as written.</summary>
    (string Shown, List<string> Unknown) Previewed(string text)
    {
        string shown = TextTokens.Replace(text, _listener);
        return (shown, DialogEdit.TokensLeft(shown));
    }

    void RefreshLinePreview()
    {
        string text = _lineText.Text;
        bool has = _dialogPanel.Visible && text.Contains('<') && text.Contains('>');
        _previewRow.Visible = has;
        if (!has) return;
        var (shown, unknown) = Previewed(text);
        _preview.Text = UI.DialogPanel.Markup(shown);
        _previewNote.Visible = unknown.Count > 0;
        if (unknown.Count > 0) _previewNote.Text = F("The game does not know {0} and shows it as written.", string.Join(" ", unknown));
    }

    /// <summary>Development: the preview of the text in the box, as plain text, and what is said about unknown tokens.</summary>
    public string DevLinePreview(string? text = null, bool? female = null)
    {
        if (female is { } f) _previewFemale.ButtonPressed = f;
        if (text != null) { _lineText.Text = text; RefreshLinePreview(); }
        return !_previewRow.Visible ? "hidden" : $"'{_preview.GetParsedText()}'" + (_previewNote.Visible ? $" note '{_previewNote.Text}'" : "");
    }
}
