using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Adaptive Style (ToB p28): readied maneuvers can be changed at any time as a full-round action. PRC let it through in
/// its tob_*_ready scripts; the native ready request refused it in combat and during the cooldown.
/// </summary>
public class AdaptiveStyleTests
{
    const int Warblade = 236, Crusader = 234;
    const int A = 9001, B = 9002, C = 9003;           // 招式的真实效果 spell id
    const int FeatA = 5001, FeatB = 5002, FeatC = 5003;

    static World World()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var source = new MemorySource("adaptive style");
        var feat = new StringBuilder("2DA V2.0\n\n LABEL SUCCESSOR\n");
        for (int i = 0; i <= 24100; i++) feat.Append(i).Append(" **** ****\n");
        source.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.ASCII.GetBytes(feat.ToString()));
        var classes = new StringBuilder("2DA V2.0\n\n Label FeatsTable\n");
        for (int i = 0; i <= 240; i++)
            classes.Append(i).Append(i switch { Warblade => " Warblade cls_feat_warbl", Crusader => " Crusader cls_feat_crusd", _ => " **** ****" }).Append('\n');
        source.Set(ResKey.Of("classes", ResType.TwoDA), Encoding.ASCII.GetBytes(classes.ToString()));
        foreach (var t in new[] { "warbl", "crusd" })
        {
            source.Set(ResKey.Of($"cls_move_{t}", ResType.TwoDA), Encoding.ASCII.GetBytes(
                "2DA V2.0\n\n Label FeatID IPFeatID SpellID RealSpellID Level Discipline Type Prereqs\n" +
                $"0 MoveA {FeatA} -1 {A} {A} 1 1 2 0\n1 MoveB {FeatB} -1 {B} {B} 1 1 2 0\n2 MoveC {FeatC} -1 {C} {C} 1 1 2 0\n"));
            source.Set(ResKey.Of($"cls_mvkn_{t}", ResType.TwoDA), Encoding.ASCII.GetBytes(
                "2DA V2.0\n\n ManeuverKnown ManeuversReadied StancesKnown ManeuversGranted\n0 3 2 1 1\n"));
        }
        rm.AddFirst(source);
        return new World(rm);
    }

    static Creature Initiator(int cls, bool feat)
    {
        var c = new Creature { Race = 6, CurrentHitPoints = 10, MaxHitPoints = 100, RulesInitialised = true };
        c.Classes.Add(new CreatureClass { Class = cls, Level = 1 });
        c.Classes[0].KnownSpells[1].AddRange([A, B, C]);      // maneuvers are known by the book
        c.Feats.AddRange([FeatA, FeatB, FeatC]);
        if (feat) c.Feats.Add(PrcManeuvers.FeatAdaptiveStyle);
        return c;
    }

    [Fact]
    public void OnlyTheFeatAllowsChangingInCombat()
    {
        var w = World();
        Assert.True(PrcManeuvers.HasAdaptiveStyle(w, Initiator(Warblade, feat: true)));
        Assert.False(PrcManeuvers.HasAdaptiveStyle(w, Initiator(Warblade, feat: false)));
    }

    [Fact]
    public void ChangingKeepsWhatWasExpendedAndStartsNoCooldown()
    {
        var w = World();
        var c = Initiator(Warblade, feat: true);
        PrcManeuvers.ChangeReadied(w, c, Warblade, [A, B], adaptive: false);
        Assert.True(PrcManeuvers.CooldownLeft(w, c, Warblade) > 0);
        PrcManeuvers.MarkExpended(c, Warblade, [A, B]);

        c.Locals.Ints.Remove($"PRC_ManeuverReady_Until{Warblade}");
        PrcManeuvers.ChangeReadied(w, c, Warblade, [A, C], adaptive: true);
        Assert.Equal([A, C], PrcManeuvers.Readied(w, c, Warblade));
        // 留下的 A 仍是消耗；新换上的 C 可用；换招不是恢复
        Assert.Equal([A], PrcManeuvers.Expended(w, c, Warblade));
    }

    [Fact]
    public void ACrusaderInCombatIsGrantedAfresh()
    {
        var w = World();
        var c = Initiator(Crusader, feat: true);
        c.InCombat = true;
        PrcManeuvers.ChangeReadied(w, c, Crusader, [B, C], adaptive: true);
        int granted = c.Locals.Ints.GetValueOrDefault("ManeuverGranted1");
        Assert.Contains(granted, new[] { B, C });
        Assert.Equal(0, c.Locals.Ints.GetValueOrDefault("ManeuverGranted2"));
    }
}
