using System.Numerics;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using OpenWinter.Game.WorldObjects;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 432 item 6: Hallow and Desecrate as a zone's turning modifier.</summary>
public class ForkZoneTurnTests
{
    [DataFact]
    public void AZoneChangesTheTurningCheckAndTheOppositeForRebuking()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Turner");
        var w = f.Server.World; var pc = session.Creature!;
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 0;
        var area = pc.Area!;
        Assert.Equal(0, ForkTurning.ZoneModifier(w, pc));
        int id = AreaZones.Create(w, area, new Vector2(pc.Position.X, pc.Position.Y), 12f, "hallow");
        Assert.True(id > 0);
        AreaZones.SetInt(area, id, ForkTurning.ZoneTurnLocal, 4);
        Assert.Equal(4, ForkTurning.ZoneModifier(w, pc));
        int small = AreaZones.Create(w, area, new Vector2(pc.Position.X, pc.Position.Y), 3f, "desecrate");
        AreaZones.SetInt(area, small, ForkTurning.ZoneTurnLocal, -4);
        Assert.Equal(0, ForkTurning.ZoneModifier(w, pc));                       // Hallow +4 and Desecrate -4 inside it
        pc.Position += new Vector3(6, 0, 0);
        Assert.Equal(4, ForkTurning.ZoneModifier(w, pc));                       // out of the small one
        pc.Position += new Vector3(30, 0, 0);
        Assert.Equal(0, ForkTurning.ZoneModifier(w, pc));                       // out of both
        pc.Position -= new Vector3(36, 0, 0);
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(0, ForkTurning.ZoneModifier(w, pc));                       // classic rules
    }
}
