using System.Text;

namespace OpenWinter.Aurora;

/// <summary>How <see cref="Text.Encode"/> writes a string.</summary>
public enum TextMode
{
    /// <summary>Whole-string UTF-8 when the string reads as translated UTF-8 text, else <see cref="Mixed"/>.</summary>
    Auto,
    /// <summary>The bytes <see cref="MixedText"/> writes: Windows-1252 where it can, UTF-8 for the rest.</summary>
    Mixed,
    Utf8, Gbk, Big5, Windows1252,
}

/// <summary>What <see cref="Text.Detect"/> says about a string's bytes.</summary>
public enum TextKind
{
    Ascii,
    /// <summary>Well-formed UTF-8 from end to end.</summary>
    Utf8,
    /// <summary>Well-formed UTF-8 characters and stray bytes: what a mixed write leaves, or a double-byte code page.</summary>
    Mixed,
    /// <summary>No UTF-8 characters: Windows-1252 or a double-byte code page.</summary>
    SingleByte,
}

/// <summary>Text encodings used by Aurora data.</summary>
public static class Text
{
    /// <summary>
    /// The encoding of strings in Aurora files and compiled scripts. Historically Windows-1252; translated
    /// content (e.g. Chinese TLKs, modules and scripts) stores UTF-8 in the same byte strings. See <see cref="MixedText"/>.
    /// </summary>
    public static Encoding Windows1252 => Bin.Text;

    /// <summary>
    /// A string's bytes. The bytes of colour tokens (&lt;cRGB&gt;) stay raw in every mode. A character the code page
    /// lacks becomes '?' in <see cref="TextMode.Gbk"/>, <see cref="TextMode.Big5"/> and <see cref="TextMode.Windows1252"/>;
    /// those three and <see cref="TextMode.Utf8"/> take real characters, so a string read from a double-byte file
    /// through <see cref="MixedText"/> must be decoded with its code page first.
    /// </summary>
    public static byte[] Encode(string s, TextMode mode = TextMode.Auto) => mode switch
    {
        TextMode.Mixed => Bin.Text.GetBytes(s),
        TextMode.Utf8 => MixedText.Whole(s, Encoding.UTF8),
        TextMode.Gbk => MixedText.Whole(s, MixedText.CodePage(936)),
        TextMode.Big5 => MixedText.Whole(s, MixedText.CodePage(950)),
        TextMode.Windows1252 => MixedText.Whole(s, MixedText.CodePage(1252)),
        _ => MixedText.Auto(s),
    };

    /// <summary>The encoding a string's bytes are written in, colour tokens aside.</summary>
    public static TextKind Detect(ReadOnlySpan<byte> bytes) => MixedText.Detect(bytes.ToArray());
}

/// <summary>
/// Windows-1252 with UTF-8 runs. Decoding: every well-formed UTF-8 multi-byte sequence becomes its character,
/// every other byte is read as Windows-1252, and the three raw bytes of a colour token (&lt;cRGB&gt;) are always
/// Windows-1252. Encoding: characters Windows-1252 can hold are written as one byte (so all existing data round-trips
/// byte for byte); anything else is written as UTF-8.
/// </summary>
public sealed class MixedText : Encoding
{
    static readonly char[] Decode1252 = new char[256];
    static readonly Dictionary<char, byte> Encode1252 = new();

    static MixedText()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var cp = Encoding.GetEncoding(1252);
        var one = new byte[1];
        for (int b = 0; b < 256; b++)
        {
            one[0] = (byte)b;
            char c = cp.GetString(one)[0];
            Decode1252[b] = c;
            if (b >= 0x80) Encode1252.TryAdd(c, (byte)b);
        }
    }

    public override string EncodingName => "Windows-1252 with UTF-8";

    // ---- decoding ----

    /// <summary>Length of a well-formed UTF-8 multi-byte sequence starting at i, or 0.</summary>
    static int Utf8Length(byte[] b, int i, int end)
    {
        byte lead = b[i];
        int n = lead >= 0xF0 && lead <= 0xF4 ? 4 : lead >= 0xE0 ? (lead <= 0xEF ? 3 : 0) : lead >= 0xC2 && lead <= 0xDF ? 2 : 0;
        if (n == 0 || i + n > end) return 0;
        for (int k = 1; k < n; k++) if ((b[i + k] & 0xC0) != 0x80) return 0;
        // Reject overlongs, surrogates and > U+10FFFF.
        if (n == 3 && ((lead == 0xE0 && b[i + 1] < 0xA0) || (lead == 0xED && b[i + 1] >= 0xA0))) return 0;
        if (n == 4 && ((lead == 0xF0 && b[i + 1] < 0x90) || (lead == 0xF4 && b[i + 1] >= 0x90))) return 0;
        return n;
    }

    static bool ColourToken(byte[] b, int i, int end) =>
        i + 5 < end && b[i] == (byte)'<' && (b[i + 1] == (byte)'c' || b[i + 1] == (byte)'C') && b[i + 5] == (byte)'>';

    int Walk(byte[] bytes, int index, int count, char[]? chars, int charIndex)
    {
        int end = index + count, o = charIndex;
        for (int i = index; i < end;)
        {
            if (ColourToken(bytes, i, end))
            {
                for (int k = 0; k < 6; k++) { if (chars != null) chars[o] = Decode1252[bytes[i + k]]; o++; }
                i += 6;
                continue;
            }
            byte b = bytes[i];
            if (b < 0x80) { if (chars != null) chars[o] = (char)b; o++; i++; continue; }
            int n = Utf8Length(bytes, i, end);
            if (n == 0) { if (chars != null) chars[o] = Decode1252[b]; o++; i++; continue; }
            if (chars != null) o += UTF8.GetChars(bytes, i, n, chars, o); else o += UTF8.GetCharCount(bytes, i, n);
            i += n;
        }
        return o - charIndex;
    }

    public override int GetCharCount(byte[] bytes, int index, int count) => Walk(bytes, index, count, null, 0);
    public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex) => Walk(bytes, byteIndex, byteCount, chars, charIndex);
    public override int GetMaxCharCount(int byteCount) => byteCount;

    // ---- encoding ----

    int Emit(char[] chars, int index, int count, byte[]? bytes, int byteIndex)
    {
        int end = index + count, o = byteIndex;
        Span<byte> tmp = stackalloc byte[4];
        for (int i = index; i < end; i++)
        {
            char c = chars[i];
            if (c < 0x80) { if (bytes != null) bytes[o] = (byte)c; o++; continue; }
            if (Encode1252.TryGetValue(c, out var one)) { if (bytes != null) bytes[o] = one; o++; continue; }
            int n;
            if (char.IsHighSurrogate(c) && i + 1 < end && char.IsLowSurrogate(chars[i + 1]))
            {
                n = new Rune(c, chars[i + 1]).EncodeToUtf8(tmp);
                i++;
            }
            else n = Rune.TryCreate(c, out var r) ? r.EncodeToUtf8(tmp) : 0;
            if (n == 0) { tmp[0] = (byte)'?'; n = 1; }
            if (bytes != null) tmp[..n].CopyTo(bytes.AsSpan(o));
            o += n;
        }
        return o - byteIndex;
    }

    public override int GetByteCount(char[] chars, int index, int count) => Emit(chars, index, count, null, 0);
    public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex) => Emit(chars, charIndex, charCount, bytes, byteIndex);
    public override int GetMaxByteCount(int charCount) => charCount * 3 + 3;

    /// <summary>True when every character of <paramref name="s"/> fits in Windows-1252 (one byte each).</summary>
    public static bool Fits1252(string s)
    {
        foreach (var c in s) if (c >= 0x80 && !Encode1252.ContainsKey(c)) return false;
        return true;
    }

    // ---- whole strings ----

    internal static Encoding CodePage(int page) => Encoding.GetEncoding(page, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback);

    /// <summary>True for a colour token's six characters: its three values are Windows-1252 bytes, not text.</summary>
    static bool ColourToken(string s, int i)
    {
        if (i + 5 >= s.Length || s[i] != '<' || s[i + 1] is not ('c' or 'C') || s[i + 5] != '>') return false;
        for (int k = 2; k < 5; k++) if (s[i + k] >= 0x80 && !Encode1252.ContainsKey(s[i + k])) return false;
        return true;
    }

    internal static byte[] Whole(string s, Encoding encoding)
    {
        var o = new MemoryStream(s.Length * 3);
        int from = 0;
        for (int i = 0; i <= s.Length; i++)
        {
            bool token = i < s.Length && ColourToken(s, i);
            if (!token && i < s.Length) continue;
            if (i > from) o.Write(encoding.GetBytes(s[from..i]));
            if (!token) break;
            for (int k = 0; k < 6; k++) o.WriteByte(s[i + k] < 0x80 ? (byte)s[i + k] : Encode1252[s[i + k]]);
            i += 5;
            from = i + 1;
        }
        return o.ToArray();
    }

    internal static TextKind Detect(byte[] b)
    {
        bool wide = false, stray = false;
        for (int i = 0; i < b.Length;)
        {
            if (ColourToken(b, i, b.Length)) { i += 6; continue; }
            if (b[i] < 0x80) { i++; continue; }
            int n = Utf8Length(b, i, b.Length);
            if (n == 0) { stray = true; i++; }
            else { wide = true; i += n; }
        }
        return wide ? stray ? TextKind.Mixed : TextKind.Utf8 : stray ? TextKind.SingleByte : TextKind.Ascii;
    }

    /// <summary>
    /// Whole-string UTF-8 for text that can only be read as such, the mixed bytes otherwise. Files in GBK or Big5 come in
    /// as Windows-1252 characters with the odd chance UTF-8 one, and must go out with the bytes they came with, so a
    /// Windows-1252 character beside wide ones only counts as text where a double-byte one would not leave it. The bytes
    /// always read back as the same string.
    /// </summary>
    internal static byte[] Auto(string s)
    {
        var mixed = Bin.Text.GetBytes(s);
        if (Fits1252(s) || Detect(mixed) == TextKind.Utf8 || !ReadsAsText(s)) return mixed;
        var whole = Whole(s, Encoding.UTF8);
        return Bin.Text.GetString(whole) == s ? whole : mixed;
    }

    static bool ReadsAsText(string s)
    {
        static bool High(char c) => c is >= '\u0080' and <= '\u00FF';
        static bool AsciiLetter(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c < 0x80) continue;
            if (ColourToken(s, i)) { i += 5; continue; }
            if (!Encode1252.ContainsKey(c))
            {
                // a control, private use or unassigned character is a chance one
                if (char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.PrivateUse
                    or System.Globalization.UnicodeCategory.OtherNotAssigned) return false;
                continue;
            }
            if (c > 0xFF) continue;      // curly quotes, dashes, the ellipsis: bytes 0x80-0x9F, which GB2312 and Big5 never use
            char before = i > 0 ? s[i - 1] : ' ', after = i + 1 < s.Length ? s[i + 1] : ' ';
            if (High(before) || High(after)) return false;
            if (c >= '\u00C0' && c is not ('\u00D7' or '\u00F7'))
            {
                if (!AsciiLetter(before) && !AsciiLetter(after)) return false;      // a word's letter stands by a plain one
            }
            else if (c is not ('\u00A0' or '\u00A7' or '\u00A9' or '\u00AB' or '\u00AE' or '\u00B0' or '\u00B1' or '\u00B7' or '\u00BB' or '\u00D7' or '\u00F7')) return false;
        }
        return true;
    }
}
