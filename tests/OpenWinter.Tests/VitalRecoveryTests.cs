using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// Vital Recovery (ToB p32): recovering one or more expended maneuvers heals 3 + character level, at most once a
/// minute. The native recovery skips PRC's RecoverExpendedManeuvers, which is where PRC healed (a player found the
/// feat did nothing).
/// </summary>
public class VitalRecoveryTests
{
    const int Warblade = 236, Swordsage = 235;

    /// <summary>空资源里 feat.2da 没有行，HasFeat 永远是假；给一张够长的空表（PRC 的专长号很大）。</summary>
    internal static World World()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var text = new System.Text.StringBuilder("2DA V2.0\n\n LABEL SUCCESSOR\n");
        for (int i = 0; i <= 24100; i++) text.Append(i).Append(" **** ****\n");
        var source = new MemorySource("vital recovery feats");
        source.Set(ResKey.Of("feat", ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes(text.ToString()));
        rm.AddFirst(source);
        return new World(rm);
    }

    static Creature Initiator(int cls, bool feat)
    {
        var c = new Creature { Race = 6, CurrentHitPoints = 10, MaxHitPoints = 100, RulesInitialised = true };
        c.Classes.Add(new CreatureClass { Class = cls, Level = 8 });
        if (feat) c.Feats.Add(ManeuverRecovery.FeatVitalRecovery);
        c.Locals.Ints[$"ManeuverReadied{cls}"] = 2;
        c.Locals.Ints[$"ManeuverReadied{cls}1"] = 101;
        c.Locals.Ints[$"ManeuverReadied{cls}2"] = 102;
        return c;
    }

    static void Expend(Creature c, int cls, int spell) => PrcManeuvers.MarkExpended(c, cls, [spell]);

    [Fact]
    public void RecoveringExpendedManeuversHealsOnceAMinute()
    {
        var w = World();
        var c = Initiator(Warblade, feat: true);
        Expend(c, Warblade, 101);

        ManeuverRecovery.Apply(w, c, Warblade, 0);
        Assert.Equal(10 + 8 + 3, c.CurrentHitPoints);

        // 一分钟内再恢复不再治疗
        Expend(c, Warblade, 102);
        ManeuverRecovery.Apply(w, c, Warblade, 0);
        Assert.Equal(21, c.CurrentHitPoints);
    }

    [Fact]
    public void NothingExpendedOrNoFeatDoesNotHeal()
    {
        var w = World();
        var c = Initiator(Warblade, feat: true);
        ManeuverRecovery.Apply(w, c, Warblade, 0);
        Assert.Equal(10, c.CurrentHitPoints);

        var plain = Initiator(Warblade, feat: false);
        Expend(plain, Warblade, 101);
        ManeuverRecovery.Apply(w, plain, Warblade, 0);
        Assert.Equal(10, plain.CurrentHitPoints);
    }

    [Fact]
    public void SwordsageRecoveringOneManeuverHeals()
    {
        var w = World();
        var c = Initiator(Swordsage, feat: true);
        Expend(c, Swordsage, 102);
        ManeuverRecovery.Apply(w, c, Swordsage, 102);
        Assert.Equal(21, c.CurrentHitPoints);
    }

    /// <summary>PRC 的 RecoverPrCAbilities：进阶职业每遭遇一次的能力跟着招式恢复；原生在遭遇开始补上。</summary>
    [Fact]
    public void EncounterStartRestoresPrestigeAbilities()
    {
        var w = World();
        var c = Initiator(Warblade, feat: false);
        c.Classes.Add(new CreatureClass { Class = ManeuverRecovery.ClassJadePhoenixMage, Level = 2 });
        c.Classes.Add(new CreatureClass { Class = ManeuverRecovery.ClassEternalBlade, Level = 2 });
        c.Locals.Ints["JPM_Empowering_Strike_Expended"] = 1;
        c.Locals.Ints["ETBL_Eternal_Training_Expended"] = 1;
        c.Locals.Ints["DPST_Awaken_Stone_Dragon_Expended"] = 1;   // 不是深石哨兵：PRC 也不动

        PrcManeuvers.RefreshOnEncounterStart(w, c);

        Assert.False(c.Locals.Ints.ContainsKey("JPM_Empowering_Strike_Expended"));
        Assert.False(c.Locals.Ints.ContainsKey("ETBL_Eternal_Training_Expended"));
        Assert.True(c.Locals.Ints.ContainsKey("DPST_Awaken_Stone_Dragon_Expended"));
    }

    [Fact]
    public void WarbladeRoundRecoveryHealsOnlyWhenSomethingWasExpended()
    {
        var w = World();
        var c = Initiator(Warblade, feat: true);
        // 先没有消耗就点恢复：本轮全部灰掉，但轮末不算「恢复了已消耗的招式」
        c.Locals.Ints[ManeuverRecovery.PendingKey] = 1;
        ManeuverRecovery.EndRound(w, c);
        Assert.Equal(10, c.CurrentHitPoints);

        Expend(c, Warblade, 101);
        c.Locals.Ints[ManeuverRecovery.PendingKey] = 2;
        ManeuverRecovery.EndRound(w, c);
        Assert.Equal(21, c.CurrentHitPoints);
    }
}
