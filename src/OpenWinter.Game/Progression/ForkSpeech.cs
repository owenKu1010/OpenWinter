using System.Text;
using System.Text.RegularExpressions;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Progression;

/// <summary>
/// What is heard of something said in a language (a fork addition, tabletop rules). One who understands gets the
/// words, marked with the language when it isn't Common. One who doesn't never gets them: the server sends made-up
/// words in that language's own syllables, its catchphrase, and the mood and gesture of what was said, so the gist
/// carries. Numbers and conversation tokens stay as they are. A secret language gives away no mood or gesture.
/// Data: fork_language.2da columns Syllables, Opener, Closer, Laugh, Gesture; fork_lang_mood.2da (Label, Name, Words).
/// A cell is a string reference, or the text itself with _ for a space; lists are split on ; (Gesture as a string
/// reference is the first of one per mood).
/// </summary>
public static partial class ForkSpeech
{
    public const string Table = "fork_language", MoodTable = "fork_lang_mood";

    [GeneratedRegex(@"(\d+(?:[.,]\d+)*|<[^<>]+>)")]
    private static partial Regex Kept();

    /// <summary>The language the speaker's words are in: the one asked for (a row plus one) if it can speak it, else its usual one; -1 for none (nothing is filtered).</summary>
    public static int Language(World w, GameObject speaker, int asked = 0)
    {
        if (!w.Pnp(PnpRule.Languages) || w.Resources.TwoDA(Table).RowCount == 0) return -1;
        if (speaker is Creature c)
            return asked > 0 && ForkLanguages.CanSpeak(w, c, asked - 1) ? asked - 1 : ForkLanguages.Speaking(w, c);
        int own = speaker.Locals.Ints.GetValueOrDefault(ForkLanguages.SpeakingLocal) - 1;
        return own >= 0 && own < ForkLanguages.MaxLanguages ? own : ForkLanguages.Common(w);
    }

    /// <summary>Whether the listener gets the words: it understands the language, or minds touch.</summary>
    public static bool Hears(World w, GameObject speaker, Creature listener, int language) =>
        language < 0 || speaker == listener || (speaker is Creature talker ? ForkLanguages.Hears(w, listener, talker, language) : ForkLanguages.Understands(w, listener, language))
        || speaker is Creature c && ForkLanguages.Telepathy(w, c, listener);

    /// <summary>The words as one who understands them sees them.</summary>
    public static string Understood(World w, string text, int language) =>
        language < 0 || language == ForkLanguages.Common(w) ? text : $"〔{ForkLanguages.Name(w, language)}〕{text}";

    /// <summary>What a listener sees of the speaker's words.</summary>
    public static string For(World w, GameObject speaker, Creature listener, string text, int language) =>
        Hears(w, speaker, listener, language) ? Understood(w, text, language) : Foreign(w, text, language);

    /// <summary>
    /// A line of conversation as the player's party gets it: untouched if the player or anyone of the party in the
    /// same area understands the speaker's language, else foreign.
    /// </summary>
    public static string DialogLine(World w, GameObject speaker, Creature pc, string line)
    {
        if (line.Length == 0) return line;
        int language = Language(w, speaker);
        if (language < 0 || Hears(w, speaker, pc, language)) return line;
        foreach (var member in Society.PartyService.Of(w).PartyOf(pc))
            if (member.Area == pc.Area && Hears(w, speaker, member, language)) return line;
        return Foreign(w, line, language);
    }

    /// <summary>The words as one who doesn't understand them sees them; the same words always come out the same.</summary>
    public static string Foreign(World w, string text, int language)
    {
        var t = w.Resources.TwoDA(Table);
        uint seed = 2166136261u ^ (uint)language;
        foreach (char ch in text) seed = (seed ^ ch) * 16777619u;
        var syllables = List(w, t.Get(language, "Syllables"));
        if (syllables.Length == 0) syllables = ["…"];
        var sb = new StringBuilder($"〔{ForkLanguages.Name(w, language)}〕");
        bool secret = ForkLanguages.Secret(w, language);
        int mood = secret ? -1 : Mood(w, text);
        var moods = w.Resources.TwoDA(MoodTable);
        bool laugh = mood >= 0 && moods.Get(mood, "Label").Equals("Laugh", StringComparison.OrdinalIgnoreCase);
        string opener = One(w, t.Get(language, "Opener")), closer = One(w, t.Get(language, laugh ? "Laugh" : "Closer"));
        if (closer.Length == 0 && laugh) closer = One(w, t.Get(language, "Closer"));
        if (opener.Length > 0 && closer.Length > 0 && !laugh) { if ((seed & 1) == 0) closer = ""; else opener = ""; }
        if (opener.Length > 0) sb.Append(opener).Append(' ');
        foreach (var part in Kept().Split(text))
        {
            if (part.Length == 0) continue;
            if (Kept().IsMatch(part)) { sb.Append(part).Append(' '); continue; }
            // About one syllable for two ideographs or four letters, in words of one to three.
            int weight = 0;
            foreach (char ch in part) weight += ch >= 0x2E80 ? 2 : char.IsLetter(ch) ? 1 : 0;
            int count = Math.Clamp((weight + 3) / 4, weight > 0 ? 1 : 0, 40);
            while (count > 0)
            {
                seed = seed * 1664525u + 1013904223u;
                int word = Math.Min(count, 1 + (int)((seed >> 16) % 3));
                for (int i = 0; i < word; i++)
                {
                    seed = seed * 1664525u + 1013904223u;
                    if (i > 0) sb.Append('·');
                    sb.Append(syllables[(int)((seed >> 16) % (uint)syllables.Length)]);
                }
                sb.Append(' ');
                count -= word;
            }
            char last = part.TrimEnd() is { Length: > 0 } trimmed ? trimmed[^1] : ' ';
            if (last is '?' or '？' or '!' or '！') { sb.Length--; sb.Append(last).Append(' '); }
        }
        if (closer.Length > 0) sb.Append(closer); else sb.Length--;
        if (mood >= 0)
        {
            string name = One(w, moods.Get(mood, "Name")), gesture = Pick(w, t.Get(language, "Gesture"), mood);
            if (gesture.Length > 0) sb.Append($"　*（{gesture}）{name}*");
            else if (name.Length > 0) sb.Append($"　*{name}*");
        }
        return sb.ToString();
    }

    /// <summary>
    /// The mood of what is said: the first fork_lang_mood row one of whose Words is in it, else the row labelled
    /// Question for a question; -1 when nothing tells.
    /// </summary>
    public static int Mood(World w, string text)
    {
        var t = w.Resources.TwoDA(MoodTable);
        int question = -1;
        for (int r = 0; r < t.RowCount; r++)
        {
            if (t.Get(r, "Label").Equals("Question", StringComparison.OrdinalIgnoreCase)) question = r;
            foreach (var word in List(w, t.Get(r, "Words"), ';'))
                if (text.Contains(word, StringComparison.OrdinalIgnoreCase)) return r;
        }
        return text.TrimEnd() is { Length: > 0 } s && s[^1] is '?' or '？' ? question : -1;
    }

    /// <summary>A text cell as the language tables write it: a strref, or the words with _ for spaces.</summary>
    public static string Cell(World w, string cell) => One(w, cell);

    static string One(World w, string cell) =>
        cell.Length == 0 ? "" : int.TryParse(cell, out int strref) ? w.Resources.TlkString((uint)strref) : cell.Replace('_', ' ');

    static string[] List(World w, string cell, char separator = ' ')
    {
        string text = One(w, cell);
        return separator == ' ' ? text.Split([' ', ';', '、', '　'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : text.Split([separator, '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    static string Pick(World w, string cell, int index)
    {
        if (cell.Length == 0) return "";
        if (int.TryParse(cell, out int strref)) return w.Resources.TlkString((uint)(strref + index));
        var all = List(w, cell, ';');
        return index < all.Length ? all[index] : "";
    }
}
