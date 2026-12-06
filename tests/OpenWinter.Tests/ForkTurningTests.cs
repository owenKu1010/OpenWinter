using System.Numerics;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Players;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Turning and rebuking undead by the book (PH p.159), done by the engine under the tabletop rules.</summary>
public class ForkTurningTests
{
    const int Cleric = 2, Undead = 24;

    sealed class Mid : IDice { public int Roll(int sides) => (sides + 1) / 2; }   // d20 10, d6 3

    sealed class Scene : IDisposable
    {
        public readonly ModuleTransitionTests.Fixture F = new();
        public readonly World W;
        public readonly Creature Pc;

        public Scene(int goodEvil, int level = 6)
        {
            var (session, _) = F.Join("Cleric");
            W = F.Server.World;
            Pc = session.Creature!;
            Pc.Classes.Clear();
            Pc.Classes.Add(new CreatureClass { Class = Cleric, Level = level });
            Pc.Abilities[NwRules.AbilityCha] = 10;
            Pc.GoodEvil = (byte)goodEvil;
            W.System<CombatSystem>().Dice = new Mid();
        }

        public Creature Dead(float x, int hd)
        {
            var c = W.Creatures.FromTemplate(new GffStruct());
            W.Register(c);
            c.MaxHitPoints = c.CurrentHitPoints = 50;
            c.Race = Undead;
            c.Classes.Clear();
            c.Classes.Add(new CreatureClass { Class = 0, Level = hd });
            W.AddToArea(c, Pc.Area!, Pc.Position + new Vector3(x, 0, 0), 0, exact: true);
            W.Factions.SetPersonal(c, Pc, 0); W.Factions.SetPersonal(Pc, c, 0);
            return c;
        }

        public void Turn() => W.System<ForkTurning>().Turn(Pc);

        public void Dispose() => F.Dispose();
    }

    static bool Has(Creature c, string tag) => c.Effects.Any(e => e.Tag == tag);

    [Theory]
    [InlineData(0, 2)]
    [InlineData(3, 3)]
    [InlineData(9, 5)]
    [InlineData(12, 6)]
    [InlineData(13, 7)]
    [InlineData(21, 9)]
    [InlineData(30, 10)]
    public void TheTableGivesTheMostHitDice(int check, int max) => Assert.Equal(max, ForkTurning.MaxHitDice(6, check));

    [DataFact]
    public void AGoodClericDestroysTheWeakAndTurnsTheRestWithinSixtyFeet()
    {
        using var s = new Scene(goodEvil: 100);
        // Check 10 → up to 6 HD; damage 3 + 3 + 6 = 12 HD in all.
        var weak = s.Dead(4, 3);
        var strong = s.Dead(6, 5);
        var far = s.Dead(25, 1);
        var tooStrong = s.Dead(5, 7);
        s.Turn();
        Assert.True(weak.IsDead || weak.IsDestroyed);
        Assert.True(Has(strong, ForkTurning.TurnedTag));
        Assert.False(Has(far, ForkTurning.TurnedTag) || far.IsDead);
        Assert.False(Has(tooStrong, ForkTurning.TurnedTag) || tooStrong.IsDead);
    }

    [DataFact]
    public void TheTurnerSteppingCloserWithinTenFeetEndsIt()
    {
        using var s = new Scene(goodEvil: 100);
        var zombie = s.Dead(2.5f, 5);
        s.Turn();
        Assert.True(Has(zombie, ForkTurning.TurnedTag));
        var turning = s.W.System<ForkTurning>();
        turning.Step(1);                                                    // standing there is fine
        Assert.True(Has(zombie, ForkTurning.TurnedTag));
        s.Pc.Position += new Vector3(1, 0, 0);
        turning.Step(1);
        Assert.False(Has(zombie, ForkTurning.TurnedTag));
    }

    [DataFact]
    public void AnEvilClericCommandsTheWeakAndTheRestCowerWithoutDexterity()
    {
        using var s = new Scene(goodEvil: 0);
        var weak = s.Dead(4, 3);
        var strong = s.Dead(6, 5);
        s.Turn();
        Assert.True(Has(weak, ForkTurning.CommandTag));
        Assert.True(Has(strong, ForkTurning.CowerTag));
        Assert.True(ForkTurning.Cowering(strong));
        Assert.True(new CreatureCombatRules(s.W).DeniedDex(strong, false, false));
    }

    [DataFact]
    public void ANeutralClericChoosesOnceAndKeepsTheUse()
    {
        using var s = new Scene(goodEvil: 50);
        var zombie = s.Dead(5, 5);
        if (!s.Pc.Feats.Contains(NwRules.FeatTurnUndead)) s.Pc.Feats.Add(NwRules.FeatTurnUndead);
        CreatureRules.AdjustFeatUses(s.W, s.Pc, NwRules.FeatTurnUndead, -1);   // the use the feat just spent
        int uses = CreatureRules.RemainingFeatUses(s.W, s.Pc, NwRules.FeatTurnUndead);
        s.Turn();
        Assert.False(Has(zombie, ForkTurning.TurnedTag));
        Assert.Equal(uses + 1, CreatureRules.RemainingFeatUses(s.W, s.Pc, NwRules.FeatTurnUndead));
        var nui = s.W.System<NuiService>();
        nui.HandleEvent(s.Pc, nui.Find(s.Pc, ForkTurning.WindowId)!.Token, "click", $"rebuke_{s.Pc.Id}", -1, null);
        Assert.Equal(1, s.Pc.Locals.Ints[ForkTurning.RebukesLocal]);
        s.Turn();
        Assert.True(Has(zombie, ForkTurning.CowerTag));
    }

    [DataFact]
    public void ClassicRulesAndPrcTurnersKeepTheScript()
    {
        using var s = new Scene(goodEvil: 100);
        var info = new SpellCastInfo { FeatId = NwRules.FeatTurnUndead };
        Assert.True(ForkTurning.Handles(s.W, s.Pc, info));
        s.Pc.Classes.Add(new CreatureClass { Class = 187, Level = 1 });     // dread necromancer
        Assert.False(ForkTurning.Handles(s.W, s.Pc, info));
        s.Pc.Classes.RemoveAt(1);
        s.W.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.False(ForkTurning.Handles(s.W, s.Pc, info));
    }

    [DataFact]
    public void AFeatCanMakeATurnerReachAnotherKindOfCreature()
    {
        using var s = new Scene(goodEvil: 100);
        const int Vermin = 22;
        var source = new MemorySource("turn kinds");
        source.Set(ResKey.Of(ForkTurning.KindTable, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\n\n   Feat Race Only\n0  9508 22 0\n".Replace("\n", "\r\n")));
        s.W.Resources.AddFirst(source);
        s.W.Resources.ClearCaches();
        var spider = s.Dead(4, 3);
        spider.Race = Vermin;
        var zombie = s.Dead(5, 3);
        s.Turn();
        Assert.False(spider.IsDead || Has(spider, ForkTurning.TurnedTag));                 // without the feat, only undead
        Assert.True(zombie.IsDead || zombie.IsDestroyed || Has(zombie, ForkTurning.TurnedTag));

        using var t = new Scene(goodEvil: 100);
        t.W.Resources.AddFirst(source);
        t.W.Resources.ClearCaches();
        var vermin = t.Dead(4, 3);
        vermin.Race = Vermin;
        var undead = t.Dead(5, 3);
        t.Pc.Feats.Add(9508);
        t.Turn();
        Assert.True(vermin.IsDead || vermin.IsDestroyed || Has(vermin, ForkTurning.TurnedTag));   // now it reaches vermin too
        Assert.True(undead.IsDead || undead.IsDestroyed || Has(undead, ForkTurning.TurnedTag));
    }

    static void Table(Scene s, string name, string text)
    {
        var source = new MemorySource(name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(("2DA V2.0\n\n" + text).Replace("\n", "\r\n")));
        s.W.Resources.AddFirst(source);
        s.W.Resources.ClearCaches();
    }

    [DataFact]
    public void UndeadTurnedAtTwiceTheLevelFleeAndOnlyDieCornered()
    {
        using var s = new Scene(goodEvil: 100);
        Table(s, ForkTurning.KindTable, "   Feat Race Only Flee\n0  9600 24 0 1\n");
        var plain = s.Dead(4, 3);
        s.Pc.Feats.Add(9600);
        var flee = s.Dead(5, 3);
        Assert.True(ForkTurning.Flees(s.W, s.Pc, flee));
        s.Turn();
        Assert.False(flee.IsDead || flee.IsDestroyed);
        Assert.True(Has(flee, ForkTurning.TurnedTag));
        Assert.True(Has(plain, ForkTurning.TurnedTag));
        var step = s.W.System<ForkTurning>();
        flee.Position += new Vector3(3, 0, 0);
        step.Step(0.5f);                                                                    // seen running
        flee.Position += new Vector3(3, 0, 0);
        step.Step(0.5f);
        Assert.False(flee.IsDead || flee.IsDestroyed || flee.CurrentHitPoints <= 0);
        step.Step(0.5f);                                                                    // and now it has stopped: cornered
        Assert.True(flee.IsDead || flee.IsDestroyed || flee.CurrentHitPoints <= 0);
    }

    [DataFact]
    public void UndeadTurnResistanceComesFromTheTable()
    {
        using var s = new Scene(goodEvil: 100);
        var z = s.Dead(4, 3);
        Assert.Equal(3, ForkTurning.HitDice(s.W, z));
        Table(s, ForkTurning.ResistTable, "   Race Feat Local Bonus Wis\n0  24 **** **** 1 0\n1  24 **** OW_LORD 1 1\n");
        Assert.Equal(4, ForkTurning.HitDice(s.W, z));                                       // all undead +1
        z.Abilities[NwRules.AbilityWis] = 18;
        z.Locals.Ints["OW_LORD"] = 1;
        Assert.Equal(3 + 1 + 4, ForkTurning.HitDice(s.W, z));                               // a lord: +1 more or the Wisdom modifier (+4)
        s.Turn();                                                                           // 3 HD would have been destroyed; 8 is out of reach
        Assert.False(z.IsDead || z.IsDestroyed || Has(z, ForkTurning.TurnedTag));
    }

    [DataFact]
    public void ARavenloftClericWhoTurnedNothingRerollsTheOtherWayAndFacesAPowersCheck()
    {
        using var s = new Scene(goodEvil: 100);
        Table(s, ForkTurning.KindTable, "   Feat Race Only Flee Retry\n0  9600 **** 0 **** 1\n");
        var strong = s.Dead(5, 20);                                                          // far beyond what a 6th-level cleric turns
        s.Turn();
        Assert.Equal(0, s.Pc.Locals.Ints.GetValueOrDefault(ForkTurning.PowersChecksLocal));  // no Retry feat: nothing more happens
        s.Pc.Feats.Add(9600);
        Assert.True(ForkTurning.CanRetry(s.W, s.Pc));
        s.Turn();
        Assert.Equal(1, s.Pc.Locals.Ints.GetValueOrDefault(ForkTurning.PowersChecksLocal));
        Assert.False(Has(strong, ForkTurning.TurnedTag));
        Table(s, ForkTurning.KindTable, "   Feat Race Only Flee Retry\n0  9600 **** 0 **** 6\n");   // a paladin-only row: this cleric does not reroll
        Assert.False(ForkTurning.CanRetry(s.W, s.Pc));
        Table(s, ForkTurning.KindTable, "   Feat Race Only Flee Retry\n0  9600 **** 0 **** 6,2\n");
        Assert.True(ForkTurning.CanRetry(s.W, s.Pc));
    }

    [DataTheory]
    [InlineData(100, 20)]   // good: double
    [InlineData(50, 20)]    // neutral: double
    [InlineData(0, 10)]     // evil: as stated
    public void AGoodOrNeutralRavenloftClericFailsOtherDubiousPowersChecksAtDoubleTheChance(int goodEvil, int chance)
    {
        using var s = new Scene(goodEvil: goodEvil);
        Table(s, ForkTurning.KindTable, "   Feat Race Only Flee Retry\n0  9600 **** 0 **** 1\n");
        Assert.Equal(10, ForkTurning.PowersChance(s.W, s.Pc, 10));                           // no Retry feat: not one of them
        s.Pc.Feats.Add(9600);
        Assert.Equal(chance, ForkTurning.PowersChance(s.W, s.Pc, 10));
        Assert.Equal(chance == 20 ? 100 : 80, ForkTurning.PowersChance(s.W, s.Pc, 80));      // never above 100 %
        Assert.Equal(0, ForkTurning.PowersChance(s.W, s.Pc, 0));
        Assert.True(ForkTurning.PowersCheckFor(s.W, s.Pc, 100));                             // certain failure: counted and failed
        Assert.Equal(1, s.Pc.Locals.Ints.GetValueOrDefault(ForkTurning.PowersChecksLocal));
        Assert.Equal(1, s.Pc.Locals.Ints.GetValueOrDefault(ForkTurning.PowersFailsLocal));
        s.W.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, ForkTurning.PowersChance(s.W, s.Pc, 10));                            // classic rules: no powers checks
        Assert.False(ForkTurning.PowersCheckFor(s.W, s.Pc, 100));
    }
}
