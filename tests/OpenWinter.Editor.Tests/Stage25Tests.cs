using System.Text;
using OpenWinter.Editor.Commands;
using OpenWinter.Editor.Storage;
using Xunit;

namespace OpenWinter.Editor.Tests;

/// <summary>Stage 25: how a placeable is turned and scaled, and the seat variables (request 394).</summary>
public sealed class Stage25Tests
{
    static byte[] Enc(string s) => Encoding.Latin1.GetBytes(s);
    static string Dec(byte[] b) => Encoding.Latin1.GetString(b);

    static GffStruct Placeable()
    {
        var p = new GffStruct { Id = 9 };
        p.Set("Bearing", GffType.Float, BitConverter.SingleToUInt32Bits(1f));
        return p;
    }

    [Fact]
    public void NoFieldsIsTheDefaults()
    {
        var look = PlaceableLook.Read(Placeable());
        Assert.Equal(PlaceableLook.None, look);
        Assert.True(look.IsNone);
        Assert.Null(look.Write(Placeable())); // nothing to write
    }

    [Fact]
    public void WriteReadUndo()
    {
        var p = Placeable();
        var look = PlaceableLook.None with { Scale = 2, ScaleZ = 0.5f, RotateX = 180, TranslateZ = 0.25f };
        var cmd = look.Write(p)!;
        cmd.Do();
        Assert.Equal(look, PlaceableLook.Read(p));
        Assert.Null(p.Find("OwScaleX")); // an unchanged channel adds no field
        Assert.NotNull(p.Find("OwRotateX"));
        cmd.Undo();
        Assert.Equal(PlaceableLook.None, PlaceableLook.Read(p));
        Assert.Null(p.Find("OwScale"));
        Assert.NotNull(p.Find("Bearing")); // the rest of the struct is left alone
    }

    [Fact]
    public void BackToDefaultKeepsAnExistingField()
    {
        var p = Placeable();
        (PlaceableLook.None with { RotateY = 90 }).Write(p)!.Do();
        var back = PlaceableLook.None.Write(p)!;
        back.Do();
        Assert.True(PlaceableLook.Read(p).IsNone);
        Assert.Equal(0f, BitConverter.UInt32BitsToSingle((uint)p.Find("OwRotateY")!.Value!));
    }

    [Fact]
    public void NotANumberIsRefused() =>
        Assert.Throws<FieldEditException>(() => (PlaceableLook.None with { Scale = float.NaN }).Write(Placeable()));

    [Fact]
    public void Seat()
    {
        var p = Placeable();
        Assert.False(PlaceableSeat.Read(p, Dec).Sittable);
        var seat = new PlaceableSeat(true, 0, -0.2f, 0.4f, 90, "lie");
        var cmd = seat.Write(p, Enc, Dec)!;
        cmd.Do();
        Assert.Equal(seat, PlaceableSeat.Read(p, Dec));
        var names = VarEdit.Of(p).Select(e => VarEdit.Read(e, Dec).Name).ToList();
        Assert.Contains("OW_SIT", names);
        Assert.DoesNotContain("OW_SIT_X", names); // zero: not written
        Assert.Contains("OW_SIT_ANIM", names);
        cmd.Undo();
        Assert.Empty(VarEdit.Of(p));
    }

    [Fact]
    public void DefaultsWriteOnlyTheFlag()
    {
        var p = Placeable();
        PlaceableSeat.None.Write(p, Enc, Dec); // unchecked and nothing there: nothing
        var seat = PlaceableSeat.None with { Sittable = true };
        seat.Write(p, Enc, Dec)!.Do();
        Assert.Single(VarEdit.Of(p));
        Assert.Equal(seat, PlaceableSeat.Read(p, Dec));
    }

    [Fact]
    public void UncheckingRemovesEverything()
    {
        var p = Placeable();
        var seat = new PlaceableSeat(true, 0.1f, 0.2f, 0.3f, 0, "ground");
        seat.Write(p, Enc, Dec)!.Do();
        Assert.Equal(6, VarEdit.Of(p).Count);
        var off = (seat with { Sittable = false }).Write(p, Enc, Dec)!;
        off.Do();
        Assert.Empty(VarEdit.Of(p));
        off.Undo();
        Assert.Equal(seat, PlaceableSeat.Read(p, Dec));
    }

    [Fact]
    public void SeatKeepsOtherVariables()
    {
        var p = Placeable();
        VarEdit.Set(p, "my_var", VarEdit.Int, "5", Enc, Dec, "x").Do();
        var seat = PlaceableSeat.None with { Sittable = true, Z = 1 };
        var cmd = seat.Write(p, Enc, Dec)!;
        cmd.Do();
        cmd.Undo();
        Assert.Single(VarEdit.Of(p));
    }

    [Fact]
    public void ASeatMustBeUseable()
    {
        var p = Placeable();
        p.Set("Useable", GffType.Byte, 0u);
        var cmd = (PlaceableSeat.None with { Sittable = true }).Write(p, Enc, Dec)!;
        cmd.Do();
        Assert.Equal(1u, p.Find("Useable")!.Value);
        cmd.Undo();
        Assert.Equal(0u, p.Find("Useable")!.Value); // as it was, not removed
        // Already useable: nothing but the seat variables.
        p.Set("Useable", GffType.Byte, 1u);
        var again = (PlaceableSeat.None with { Sittable = true }).Write(p, Enc, Dec)!;
        again.Do();
        again.Undo();
        Assert.Equal(1u, p.Find("Useable")!.Value);
        Assert.Empty(VarEdit.Of(p));
    }
}
