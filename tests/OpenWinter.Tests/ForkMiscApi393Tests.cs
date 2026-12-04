using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using Xunit;
using Scene = OpenWinter.Tests.ForkManeuversTests.Scene;

namespace OpenWinter.Tests;

/// <summary>Request 393: the small combat, skill and misc interfaces of the fourth variant batch (E-numbers as in the effect list).</summary>
public class ForkMiscApi393Tests
{
    const int Longsword = 1;

    static void Table(Scene s, string name, string text)
    {
        var source = new MemorySource("test " + name);
        source.Set(ResKey.Of(name, ResType.TwoDA), System.Text.Encoding.ASCII.GetBytes("2DA V2.0\r\n\r\n" + text.Replace("\n", "\r\n")));
        s.W.Resources.AddFirst(source);
    }

    static void Swing(Scene s, Creature foe)
    {
        s.Combat.Dice = new ScriptedDice(1, Enumerable.Repeat(19, 80).ToArray());
        s.Fight(s.Pc, foe);
        for (int i = 0; i < 80 && foe.CurrentHitPoints == foe.MaxHitPoints; i++) s.F.Server.Tick(.1f);
        Assert.True(foe.CurrentHitPoints < foe.MaxHitPoints);
    }

    // ------------------------------------------------------------------ E59

    [DataFact]
    public void AFeatPutsAConditionOnATargetThatFailsTheSave()
    {
        using var s = new Scene();
        Table(s, "fork_onhit", "   Feat Effect Save SaveType DC Rounds Chance Melee\n0  9500 NAUSEATED 1 0 99 2 **** ****\n1  9501 SHAKEN 3 0 0 3 **** ****\n");
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        var foe = s.Foe(1.2f, 0);
        s.Pc.Feats.Add(9500);                                                              // Fortitude against DC 99: fails
        s.Pc.Feats.Add(9501);                                                              // Will against DC 0: passes
        Swing(s, foe);
        Assert.Contains(foe.Effects, e => e.Tag == CombatSystem.NauseatedTag);
        Assert.DoesNotContain(foe.Effects, e => e.Tag == ForkClassRules.ShakenTag);
    }

    [DataFact]
    public void AConditionFromAFeatIsNotPutOnUnderTheClassicRules()
    {
        using var s = new Scene();
        s.Classic();
        Table(s, "fork_onhit", "   Feat Effect Save SaveType DC Rounds Chance Melee\n0  9500 NAUSEATED 1 0 99 2 **** ****\n");
        s.Give(s.Pc, EquipSlot.RightHand, s.Make(Longsword));
        s.Pc.Abilities[NwRules.AbilityStr] = 30;
        var foe = s.Foe(1.2f, 0);
        s.Pc.Feats.Add(9500);
        Swing(s, foe);
        Assert.DoesNotContain(foe.Effects, e => e.Tag == CombatSystem.NauseatedTag);
    }
}
