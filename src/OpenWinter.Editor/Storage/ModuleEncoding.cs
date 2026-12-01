namespace OpenWinter.Editor.Storage;

/// <summary>
/// Which encoding a module's existing text is in, and so which one new text should use.
/// <see cref="Certain"/> is false when the evidence is thin or split; the editor then asks
/// before writing the first non-ASCII text.
/// </summary>
public sealed record EncodingVerdict(TextKind Kind, bool Certain, long Utf8, long Gbk, long Big5, long GbkOrBig5, long Western)
{
    public long NonAscii => Utf8 + Gbk + Big5 + GbkOrBig5 + Western;
}

public static class ModuleEncoding
{
    /// <summary>Classifies every text in every readable GFF of the archive.</summary>
    public static EncodingVerdict Survey(ErfArchive archive)
    {
        var counts = new long[7];
        foreach (var item in archive.Items)
        {
            var data = archive.Read(item);
            if (!ModuleFile.LooksLikeGff(data)) continue;
            GffDocument doc;
            try { doc = GffDocument.Load(data); }
            catch (GffFormatException) { continue; }
            foreach (var raw in GffDocument.Texts(doc.Root)) counts[(int)TextCodec.Detect(raw)]++;
        }
        return Decide(counts);
    }

    /// <summary>
    /// Decides from counts indexed by <see cref="TextKind"/>. A module with no non-ASCII text
    /// gets UTF-8. Otherwise the largest group wins (UTF-8, then Chinese code pages, then
    /// Western, on a tie), and the verdict is certain only when that group holds nine tenths
    /// of the non-ASCII strings. Mixed strings count as UTF-8: they are UTF-8 text damaged by
    /// a writer, and UTF-8 is what repairs them.
    /// </summary>
    public static EncodingVerdict Decide(long[] counts)
    {
        long utf8 = counts[(int)TextKind.Utf8] + counts[(int)TextKind.Mixed];
        long gbk = counts[(int)TextKind.Gbk], big5 = counts[(int)TextKind.Big5], either = counts[(int)TextKind.GbkOrBig5];
        long western = counts[(int)TextKind.Western];
        long dbcs = gbk + big5 + either, total = utf8 + dbcs + western;
        EncodingVerdict Make(TextKind kind, bool certain) => new(kind, certain, utf8, gbk, big5, either, western);
        if (total == 0) return Make(TextKind.Utf8, true);
        if (utf8 >= dbcs && utf8 >= western) return Make(TextKind.Utf8, utf8 * 10 >= total * 9);
        if (western > dbcs) return Make(TextKind.Western, western * 10 >= total * 9);
        // Text valid as both code pages says nothing about which; only strings valid in one alone do.
        bool told = gbk != big5 && dbcs * 10 >= total * 9;
        return Make(big5 > gbk ? TextKind.Big5 : TextKind.Gbk, told);
    }
}
