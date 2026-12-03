using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Players;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 287: one observer that can't perceive one creature by any sense (XPH cloud mind).</summary>
public class ForkUnawareTests
{
    [DataTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheMarkedObserverLosesTheCreatureAndNobodyElseDoes(bool classic)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.Register(w.Module);
        if (classic) w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        var area = new Area(); w.Register(area); w.Areas.Add(area);
        Creature Add(float x)
        {
            var c = new Creature { RulesInitialised = true, CurrentHitPoints = 50, MaxHitPoints = 50, Race = 6, Faction = 1 };
            Array.Fill(c.Abilities, 10);
            w.AddToArea(c, area, new Vector3(x, 0, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        var observer = Add(0);
        var hider = Add(2);
        var other = Add(4);
        observer.Locals.Ints[PerceptionSystem.BlindsenseLocal] = 60;   // no sense gets through
        var perception = w.System<PerceptionSystem>();
        perception.Update(observer);
        perception.Update(hider);
        perception.Update(other);
        Assert.Contains(hider.Id, observer.Society.Seen);
        Assert.Contains(hider.Id, observer.Society.Heard);

        var k = EffectConstants.Of(w);
        var mark = new Effect { Type = k.VisualEffect, SubType = k.Magical };
        var unaware = ForkUnaware.Mark(mark, hider.Id);
        Assert.Equal(GameObject.InvalidId, mark.UnawareOf);                    // a copy
        w.System<EffectSystem>().Apply(unaware, k.Permanent, observer, 0);
        Assert.DoesNotContain(hider.Id, observer.Society.Seen);                // dropped at once
        Assert.DoesNotContain(hider.Id, observer.Society.Heard);
        Assert.DoesNotContain(hider.Id, observer.Society.Listed);

        perception.Update(observer);
        perception.Update(hider);
        perception.Update(other);
        Assert.DoesNotContain(hider.Id, observer.Society.Seen);
        Assert.DoesNotContain(hider.Id, observer.Society.Heard);
        Assert.Contains(other.Id, observer.Society.Seen);
        Assert.Contains(hider.Id, other.Society.Seen);
        Assert.Contains(observer.Id, hider.Society.Seen);
        Assert.False(CombatVision.CanSee(w, observer, hider));
        Assert.True(CombatVision.CanSee(w, hider, observer));
        Assert.True(CombatVision.CanSee(w, other, hider));
        hider.Master = observer.Id;                                            // not even its own companion
        Assert.False(w.System<SkillSystem>().AlwaysPerceives(observer, hider));
        Assert.True(w.System<SkillSystem>().AlwaysPerceives(hider, observer));
        hider.Master = GameObject.InvalidId;

        var back = NativeEffects.Read(w, NativeEffects.Write(w, unaware), out _);   // kept in a save
        Assert.Equal(hider.Id, back!.UnawareOf);

        foreach (var e in observer.Effects.Where(e => e.UnawareOf == hider.Id).ToList()) w.System<EffectSystem>().RemoveOnly(observer, e);
        perception.Update(observer);
        Assert.Contains(hider.Id, observer.Society.Seen);
        Assert.False(ForkUnaware.Of(observer, hider));
    }
}
