using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting.Functions;
using OpenWinter.Game.Society;
using OpenWinter.Net;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>The AI for maneuvers and powers (a fork addition).</summary>
public class ForkAbilityAiTests
{
    [Fact]
    public void AnAugmentationThePlayerSetStays()
    {
        var c = new Creature();
        ForkAbilityAi.Augment(c, 6);
        Assert.Equal(6, c.Locals.Ints[ForkPsionics.LocalAugment]);
        ForkAbilityAi.Augment(c, 2);
        Assert.Equal(2, c.Locals.Ints[ForkPsionics.LocalAugment]);
        ForkPsionics.SetAugment(c, 4);
        ForkAbilityAi.Augment(c, 9);
        Assert.Equal(4, c.Locals.Ints[ForkPsionics.LocalAugment]);
    }

    // ---------------------------------------------------------------- maneuvers, on made-up tables

    const int Swordsage = 235, Warblade = 236;
    const int Stance = 9000, Low = 9001, High = 9002, Guard = 9003;

    static World Tables()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var source = new MemorySource("ability ai");
        var feat = new StringBuilder("2DA V2.0\n\n LABEL SUCCESSOR\n");
        for (int i = 0; i <= 5003; i++) feat.Append(i).Append(" **** ****\n");
        source.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.ASCII.GetBytes(feat.ToString()));
        var classes = new StringBuilder("2DA V2.0\n\n Label FeatsTable\n");
        for (int i = 0; i <= 240; i++)
            classes.Append(i).Append(i switch { Warblade => " Warblade cls_feat_warbl", Swordsage => " Swordsage cls_feat_swd", _ => " **** ****" }).Append('\n');
        source.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.ASCII.GetBytes(classes.ToString()));
        foreach (var t in new[] { "warbl", "swd" })
        {
            source.Set(ResKey.Of($"cls_move_{t}", ResType.TwoDA), Encoding.ASCII.GetBytes(
                "2DA V2.0\n\n Label FeatID IPFeatID SpellID RealSpellID Level Discipline Type Prereqs\n" +
                $"0 Stance 5000 -1 {Stance} {Stance} 1 1 1 0\n1 Low 5001 -1 {Low} {Low} 1 1 2 0\n" +
                $"2 High 5002 -1 {High} {High} 2 1 2 0\n3 Guard 5003 -1 {Guard} {Guard} 1 1 3 0\n"));
            source.Set(ResKey.Of($"cls_mvkn_{t}", ResType.TwoDA), Encoding.ASCII.GetBytes(
                "2DA V2.0\n\n ManeuverKnown ManeuversReadied StancesKnown ManeuversGranted\n0 4 3 1 0\n"));
        }
        rm.AddFirst(source);
        return new World(rm);
    }

    static Creature Initiator(World w, int cls)
    {
        var c = new Creature { Race = 6, CurrentHitPoints = 100, MaxHitPoints = 100, RulesInitialised = true };
        c.Classes.Add(new CreatureClass { Class = cls, Level = 1 });
        c.Classes[0].KnownSpells[1].AddRange([Stance, Low, High, Guard]);
        c.Feats.AddRange([5000, 5001, 5002, 5003]);
        var area = new Area { ResRef = "ai_tob", Tag = "ai_tob", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        w.Register(c);
        w.AddToArea(c, area, new Vector3(10, 10, 0), 0, exact: true);
        var foe = new Creature { CurrentHitPoints = 20, MaxHitPoints = 20 };
        w.Register(foe);
        w.AddToArea(foe, area, new Vector3(12, 10, 0), 0, exact: true);
        w.Factions.SetPersonal(c, foe, 0);
        w.Factions.SetPersonal(foe, c, 0);
        c.InCombat = true;
        return c;
    }

    [Fact]
    public void TheHighestStrikesAreReadiedWithAPlaceForACounter()
    {
        var w = Tables();
        var c = Initiator(w, Warblade);
        ForkAbilityAi.ReadyFor(w, c, Warblade);
        Assert.Equal([High, Low, Guard], PrcManeuvers.Readied(w, c, Warblade));
    }

    static int Ordered(World w, Creature c)
    {
        c.Actions.Clear();
        Assert.True(ForkAbilityAi.Maneuver(w, c));
        return Assert.IsType<UseFeatAction>(Assert.Single(c.Actions)).Feat;
    }

    [Fact]
    public void AStanceThenTheHighestStrikeThenWhatIsLeftThenRecovery()
    {
        var w = Tables();
        var c = Initiator(w, Swordsage);
        Assert.Equal(5000, Ordered(w, c));
        c.Locals.Ints["TOBStanceOne"] = Stance;
        Assert.Equal(5002, Ordered(w, c));
        PrcManeuvers.MarkExpended(c, Swordsage, [High]);
        Assert.Equal(5001, Ordered(w, c));
        // Hurt with an enemy at hand: the counter first.
        c.CurrentHitPoints = 20;
        Assert.Equal(5003, Ordered(w, c));
        c.CurrentHitPoints = 100;
        PrcManeuvers.MarkExpended(c, Swordsage, [Low, Guard]);
        c.Actions.Clear();
        Assert.True(ForkAbilityAi.Maneuver(w, c));
        var meditation = Assert.IsType<ManeuverMeditationAction>(Assert.Single(c.Actions));
        Assert.Equal(High, meditation.Spell);
        Assert.False(ForkAbilityAi.Ready(w, c));
    }

    sealed class NullConnection : IConnection
    {
        public int Id => 0;
        public bool IsConnected => true;
        public void Send(byte[] message, bool reliable = true) { }
        public bool TryReceive(out byte[] message) { message = Array.Empty<byte>(); return false; }
        public void Disconnect() { }
    }

    static (World, Creature Pc, Creature Ally, Creature Foe) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        w.Factions.Load(rm);
        var area = new Area { ResRef = "ai_test", Tag = "ai_test", Width = 4, Height = 4 };
        w.Register(area);
        w.Areas.Add(area);
        Creature Add(int faction, float x)
        {
            var c = new Creature { Faction = faction, CurrentHitPoints = 20, MaxHitPoints = 20 };
            w.AddToArea(c, area, new Vector3(x, 10, 0), 0);
            return c;
        }
        var pc = Add(FactionTable.PlayerFaction, 10);
        pc.Player = new PlayerSession { Connection = new NullConnection(), PlayerName = "pc" };
        var ally = Add(FactionTable.PlayerFaction, 12);
        AssociateService.Add(w, pc, ally, AssociateService.Henchman);
        var foe = Add(w.Factions.StandardFaction(0), 14);
        return (w, pc, ally, foe);
    }

    [DataFact]
    public void ItServesWhatAPlayersSideOwnsThroughAnyMaster()
    {
        var (w, pc, ally, foe) = Make();
        Assert.True(ForkAbilityAi.Serves(w, ally));
        Assert.False(ForkAbilityAi.Serves(w, pc));
        Assert.False(ForkAbilityAi.Serves(w, foe));
        AssociateService.Add(w, ally, foe, AssociateService.Familiar);
        Assert.True(ForkAbilityAi.Serves(w, foe));
        ally.InCombat = false;
        Assert.False(ForkAbilityAi.Ready(w, ally));
        ally.InCombat = true;
        Assert.True(ForkAbilityAi.Ready(w, ally));
        Assert.False(ForkAbilityAi.On(w));
    }

    [DataFact]
    public void AHurtMasterIsHealedElseTheNearestEnemyIsStruckWithTheBestItCanPayFor()
    {
        var (w, pc, ally, foe) = Make();
        const int magicMissile = 107, fireball = 58, cureLight = 32;
        var powers = new[] { (1, magicMissile, 1), (1, fireball, 3), (1, cureLight, 1) };
        var strike = ForkAbilityAi.ChoosePower(w, ally, powers, 10);
        Assert.Equal((1, fireball, foe), strike);
        // Three points do not pay for a third-level power (five).
        Assert.Equal((1, magicMissile, foe), ForkAbilityAi.ChoosePower(w, ally, powers, 3));
        pc.CurrentHitPoints = 5;
        Assert.Equal((1, cureLight, pc), ForkAbilityAi.ChoosePower(w, ally, powers, 10));
        Assert.Null(ForkAbilityAi.ChoosePower(w, ally, powers, 0));
    }
}
