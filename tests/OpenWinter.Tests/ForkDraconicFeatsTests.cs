using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>F8-81: Draconic Toughness and Draconic Flight, the engine's own (Races of the Dragon), found by their feat.2da LABEL.</summary>
public class ForkDraconicFeatsTests
{
    const int HeritageGold = 3885, DraconicSkin = 3887;

    /// <summary>The game's feat.2da with the two rows added after its last row.</summary>
    static (ModuleTransitionTests.Fixture F, Creature Pc, World W, int Tough, int Fly) Setup()
    {
        var f = new ModuleTransitionTests.Fixture();
        var (session, _) = f.Join("Drake");
        var w = f.Server.World;
        var feats = w.Resources.TwoDA("feat");
        int tough = feats.RowCount, fly = tough + 1;
        var sb = new StringBuilder("2DA V2.0\n\n   ").Append(string.Join(' ', feats.Columns)).Append('\n');
        string Cell(string v) => v.Length == 0 ? "****" : v.Contains(' ') || v.Contains('"') ? "\"" + v.Replace("\"", "'") + "\"" : v;
        for (int r = 0; r < feats.RowCount; r++)
        {
            sb.Append(r);
            foreach (var c in feats.Columns) sb.Append(' ').Append(Cell(feats.Get(r, c)));
            sb.Append('\n');
        }
        foreach (var (row, label) in new[] { (tough, ForkDraconicFeats.Toughness), (fly, ForkDraconicFeats.Flight) })
        {
            sb.Append(row);
            foreach (var c in feats.Columns) sb.Append(' ').Append(c == "LABEL" ? label : "****");
            sb.Append('\n');
        }
        var source = new MemorySource("draconic");
        source.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes(sb.ToString()));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        return (f, session.Creature!, w, tough, fly);
    }

    [DataFact]
    public void ToughnessGivesTwoHitPointsPerDraconicFeat()
    {
        var (f, pc, w, tough, _) = Setup();
        using var _f = f;
        int before = CreatureRules.MaxHitPoints(w, pc);
        pc.Feats.Add(tough);
        Assert.Equal(2, ForkDraconicFeats.HitPoints(w, pc));            // itself
        pc.Feats.Add(HeritageGold);
        pc.Feats.Add(DraconicSkin);
        Assert.Equal(3, ForkDraconicFeats.Count(w, pc));
        Assert.Equal(before + 6, CreatureRules.MaxHitPoints(w, pc));    // and every later draconic feat adds 2
    }

    [DataFact]
    public void FlightLiftsForTheRestOfTheRoundAndGivesTheOwnSpeedBack()
    {
        var (f, pc, w, _, fly) = Setup();
        using var _f = f;
        var cast = new SpellCastInfo { SpellId = 58, SpellLevel = 3 };
        ForkDraconicFeats.SpellLanded(w, pc, cast);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkFlight.SpeedLocal));   // without the feat nothing
        pc.Feats.Add(fly);
        ForkDraconicFeats.SpellLanded(w, pc, new SpellCastInfo { SpellId = 58, SpellLevel = 3, CastItem = 1 });
        Assert.False(pc.Locals.Ints.ContainsKey(ForkFlight.SpeedLocal));   // nor from a wand

        ForkDraconicFeats.SpellLanded(w, pc, cast);
        Assert.Equal(30, pc.Locals.Ints[ForkFlight.SpeedLocal]);
        Assert.True(w.System<ForkDraconicFeats>().Lifting(pc.Id));
        for (int i = 0; i < 70; i++) w.Step(0.1f);
        Assert.False(pc.Locals.Ints.ContainsKey(ForkFlight.SpeedLocal));
        Assert.False(w.System<ForkDraconicFeats>().Lifting(pc.Id));

        // A slower speed of its own comes back; a faster one is left alone.
        pc.Locals.Ints[ForkFlight.SpeedLocal] = 20;
        ForkDraconicFeats.SpellLanded(w, pc, cast);
        Assert.Equal(30, pc.Locals.Ints[ForkFlight.SpeedLocal]);
        for (int i = 0; i < 70; i++) w.Step(0.1f);
        Assert.Equal(20, pc.Locals.Ints[ForkFlight.SpeedLocal]);
        pc.Locals.Ints[ForkFlight.SpeedLocal] = 90;
        ForkDraconicFeats.SpellLanded(w, pc, cast);
        Assert.False(w.System<ForkDraconicFeats>().Lifting(pc.Id));
        Assert.Equal(90, pc.Locals.Ints[ForkFlight.SpeedLocal]);
    }

    [DataFact]
    public void BothAskForADraconicHeritage()
    {
        var (f, pc, w, tough, fly) = Setup();
        using var _f = f;
        foreach (int feat in new[] { tough, fly })
        {
            Assert.Contains(ProgressionRules.FeatPrerequisiteErrors(w, pc, feat, pc.Feats.ToHashSet()), e => e.Message.EndsWith("requires a Draconic Heritage feat."));
            Assert.DoesNotContain(ProgressionRules.FeatPrerequisiteErrors(w, pc, feat, pc.Feats.Append(HeritageGold).ToHashSet()), e => e.Message.Contains("Draconic Heritage"));
        }
    }
}
