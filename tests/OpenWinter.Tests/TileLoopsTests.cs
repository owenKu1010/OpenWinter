using System.Numerics;
using OpenWinter.Client.Views.WorldFx.Logic;
using OpenWinter.Content;
using Xunit;

namespace OpenWinter.Tests;

public class TileLoopsTests
{
    static ModelData Tile()
    {
        var m = new ModelData();
        m.Parts.Add(new ModelPart { Name = "root", Parent = -1 });
        m.Parts.Add(new ModelPart { Name = "sign", Parent = 0 });
        m.Parts.Add(new ModelPart { Name = "letter", Parent = 1 });
        m.Parts.Add(new ModelPart { Name = "shutter", Parent = 0 });
        m.Parts.Add(new ModelPart { Name = "still", Parent = 0 });
        ModelAnimation Turn(string name, string part)
        {
            var a = new ModelAnimation { Name = name, Length = 2 };
            a.Tracks[part] = new AnimationTrack { RotationTimes = [0, 1], Rotations = [Quaternion.Identity, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1)] };
            // A key repeated is a pose.
            a.Tracks["still"] = new AnimationTrack { PositionTimes = [0, 1], Positions = [Vector3.One, Vector3.One] };
            return a;
        }
        m.Animations["animloop01"] = Turn("animloop01", "sign");
        m.Animations["animloop02"] = Turn("animloop02", "shutter");
        return m;
    }

    [Theory]
    [InlineData(0, new int[0])]
    [InlineData(1, new[] { 1, 2 })]          // the sign, and what hangs from it
    [InlineData(2, new[] { 3 })]
    [InlineData(7, new[] { 1, 2, 3 })]
    public void OnlyTheLoopsTheTileHasOnMove(int loops, int[] moving)
    {
        var (play, parts) = TileLoops.Of(Tile(), loops);
        Assert.Equal(moving, parts.OrderBy(i => i));
        Assert.Equal(System.Numerics.BitOperations.PopCount((uint)(loops & 3)), play.Count);
    }
}
