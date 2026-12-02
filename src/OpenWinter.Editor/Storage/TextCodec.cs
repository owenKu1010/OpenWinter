using System.Text;

namespace OpenWinter.Editor.Storage;

/// <summary>What the bytes of one stored string look like.</summary>
public enum TextKind
{
    /// <summary>Only 7-bit bytes: the same in every encoding.</summary>
    Ascii,
    Utf8,
    Gbk,
    Big5,
    /// <summary>Valid as both GBK and Big5; the module's other strings decide.</summary>
    GbkOrBig5,
    /// <summary>Single-byte Western text (Windows-1252).</summary>
    Western,
    /// <summary>UTF-8 sequences with stray single high bytes in between.</summary>
    Mixed,
}

/// <summary>
/// Text as modules store it: raw bytes in one of several encodings, with colour tokens
/// (<c>&lt;cRGB&gt;</c>, three raw bytes) that belong to no encoding. The editor keeps the
/// stored bytes of every string it does not change, and writes a changed string wholly in
/// one encoding, so a UTF-8 module stays UTF-8 and a GBK module stays GBK.
/// </summary>
public static class TextCodec
{
    static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
    static readonly Encoding StrictGbk, StrictBig5, StrictWestern, LooseWestern;

    static TextCodec()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        StrictGbk = Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        StrictBig5 = Encoding.GetEncoding(950, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        StrictWestern = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        LooseWestern = Encoding.GetEncoding(1252);
    }

    /// <summary>Classifies stored bytes. Colour-token payload bytes are ignored.</summary>
    public static TextKind Detect(ReadOnlySpan<byte> raw)
    {
        if (raw.IndexOfAnyInRange((byte)0x80, (byte)0xFF) < 0) return TextKind.Ascii;
        var text = StripTokens(raw);
        if (text.AsSpan().IndexOfAnyInRange((byte)0x80, (byte)0xFF) < 0) return TextKind.Ascii;
        if (Valid(StrictUtf8, text)) return TextKind.Utf8;
        bool gbk = Valid(StrictGbk, text), big5 = Valid(StrictBig5, text);
        if (gbk && big5) return TextKind.GbkOrBig5;
        if (gbk) return TextKind.Gbk;
        if (big5) return TextKind.Big5;
        return HasUtf8Sequence(text) ? TextKind.Mixed : TextKind.Western;
    }

    /// <summary>
    /// Decodes stored bytes for display and editing. Colour-token payload bytes become the
    /// characters U+0000..U+00FF of the same value. <see cref="TextKind.Mixed"/> decodes the
    /// UTF-8 sequences it finds and reads every other high byte as Windows-1252.
    /// </summary>
    public static string Decode(ReadOnlySpan<byte> raw, TextKind kind)
    {
        var sb = new StringBuilder(raw.Length);
        int at = 0;
        while (at < raw.Length)
        {
            int token = FindToken(raw, at);
            int end = token < 0 ? raw.Length : token;
            if (end > at) sb.Append(DecodeRun(raw[at..end], kind));
            if (token < 0) break;
            sb.Append("<c").Append((char)raw[token + 2]).Append((char)raw[token + 3]).Append((char)raw[token + 4]).Append('>');
            at = token + 6;
        }
        return sb.ToString();
    }

    /// <summary>
    /// Encodes a whole string in one encoding. Throws <see cref="EncoderFallbackException"/> when a
    /// character has no form in it (a Chinese character in <see cref="TextKind.Western"/>, say), so the
    /// caller can ask the user instead of writing a question mark.
    /// </summary>
    public static byte[] Encode(string text, TextKind kind)
    {
        var enc = kind switch
        {
            TextKind.Ascii or TextKind.Utf8 or TextKind.Mixed => StrictUtf8,
            TextKind.Gbk or TextKind.GbkOrBig5 => StrictGbk,
            TextKind.Big5 => StrictBig5,
            _ => StrictWestern,
        };
        var ms = new MemoryStream(text.Length + 8);
        int at = 0;
        while (at < text.Length)
        {
            int token = FindToken(text, at);
            int end = token < 0 ? text.Length : token;
            if (end > at) ms.Write(enc.GetBytes(text.Substring(at, end - at)));
            if (token < 0) break;
            ms.WriteByte((byte)'<');
            ms.WriteByte((byte)'c');
            for (int i = 2; i < 5; i++) ms.WriteByte((byte)text[token + i]);
            ms.WriteByte((byte)'>');
            at = token + 6;
        }
        return ms.ToArray();
    }

    /// <summary>True when <paramref name="text"/> can be written in <paramref name="kind"/> without loss.</summary>
    public static bool CanEncode(string text, TextKind kind)
    {
        try { Encode(text, kind); return true; }
        catch (EncoderFallbackException) { return false; }
    }

    static string DecodeRun(ReadOnlySpan<byte> run, TextKind kind)
    {
        switch (kind)
        {
            case TextKind.Ascii or TextKind.Utf8 when Valid(StrictUtf8, run): return StrictUtf8.GetString(run);
            case TextKind.Gbk or TextKind.GbkOrBig5 when Valid(StrictGbk, run): return StrictGbk.GetString(run);
            case TextKind.Big5 when Valid(StrictBig5, run): return StrictBig5.GetString(run);
            case TextKind.Western: return LooseWestern.GetString(run);
        }
        // Mixed, or bytes that are not what the caller said: UTF-8 where it parses, Windows-1252 elsewhere.
        var sb = new StringBuilder(run.Length);
        int at = 0;
        while (at < run.Length)
        {
            int n = Utf8Length(run, at);
            if (n > 1) { sb.Append(StrictUtf8.GetString(run.Slice(at, n))); at += n; }
            else if (run[at] < 0x80) sb.Append((char)run[at++]);
            else sb.Append(LooseWestern.GetString(run.Slice(at++, 1)));
        }
        return sb.ToString();
    }

    static bool Valid(Encoding strict, ReadOnlySpan<byte> bytes)
    {
        try { strict.GetCharCount(bytes); return true; }
        catch (DecoderFallbackException) { return false; }
    }

    static bool HasUtf8Sequence(ReadOnlySpan<byte> bytes)
    {
        for (int i = 0; i < bytes.Length; i++)
            if (bytes[i] >= 0xC2 && Utf8Length(bytes, i) > 1) return true;
        return false;
    }

    /// <summary>Length of the well-formed multi-byte UTF-8 sequence at <paramref name="at"/>, or 1.</summary>
    static int Utf8Length(ReadOnlySpan<byte> b, int at)
    {
        byte lead = b[at];
        int n = lead >= 0xF0 && lead <= 0xF4 ? 4 : lead >= 0xE0 ? 3 : lead >= 0xC2 ? 2 : 1;
        if (lead >= 0xF5 || n == 1 || at + n > b.Length) return 1;
        return Valid(StrictUtf8, b.Slice(at, n)) ? n : 1;
    }

    static int FindToken(ReadOnlySpan<byte> raw, int from)
    {
        for (int i = from; i + 5 < raw.Length; i++)
            if (raw[i] == '<' && raw[i + 1] == 'c' && raw[i + 5] == '>') return i;
        return -1;
    }

    static int FindToken(string text, int from)
    {
        for (int i = from; i + 5 < text.Length; i++)
            if (text[i] == '<' && text[i + 1] == 'c' && text[i + 5] == '>' && text[i + 2] <= 0xFF && text[i + 3] <= 0xFF && text[i + 4] <= 0xFF) return i;
        return -1;
    }

    static byte[] StripTokens(ReadOnlySpan<byte> raw)
    {
        var ms = new MemoryStream(raw.Length);
        int at = 0;
        while (at < raw.Length)
        {
            int token = FindToken(raw, at);
            int end = token < 0 ? raw.Length : token;
            ms.Write(raw[at..end]);
            if (token < 0) break;
            at = token + 6;
        }
        return ms.ToArray();
    }
}
