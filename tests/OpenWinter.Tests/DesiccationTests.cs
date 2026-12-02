using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Desiccation damage (Sandstorm) and the creature's own subtypes, for hydrate and the like.</summary>
public class DesiccationTests
{
    [DataFact]
    public void DesiccationIsKeptApartAndOnlyItIsCured()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Dry");
        var pc = session.Creature!;
        pc.MaxHitPoints = pc.CurrentHitPoints = 50;

        Assert.Equal(10, ForkDesiccation.Deal(w, pc, pc.Id, 10));
        Assert.Equal(40, pc.CurrentHitPoints);
        Assert.Equal(10, ForkDesiccation.Of(w, pc));

        // Other damage is not desiccation: curing it gives back only the dried-out part.
        HitPoints.Damage(w, pc, pc.Id, 5, 8);
        Assert.Equal(35, pc.CurrentHitPoints);
        Assert.Equal(4, ForkDesiccation.Cure(w, pc, 4));
        Assert.Equal(6, ForkDesiccation.Of(w, pc));
        Assert.Equal(6, ForkDesiccation.Cure(w, pc, 100));
        Assert.Equal(45, pc.CurrentHitPoints);
        Assert.Equal(0, ForkDesiccation.Of(w, pc));
        Assert.False(pc.Locals.Ints.ContainsKey(ForkDesiccation.Local));

        // Ordinary healing heals desiccation too: the ledger never keeps more than what is missing.
        ForkDesiccation.Deal(w, pc, pc.Id, 8);
        HitPoints.Heal(w, pc, 100);
        Assert.Equal(0, ForkDesiccation.Of(w, pc));
        Assert.Equal(0, ForkDesiccation.Cure(w, pc, 10));
    }

    [DataFact]
    public void ACreatureNamesItsOwnSubtypes()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (session, _) = f.Join("Salamander");
        var pc = session.Creature!;
        Assert.False(ForkRaceGaps.HasSubtype(w, pc, "Fire"));
        pc.Locals.Strings[ForkRaceGaps.SubtypeLocal] = "Cold; fire";
        Assert.True(ForkRaceGaps.HasSubtype(w, pc, "Fire"));
        Assert.True(ForkRaceGaps.HasSubtype(w, pc, "cold"));
        Assert.False(ForkRaceGaps.HasSubtype(w, pc, "Water"));
        Assert.False(ForkRaceGaps.HasSubtype(w, pc, ""));
    }

    [DataFact]
    public void HeadsAndBluffsSeenThrough()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var (s1, _) = f.Join("Kensai");
        var (s2, _) = f.Join("Mark");
        var me = s1.Creature!; var you = s2.Creature!;
        Assert.True(ForkRaceGaps.HasHead(w, you));
        you.Locals.Ints[ForkRaceGaps.NoHeadLocal] = 1;
        Assert.False(ForkRaceGaps.HasHead(w, you));
        you.Locals.Ints[ForkRaceGaps.NoHeadLocal] = -1;
        Assert.True(ForkRaceGaps.HasHead(w, you));

        var dice = ForkLies.Dice;
        try
        {
            int i = 0;
            ForkLies.Dice = () => i++ % 2 == 0 ? 1 : 20;                // the liar rolls 1, the listener 20
            Assert.False(ForkLies.Bluff(w, me, you));
            Assert.True(ForkLies.Doubts(me, you));
            Assert.False(ForkLies.Doubts(you, me));
            ForkLies.SawThrough(me, you);                               // kept once
            Assert.Equal($";{you.Id};", me.Locals.Strings[ForkLies.SeenLocal]);
            ForkLies.Trust(me, you);
            Assert.False(ForkLies.Doubts(me, you));
            Assert.False(me.Locals.Strings.ContainsKey(ForkLies.SeenLocal));
            ForkLies.Dice = () => i++ % 2 == 0 ? 20 : 1;
            Assert.True(ForkLies.Bluff(w, me, you));
            Assert.False(ForkLies.Doubts(me, you));
        }
        finally { ForkLies.Dice = dice; }
    }
}
