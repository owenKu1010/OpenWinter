using System.Text;
using OpenWinter.Aurora;
using OpenWinter.Aurora.Formats;
using Xunit;

public class MixedTextTests
{
    static readonly Encoding T = Text.Windows1252;

    [Fact]
    public void Utf8ChineseDecodes()
    {
        var bytes = Encoding.UTF8.GetBytes("俄拉萨沃之预言者 (Prophet)");
        Assert.Equal("俄拉萨沃之预言者 (Prophet)", T.GetString(bytes));
    }

    [Fact]
    public void Cp1252StillDecodes()
    {
        var bytes = new byte[] { (byte)'C', 0xE9, (byte)'s', (byte)'a', (byte)'r', 0x20, 0x93, (byte)'q', 0x94, 0x20, 0x80 };
        Assert.Equal("César “q” €", T.GetString(bytes));
    }

    [Fact]
    public void ColourTokenBytesStayRaw()
    {
        // <c + C3 A9 00 + > would be "é" as UTF-8; inside a token it must stay three Windows-1252 characters.
        var bytes = new List<byte> { (byte)'<', (byte)'c', 0xC3, 0xA9, 0x00, (byte)'>' };
        bytes.AddRange(Encoding.UTF8.GetBytes("中文</c>"));
        var s = T.GetString(bytes.ToArray());
        Assert.Equal("<cÃ©\0>中文</c>", s);
    }

    [Theory]
    [InlineData("plain ascii")]
    [InlineData("César “q” €")]
    [InlineData("转位者 Elocater")]
    [InlineData("<cþ\u0001\u0001>红色</c>")]
    public void RoundTrips(string s) => Assert.Equal(s, T.GetString(T.GetBytes(s)));

    [Theory]
    [InlineData(10, GffType.Byte)]
    [InlineData(255, GffType.Byte)]
    [InlineData(256, GffType.Word)]
    [InlineData(506, GffType.Word)]
    public void RowIdsBeyond255SurviveAGffRoundTrip(int row, GffType expected)
    {
        var s = new GffStruct().SetRowId("LvlStatClass", row);
        var back = Gff.Read(Gff.Write(s, "BIC "));
        Assert.Equal(row, back.GetInt("LvlStatClass"));
        Assert.Equal(expected, back.Field("LvlStatClass")!.Type);
    }

    [Fact]
    public void ChineseStringsSurviveAGffRoundTrip()
    {
        var s = new GffStruct().SetString("FirstName", "转位者").SetString("LastName", "César");
        var back = Gff.Read(Gff.Write(s, "BIC "));
        Assert.Equal("转位者", back.GetString("FirstName"));
        Assert.Equal("César", back.GetString("LastName"));
    }

    [Fact]
    public void Cp1252TextKeepsItsBytes()
    {
        var bytes = new byte[] { (byte)'C', 0xE9, (byte)'s', 0x93, 0x80 };
        Assert.Equal(bytes, T.GetBytes(T.GetString(bytes)));
    }

    [Theory]
    [InlineData("“你好”")]
    [InlineData("约翰·史密斯——走吧……")]
    [InlineData("José 说：‘是’")]
    [InlineData("<cþ>“红色”</c>")]
    [InlineData("转位者 Elocater")]
    public void ChineseTextIsWrittenAsUtf8FromEndToEnd(string text)
    {
        var bytes = Text.Encode(text);
        Assert.Equal(TextKind.Utf8, Text.Detect(bytes));
        Assert.Equal(text, T.GetString(bytes));
        var gff = Gff.Write(new GffStruct().SetString("Text", text).SetLocString("Name", new LocString(text)), "BIC ");
        Assert.Equal(2, Count(gff, bytes));
        Assert.Equal((text, text), (Gff.Read(gff).GetString("Text"), Gff.Read(gff).GetString("Name")));
    }

    static int Count(byte[] all, byte[] part)
    {
        int n = 0;
        for (int at = 0, i; (i = all.AsSpan(at).IndexOf(part)) >= 0; at += i + 1) n++;
        return n;
    }

    [Fact]
    public void AColourTokenIsNotMadeOfText()
    {
        // whole-string UTF-8 would make the six bytes <c é 1 > a token, so the bytes stay as they were
        const string text = "<cé1>你好";
        Assert.Equal(T.GetBytes(text), Text.Encode(text));
        // the three raw bytes of a real one stay
        Assert.Equal([(byte)'<', (byte)'c', 0xFE, 1, 1, (byte)'>'], Text.Encode("<cþ>“红色”")[..6]);
    }

    [Theory]
    [InlineData("César “q” €")]
    [InlineData("……")]
    public void TextThatFitsWindows1252KeepsItsBytes(string text) => Assert.Equal(T.GetBytes(text), Text.Encode(text));

    [Theory]
    [InlineData(936, "祝福降临于你，旅行者。要知道你的奋斗并非徒劳。充满信心地走你的路。")]
    [InlineData(936, "佰分之一")]
    [InlineData(950, "漫長旅程的終點臨近了，旅行者。")]
    public void DoubleByteTextIsWrittenAsBefore(int page, string text)
    {
        var read = T.GetString(Encoding.GetEncoding(page).GetBytes(text));
        Assert.Equal(T.GetBytes(read), Text.Encode(read));
    }

    [Fact]
    public void AStringCanBeWrittenInANamedEncoding()
    {
        const string text = "<cþ>你“好”";
        byte[] token = [(byte)'<', (byte)'c', 0xFE, 1, 1, (byte)'>'];
        Assert.Equal([.. token, .. Encoding.UTF8.GetBytes("你“好”")], Text.Encode(text, TextMode.Utf8));
        Assert.Equal([.. token, .. Encoding.GetEncoding(936).GetBytes("你“好”")], Text.Encode(text, TextMode.Gbk));
        Assert.Equal([.. token, .. Encoding.GetEncoding(950).GetBytes("你“好”")], Text.Encode(text, TextMode.Big5));
        Assert.Equal([.. token, (byte)'?', 0x93, (byte)'?', 0x94], Text.Encode(text, TextMode.Windows1252));
        Assert.Equal(T.GetBytes(text), Text.Encode(text, TextMode.Mixed));
    }

    [Fact]
    public void BytesAreToldApart()
    {
        Assert.Equal(TextKind.Ascii, Text.Detect("<cabc>x"u8));
        Assert.Equal(TextKind.Utf8, Text.Detect("你好"u8));
        Assert.Equal(TextKind.Mixed, Text.Detect([0x93, 0xE4, 0xBD, 0xA0]));
        Assert.Equal(TextKind.SingleByte, Text.Detect([0x93, (byte)'q', 0x94]));
        Assert.Equal(TextKind.Utf8, Text.Detect([(byte)'<', (byte)'c', 0xFE, 1, 1, (byte)'>', 0xE4, 0xBD, 0xA0]));
    }
}
