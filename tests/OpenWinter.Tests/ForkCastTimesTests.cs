using System.Numerics;
using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>fork_casttime.2da: casting times longer than a round (PHB 3.5 ch.10), kept up until the end, lost when broken off, passed at once where allowed.</summary>
public class ForkCastTimesTests
{
    const int Slow = 102, Hurried = 103;

    const string Spells = "2DA V2.0\n\nLabel ConjTime CastTime CastAnim ConjAnim Range Innate ImpactScript\n102 Slow 1500 1000 self hand P 1 ****\n103 Hurried 1500 1000 self hand P 1 ****\n";
    const string Times = "2DA V2.0\n\n  Spell Feat Seconds Skip\n0 102 **** 20 0\n1 103 **** 600 1\n2 **** 77 30 0\n";

    static (World, Creature) Setup(bool classic = false, string times = Times)
    {
        var resources = new ResMan(TestData.Paths);
        resources.AddBaseGame(includeUserOverride: false);
        var source = new MemorySource("cast times");
        source.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes(Spells));
        source.Set(ResKey.Of(ForkCastTimes.Table, ResType.TwoDA), Encoding.UTF8.GetBytes(times));
        SparseRows.Densify(source);
        resources.AddFirst(source);
        resources.ClearCaches();
        var world = new World(resources);
        if (classic) world.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        var area = new Area { ResRef = "casttime", Width = 4, Height = 4 };
        world.Register(area);
        world.Areas.Add(area);
        var caster = new Creature { MaxHitPoints = 1000, CurrentHitPoints = 1000 };
        world.AddToArea(caster, area, new Vector3(10, 10, 0), 0);
        CreatureRules.EnsureInit(world, caster);
        return (world, caster);
    }

    static void Tick(World world, float seconds)
    {
        for (int i = 0; i < (int)MathF.Round(seconds * 20); i++) world.Step(.05f);
    }

    static CastSpellAction Cast(Creature c, int spell) => new() { Spell = spell, Cheat = true, Target = c.Id };

    [DataFact]
    public void TheTableGivesTheTimeUnderTheTabletopRulesOnly()
    {
        var (w, _) = Setup();
        Assert.Equal((20f, false), ForkCastTimes.Of(w, Slow, -1));
        Assert.Equal((600f, true), ForkCastTimes.Of(w, Hurried, -1));
        Assert.Equal((30f, false), ForkCastTimes.Of(w, 5, 77));          // the feat's row, whatever spell it casts
        Assert.Equal(default, ForkCastTimes.Of(w, 5, -1));
        var (classic, _) = Setup(classic: true);
        Assert.Equal(default, ForkCastTimes.Of(classic, Slow, -1));
    }

    [DataFact]
    public void ARowWithALocalCountsOnlyWhileTheCasterHasIt()
    {
        // 接口 180: the animal companion called back after it was lost takes 24 hours.
        const string withLocal = "2DA V2.0\n\n  Spell Feat Seconds Skip Local\n0 102 **** 20 0 ****\n1 **** 199 86400 1 OW_COMPANION_LOST\n";
        var (w, c) = Setup(times: withLocal);
        Assert.Equal((20f, false), ForkCastTimes.Of(w, Slow, -1, c));            // an empty Local: as ever
        Assert.Equal(default, ForkCastTimes.Of(w, 5, 199, c));
        Assert.Equal(default, ForkCastTimes.Of(w, 5, 199));                      // no caster: never
        c.Locals.Ints["OW_COMPANION_LOST"] = 1;
        Assert.Equal((86400f, true), ForkCastTimes.Of(w, 5, 199, c));
    }

    [DataFact]
    public void TheSpellGoesOffOnlyWhenTheTimeIsUp()
    {
        var (w, c) = Setup();
        var cast = Cast(c, Slow);
        c.Actions.Add(cast);
        Tick(w, 8f);
        Assert.NotSame(cast.Info, c.LastSpell);
        Assert.True(cast.LongLeft > 0);
        Assert.InRange(c.Locals.Ints[ForkCastTimes.LocalLeft], 1, 20);
        Assert.Equal(Slow, c.Locals.Ints[ForkCastTimes.LocalSpell]);
        Tick(w, 16f);
        Assert.Same(cast.Info, c.LastSpell);
        Assert.False(c.Locals.Ints.ContainsKey(ForkCastTimes.LocalLeft));

        // The classic rules: the usual few seconds.
        var (old, oc) = Setup(classic: true);
        var quick = Cast(oc, Slow);
        oc.Actions.Add(quick);
        Tick(old, 4f);
        Assert.Same(quick.Info, oc.LastSpell);
    }

    [DataFact]
    public void BreakingOffLosesTheSpell()
    {
        var (w, c) = Setup();
        var cast = Cast(c, Slow);
        c.Actions.Add(cast);
        Tick(w, 8f);
        cast.Cancel(w, c);
        c.Actions.Remove(cast);
        Tick(w, 20f);
        Assert.NotSame(cast.Info, c.LastSpell);
        Assert.False(c.Locals.Ints.ContainsKey(ForkCastTimes.LocalLeft));
    }

    [DataFact]
    public void ASafeCastingCanBePassedAtOnce()
    {
        var (w, c) = Setup();
        var slow = Cast(c, Slow);
        c.Actions.Add(slow);
        Tick(w, 5f);
        Assert.NotNull(ForkCastTimes.SkipRefusal(w, c));               // the row does not allow it
        Assert.False(ForkCastTimes.Skip(w, c));
        Assert.True(ForkCastTimes.Skip(w, c, force: true));            // a game master's word
        Tick(w, 1f);
        Assert.Same(slow.Info, c.LastSpell);

        var cast = Cast(c, Hurried);
        c.Actions.Add(cast);
        Tick(w, 5f);
        double before = w.GameTime;
        c.InCombat = true;
        Assert.False(ForkCastTimes.Skip(w, c));
        c.InCombat = false;
        Assert.True(ForkCastTimes.Skip(w, c));
        Tick(w, 1f);
        Assert.Same(cast.Info, c.LastSpell);
        Assert.True(w.GameTime - before > 500, $"{w.GameTime - before}");

        // Asked for ahead of time.
        c.Locals.Ints[ForkCastTimes.LocalAuto] = 1;
        var auto = Cast(c, Hurried);
        c.Actions.Add(auto);
        Tick(w, 5f);
        Assert.Same(auto.Info, c.LastSpell);
    }
}
