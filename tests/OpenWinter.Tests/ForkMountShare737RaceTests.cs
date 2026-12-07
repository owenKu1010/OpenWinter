using System.Numerics;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 737: a special mount's saves and who it is together with.</summary>
public class ForkMountShare737RaceTests
{
    [DataFact]
    public void AMountSavesWithItsMastersBetterBaseAndSharesNearby()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var master = f.Join("Paladin").Item1.Creature!;
        var mount = f.Join("Horse").Item1.Creature!;
        CreatureRules.EnsureInit(w, master);
        CreatureRules.EnsureInit(w, mount);
        master.Classes[0].Level = 12;
        int own = CreatureRules.BaseSave(w, mount, NwRules.SaveWill), theirs = CreatureRules.BaseSave(w, master, NwRules.SaveWill);
        Assert.True(theirs > own);
        Assert.Null(ForkMountShare.MasterOf(w, mount));
        mount.Master = master.Id;
        mount.Locals.Strings[ForkFollowers.KindLocal] = "Mount";
        Assert.True(ForkRaceGaps.Tabletop(w));
        Assert.Equal(master, ForkMountShare.MasterOf(w, mount));
        Assert.Equal(mount, ForkMountShare.MountOf(w, master));
        Assert.Equal(theirs, CreatureRules.BaseSave(w, mount, NwRules.SaveWill));
        mount.Position = master.Position;
        Assert.True(ForkMountShare.Together(w, master, mount));
        mount.Position = master.Position + new Vector3(10, 0, 0);
        Assert.False(ForkMountShare.Together(w, master, mount));
    }
}
