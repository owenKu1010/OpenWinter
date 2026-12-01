using OpenWinter.Aurora.Textures;
using OpenWinter.Client.Views.WorldFx.Logic;
using OpenWinter.Content;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>What HD art needs: BC5 normal maps, and parts that wear their own race's palette texture.</summary>
public class HdArtTests
{
    [Theory]
    // The stock large-phenotype heads name their race's normal heads.
    [InlineData("pmo2_head001", "pmo0_head001", "pmh0_head001", true)]
    [InlineData("pme2_head012", "pme0_head007", "pmh0_head012", true)]
    [InlineData("PFD2_chest001", "pfd0_chest001", "pfh0_chest001", true)]
    // Elf or dwarf chest 12 names the human vest of chest 13 and wears the human chest 12 (scene pavel).
    [InlineData("pme0_chest012", "pmh0_chest013", "pmh0_chest012", false)]
    // Humans, parts with a PLT of their own and bitmaps of another gender keep the measured rule.
    [InlineData("pmh2_head002", "pmh0_head009", "pmh0_head002", false)]
    [InlineData("pfo0_chest001", "pfo0_chest002", "pfo0_chest001", false)]
    [InlineData("pfo2_footl001", "pmo0_footl001", "pfh0_footl001", false)]
    [InlineData("helm_001", "helm_002", "helm_003", false)]
    public void PartsKeepTheirRacesBitmap(string part, string bitmap, string chosen, bool keeps) =>
        Assert.Equal(keeps, PartTextureNames.KeepsBitmap(part, bitmap, chosen));

    static byte[] Dds(int w, int h, int mips, string fourcc, byte[] data)
    {
        var b = new byte[128 + data.Length];
        "DDS "u8.CopyTo(b);
        BitConverter.TryWriteBytes(b.AsSpan(12), h);
        BitConverter.TryWriteBytes(b.AsSpan(16), w);
        BitConverter.TryWriteBytes(b.AsSpan(28), mips);
        BitConverter.TryWriteBytes(b.AsSpan(80), 4);
        System.Text.Encoding.ASCII.GetBytes(fourcc).CopyTo(b, 84);
        data.CopyTo(b, 128);
        return b;
    }

    [Fact]
    public void Ati2IsReadAsBc5WithItsMips()
    {
        // 8x8, 4x4, 2x2, 1x1: 4 + 1 + 1 + 1 blocks of 16 bytes.
        var t = TextureDecoder.DecodeDds(Dds(8, 8, 4, "ATI2", new byte[7 * 16]));
        Assert.NotNull(t);
        Assert.Equal(TextureFormat.Bc5, t.Format);
        Assert.Equal(4, t.MipCount);
        Assert.True(t.FlipV);
        Assert.False(t.HasAlpha);
        Assert.Null(TextureDecoder.DecodeDds(Dds(8, 8, 1, "ATI2", new byte[16])));
    }

    /// <summary>The 3-bit code of texel (x, y) in a channel's eight bytes.</summary>
    static int Code(ReadOnlySpan<byte> channel, int x, int y)
    {
        ulong bits = 0;
        for (int i = 0; i < 6; i++) bits |= (ulong)channel[2 + i] << (8 * i);
        return (int)((bits >> (3 * (y * 4 + x))) & 7);
    }

    [Fact]
    public void FlippingBc5ReversesItsRows()
    {
        var data = new byte[7 * 16];
        new Random(5).NextBytes(data);
        var t = TextureDecoder.DecodeDds(Dds(8, 8, 4, "ATI2", data))!;
        var f = TextureDecoder.FlipBc5(t)!;
        Assert.False(f.FlipV);
        int at = 0;
        foreach (int size in new[] { 8, 4, 2, 1 })
        {
            int blocks = Math.Max(1, size / 4);
            for (int channel = 0; channel < 2; channel++)
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int from = at + ((size - 1 - y) / 4 * blocks + x / 4) * 16 + channel * 8, to = at + (y / 4 * blocks + x / 4) * 16 + channel * 8;
                        Assert.Equal(t.Data[from], f.Data[to]);
                        Assert.Equal(Code(t.Data.AsSpan(from, 8), x % 4, (size - 1 - y) % 4), Code(f.Data.AsSpan(to, 8), x % 4, y % 4));
                    }
            at += blocks * blocks * 16;
        }
        Assert.Equal(t.Data, TextureDecoder.FlipBc5(f)!.Data);
        Assert.Null(TextureDecoder.FlipBc5(new TextureData { Width = 4, Height = 4, Format = TextureFormat.Dxt5, Data = new byte[16] }));
    }
}
