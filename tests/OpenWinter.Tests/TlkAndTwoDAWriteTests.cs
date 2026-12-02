using System.Text;
using OpenWinter.Aurora;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>TalkTable.ReadEntries / Write and TwoDADocument: the writing side of talk tables and 2DA tables.</summary>
public class TlkAndTwoDAWriteTests
{
    static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void AWrittenTalkTableReadsBackThroughTalkTable()
    {
        var entries = new List<TlkEntry>
        {
            new("Bad Strref"),
            new(""),
            new("Hello there", "vs_hello", 1.5f),
            new("中文：<cþ\u0001\u0001>红字</c> 完"),
            new("", "only_sound"),
        };
        var bytes = TalkTable.Write(entries, language: 2);
        var talk = new TalkTable(bytes, bytes);
        Assert.Equal("Bad Strref", talk.Get(0));
        Assert.Equal("", talk.Get(1));
        Assert.Equal("Hello there", talk.Get(2));
        Assert.Equal("vs_hello", talk.Sound(2));
        Assert.Equal(entries[3].Text, talk.Get(3));
        Assert.Equal(entries[3].Text, talk.Get(3 | TalkTable.CustomFlag));
        Assert.Equal("only_sound", talk.Sound(4));
        Assert.Equal("", talk.Get(5));

        var back = TalkTable.ReadEntries(bytes, out int language);
        Assert.Equal(2, language);
        Assert.Equal(entries.Select(e => (e.Text, e.Sound, e.SoundLength)), back.Select(e => (e.Text, e.Sound, e.SoundLength)));
        Assert.Equal(new uint[] { 1, 0, 7, 1, 2 }, back.Select(e => e.Flags));
    }

    [Fact]
    public void FlagsReadFromAFileAreKeptAndAutoIsWorkedOut()
    {
        // A published table with text and no "text present" flag keeps it that way through a read and a write.
        var odd = TalkTable.Write([new("text", Flags: 0), new("x", "snd", 2f, Flags: 1, VolumeVariance: 3, PitchVariance: 4)]);
        var read = TalkTable.ReadEntries(odd, out _);
        Assert.Equal(new TlkEntry("text", Flags: 0), read[0]);
        Assert.Equal(new TlkEntry("x", "snd", 2f, 1, 3, 4), read[1]);
        Assert.Equal(odd, TalkTable.Write(read));
        Assert.Equal("text", new TalkTable(odd, null).Get(0));
    }

    [Fact]
    public void AnEmptyTableAndALongSoundNameAndAModeAreWritten()
    {
        var empty = TalkTable.Write([]);
        Assert.Equal(20, empty.Length);
        Assert.Empty(TalkTable.ReadEntries(empty, out int language));
        Assert.Equal(0, language);
        Assert.Throws<InvalidDataException>(() => TalkTable.ReadEntries(Bytes("not a table at all, no"), out _));

        var cut = TalkTable.ReadEntries(TalkTable.Write([new("", "abcdefghijklmnopqrstuvwxyz")]), out _);
        Assert.Equal("abcdefghijklmnop", cut[0].Sound);

        var gbk = TalkTable.Write([new("中文")], mode: TextMode.Gbk);
        Assert.Equal(20 + 40 + 4, gbk.Length);
        Assert.Equal(new byte[] { 0xD6, 0xD0, 0xCE, 0xC4 }, gbk[60..]);
        var utf8 = TalkTable.Write([new("中文")], mode: TextMode.Utf8);
        Assert.Equal(Encoding.UTF8.GetBytes("中文"), utf8[60..]);
    }

    const string Table = "2DA V2.0\r\nDEFAULT: \"no value\"\r\n      Label   Value Note\r\n0     First   1     ****\r\n1     \"Two words\" 0x10 \"\"\r\n5     Skipped 3     x   extra\r\nname  NotANumber 4 y\r\n1     Again   9     z\r\n";

    [Fact]
    public void ADocumentKeepsDefaultLabelsAndTheOrderOfLines()
    {
        var d = TwoDADocument.Load(Bytes(Table));
        Assert.Equal("no value", d.Default);
        Assert.Equal(["Label", "Value", "Note"], d.Columns);
        Assert.Equal(["0", "1", "5", "name", "1"], d.Rows.Select(r => r.Label));
        Assert.Equal(["First", "1", ""], d.Rows[0].Cells);
        Assert.Equal(["Two words", "0x10", ""], d.Rows[1].Cells);
        Assert.Equal(["Skipped", "3", "x", "extra"], d.Rows[2].Cells);
        Assert.Equal("\r\n", d.NewLine);

        var saved = d.Save();
        var text = Encoding.UTF8.GetString(saved);
        Assert.StartsWith("2DA V2.0\r\nDEFAULT: \"no value\"\r\n", text);
        Assert.Contains("\r\n1     \"Two words\"  0x10   ****", text);
        Assert.Contains("\r\nname  NotANumber", text);
        Assert.Equal(saved, TwoDADocument.Load(saved).Save());

        // What the game reads is the same from the document as from the file: row 1 is the later line, 2-4 are blank.
        var game = TwoDA.Parse(Bytes(Table));
        var mine = d.ToTable();
        Assert.Equal(game.RowCount, mine.RowCount);
        Assert.Equal(7, mine.RowCount);
        for (int r = 0; r < game.RowCount; r++)
            for (int c = 0; c < game.Columns.Length; c++) Assert.Equal(game.Get(r, c), mine.Get(r, c));
        Assert.Equal("Again", mine.Get(1, "Label"));
        Assert.Equal("Skipped", mine.Get(5, "Label"));
        Assert.Equal("NotANumber", mine.Get(6, "Label"));
    }

    [Fact]
    public void WithoutADefaultLineNoneIsWrittenAndAnEmptyOneStays()
    {
        var plain = TwoDADocument.Load(Bytes("2DA V2.0\n\nA B\n0 1 2\n"));
        Assert.Null(plain.Default);
        Assert.Equal("\n", plain.NewLine);
        Assert.Equal("2DA V2.0\n\n   A  B\n0  1  2\n", Encoding.UTF8.GetString(plain.Save()));

        var bare = TwoDADocument.Load(Bytes("2DA V2.0\nDEFAULT:\nA\n0 1\n"));
        Assert.Equal("", bare.Default);
        Assert.StartsWith("2DA V2.0\nDEFAULT: \n", Encoding.UTF8.GetString(bare.Save()));
        Assert.Equal("7", TwoDADocument.Load(Bytes("2DA V2.0\nDEFAULT:7\nA\n")).Default);
        Assert.Equal("7", TwoDADocument.Load(Bytes("2DA V2.0\ndefault 7\nA\n")).Default);

        Assert.Throws<InvalidDataException>(() => TwoDADocument.Load(Bytes("2DA V2.b\n\0\0")));
    }

    [Fact]
    public void ColumnsAreAddedRemovedAndRenamedAndANewDocumentIsWritten()
    {
        var d = new TwoDADocument { Columns = ["Label"] };
        d.Rows.Add(new TwoDARow("0", ["a"]));
        d.Rows.Add(new TwoDARow("", []));              // no label: its line number; no cells: filled out
        d.AddColumn("Cost", fill: "5");
        d.AddColumn("First", 0);
        Assert.Equal(["First", "Label", "Cost"], d.Columns);
        Assert.Equal(["", "a", "5"], d.Rows[0].Cells);
        Assert.Equal(1, d.ColumnIndex("LABEL"));
        Assert.Equal(-1, d.ColumnIndex("nope"));
        Assert.True(d.RenameColumn(2, "Price"));
        Assert.False(d.RenameColumn(3, "x"));
        Assert.True(d.RemoveColumn(0));
        Assert.False(d.RemoveColumn(9));
        Assert.Equal("2DA V2.0\r\n\r\n   Label  Price\r\n0  a      5\r\n1  ****   5\r\n", Encoding.UTF8.GetString(d.Save()));
        var t = d.ToTable();
        Assert.Equal(2, t.RowCount);
        Assert.Equal(5, t.GetInt(1, "Price"));
    }

    [Fact]
    public void TextKeepsItsBytesThroughADocument()
    {
        // GBK bytes come in as Windows-1252 characters and must go out as the bytes they were.
        var gbk = Encoding.ASCII.GetBytes("2DA V2.0\n\nName\n0 ").Concat(new byte[] { 0xD6, 0xD0, 0xCE, 0xC4 }).Concat(Bytes("\n1 中文\n")).ToArray();
        var saved = TwoDADocument.Load(gbk).Save();
        Assert.Equal(Encoding.ASCII.GetBytes("2DA V2.0\n\n   Name\n0  ").Concat(new byte[] { 0xD6, 0xD0, 0xCE, 0xC4 }).Concat(Bytes("\n1  中文\n")).ToArray(), saved);
    }

    [DataFact]
    public void TheGamesTalkTablesComeBackEntryForEntry()
    {
        var files = new List<string> { TestData.Paths.BaseTlk };
        var user = Path.Combine(TestData.Config!.UserRoot, "tlk");
        if (Directory.Exists(user)) files.AddRange(Directory.GetFiles(user, "*.tlk"));
        Assert.True(File.Exists(files[0]));
        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            var entries = TalkTable.ReadEntries(bytes, out int language);
            Assert.NotEmpty(entries);
            var written = TalkTable.Write(entries, language);
            var back = TalkTable.ReadEntries(written, out int language2);
            Assert.Equal(language, language2);
            Assert.Equal(entries.Count, back.Count);
            for (int i = 0; i < entries.Count; i++) Assert.True(entries[i] == back[i], $"{Path.GetFileName(file)} {i}");
            // The stock table comes back byte for byte: strings in entry order, each written as it was read.
            // Published tables do not always: where a string's bytes read as text in more than one way, the text
            // is what is kept (every entry compares equal above), not the bytes.
            if (file == files[0])
            {
                int same = written.AsSpan().CommonPrefixLength(bytes);
                Assert.True(same == bytes.Length && written.Length == bytes.Length,
                    $"{Path.GetFileName(file)}: differs at byte {same} (entry {(same - 20) / 40}), {written.Length} / {bytes.Length} bytes");
            }
        }
    }

    [DataFact]
    public void EveryTwoDAOfTheGameAndTheModuleReadsTheSameThroughADocument()
    {
        int seen = 0;
        // The base game, and the 2DA haks in the user's hak folder (PRC and the like) where there are any.
        var hakDir = Path.Combine(TestData.Config!.UserRoot, "hak");
        var haks = Directory.Exists(hakDir)
            ? Directory.GetFiles(hakDir, "*2da*.hak").Select(f => Path.GetFileNameWithoutExtension(f)!).ToArray() : [];
        using var basegame = ResMan.ForClient(TestData.Paths, Array.Empty<string>(), "");
        using var withHaks = ResMan.ForClient(TestData.Paths, haks, "");
        foreach (var rm in new[] { basegame, withHaks })
            foreach (var name in rm.All(ResType.TwoDA).Select(k => k.ResRef).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var bytes = rm.Read(name, ResType.TwoDA);
                if (bytes == null || bytes.Length < 8 || Encoding.ASCII.GetString(bytes, 0, 8) != "2DA V2.0") continue;
                var game = TwoDA.Parse(bytes);
                var doc = TwoDADocument.Load(bytes);
                var saved = doc.Save();
                var mine = TwoDA.Parse(saved);
                Assert.True(game.Columns.SequenceEqual(mine.Columns), name);
                Assert.True(game.RowCount == mine.RowCount, name);
                for (int r = 0; r < game.RowCount; r++)
                    for (int c = 0; c < game.Columns.Length; c++)
                        if (game.Get(r, c) != mine.Get(r, c)) Assert.Fail($"{name} row {r} {game.Columns[c]}: '{game.Get(r, c)}' / '{mine.Get(r, c)}'");
                Assert.True(saved.AsSpan().SequenceEqual(TwoDADocument.Load(saved).Save()), name);
                seen++;
            }
        Assert.True(seen > 500, seen.ToString());
    }
}
