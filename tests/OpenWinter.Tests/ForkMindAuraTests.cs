using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 421 (divine mind auras): SpellDC by descriptor and FatigueIgnore, both given with OW_Grant.</summary>
public class ForkMindAuraTests
{
    const string Session = "Session";
    const int Light = 0x8000, Darkness = 0x10, Fire = 0x400;

    static (World, Creature) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        var c = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(c);
        c.Race = 6;
        c.Classes.Clear();
        c.Classes.Add(new CreatureClass { Class = 4, Level = 4 });
        CreatureRules.EnsureInit(w, c);
        for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
        c.MaxHitPoints = c.CurrentHitPoints = 1;
        CreatureRules.SyncHitPoints(w, c);
        return (w, c);
    }

    static ForkBonuses.Result Give(World w, Creature c, string source, string item, int value) =>
        ForkBonuses.Grant(w, c, source, item, "untyped", value, Session);

    static int Str(World w, Creature c) => CreatureRules.AbilityScore(w, c, NwRules.AbilityStr);

    [DataFact]
    public void SpellDcCountsOnlyForTheNamedDescriptor()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Assert.Equal(ForkBonuses.Result.Done, Give(w, c, "aura/light", "SpellDC|Descriptor:light", 1));
        Assert.Equal(1, ForkBonuses.ToSpellDc(w, c, Light));
        Assert.Equal(1, ForkBonuses.ToSpellDc(w, c, Light | Fire));
        Assert.Equal(0, ForkBonuses.ToSpellDc(w, c, Darkness));
        Assert.Equal(0, ForkBonuses.ToSpellDc(w, c, 0));
        Assert.Equal(ForkBonuses.Result.Done, Give(w, c, "aura/dark", "SpellDC|Descriptor:Darkness", 1));
        Assert.Equal(1, ForkBonuses.ToSpellDc(w, c, Darkness));
        Assert.Equal(2, ForkBonuses.ToSpellDc(w, c, Darkness | Light));     // different sources, untyped: both
        Assert.True(ForkBonuses.Revoke(w, c, "aura/light"));
        Assert.Equal(0, ForkBonuses.ToSpellDc(w, c, Light));
    }

    [DataFact]
    public void SpellDcWithoutDescriptorCountsForEverySpellAndBadNamesAreRefused()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Assert.Equal(ForkBonuses.Result.Done, Give(w, c, "a", "SpellDC", 2));
        Assert.Equal(2, ForkBonuses.ToSpellDc(w, c, 0));
        Assert.NotEqual(ForkBonuses.Result.Done, Give(w, c, "b", "SpellDC|Descriptor:Nonsense", 1));
        Assert.NotEqual(ForkBonuses.Result.Done, Give(w, c, "b", "SpellDC|Melee", 1));
    }

    [DataFact]
    public void SpellDcIsNoneUnderClassicRules()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Give(w, c, "a", "SpellDC|Descriptor:Light", 1);
        w.Module.Locals.Ints["OW_RULES_CLASSIC"] = 1;
        Assert.Equal(0, ForkBonuses.ToSpellDc(w, c, Light));
    }

    [DataFact]
    public void FatigueIgnoreKeepsTheLevelButLiftsTheHarm()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        int str = Str(w, c);
        ForkFatigue.Tire(w, c);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, c));
        Assert.Equal(str - 2, Str(w, c));
        Assert.True(ForkFatigue.BlocksCharge(w, c));
        Assert.Equal(ForkBonuses.Result.Done, Give(w, c, "aura/serenity", "FatigueIgnore", 1));
        ForkFatigue.Step(w, c);
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, c));             // still fatigued, and says so
        Assert.Equal(str, Str(w, c));
        Assert.False(ForkFatigue.BlocksCharge(w, c));
        ForkFatigue.Tire(w, c);
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Level(w, c));
        Assert.Equal(str, Str(w, c));
        Assert.Equal(0, ForkFatigue.Felt(w, c));
        Assert.True(ForkBonuses.Revoke(w, c, "aura/serenity"));                  // leaving the aura: it takes hold at once
        ForkFatigue.Step(w, c);
        Assert.Equal(str - 6, Str(w, c));
        Assert.Equal(ForkFatigue.Exhausted, ForkFatigue.Felt(w, c));
    }

    [DataFact]
    public void FatigueIgnoreAlsoLiftsARagesFatigueEffect()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        int str = Str(w, c);
        var k = EffectConstants.Of(w);
        var e = new Effect { Type = NwRules.EffectAbilityDecrease, Tag = ForkFatigue.RageFatigue, Creator = c.Id };
        e.Ints[0] = NwRules.AbilityStr; e.Ints[1] = 2;
        w.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
        Assert.Equal(str - 2, Str(w, c));
        Give(w, c, "aura/serenity", "FatigueIgnore", 1);
        Assert.Equal(str, Str(w, c));
        Assert.Equal(ForkFatigue.Fatigued, ForkFatigue.Level(w, c));
    }

    [DataFact]
    public void FatigueIgnoreAlsoLiftsThePrcFatigueSlowdown()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        var k = EffectConstants.Of(w);
        var slow = new Effect { Type = NwRules.EffectMovementSpeedDecrease, Tag = ForkFatigue.PrcFatigue, Creator = c.Id };
        slow.Ints[0] = 25;
        w.System<EffectSystem>().Apply(slow, k.Permanent, c, 0);
        Assert.Equal(0.75f, CreatureRules.MovementRateFactor(w, c), 3);
        var other = new Effect { Type = NwRules.EffectMovementSpeedDecrease, Tag = "SomethingElse", Creator = c.Id };
        other.Ints[0] = 20;
        w.System<EffectSystem>().Apply(other, k.Permanent, c, 0);
        Give(w, c, "aura/serenity", "FatigueIgnore", 1);
        Assert.Equal(0.8f, CreatureRules.MovementRateFactor(w, c), 3);                 // only the fatigue slowdown is lifted
        Assert.True(ForkBonuses.Revoke(w, c, "aura/serenity"));
        Assert.Equal(0.6f, CreatureRules.MovementRateFactor(w, c), 3);
    }

    [DataFact]
    public void IgnoreIncorporealMissFollowsGrantAndRevoke()
    {
        var (w, c) = Make(); using var _ = w.Resources;
        Assert.False(ForkBonuses.IgnoresIncorporealMiss(w, c));
        Assert.Equal(ForkBonuses.Result.Done, Give(w, c, "aura/force", "IgnoreIncorporealMiss", 1));
        Assert.True(ForkBonuses.IgnoresIncorporealMiss(w, c));
        Assert.True(ForkBonuses.Revoke(w, c, "aura/force"));
        Assert.False(ForkBonuses.IgnoresIncorporealMiss(w, c));
    }

    [DataFact]
    public void MindLinkIsManyWayAndEndsWithOneEnd()
    {
        var (w, a) = Make(); using var _ = w.Resources;
        var b = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct()); w.Register(b);
        var d = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct()); w.Register(d);
        Assert.False(ForkMindLink.Set(a, a, true));
        Assert.False(ForkMindLink.Set(a, null, true));
        Assert.True(ForkMindLink.Set(a, b, true));
        Assert.True(ForkMindLink.Set(a, d, true));
        Assert.True(ForkMindLink.Set(a, b, true));                                   // again: no duplicate
        Assert.Equal(2, ForkMindLink.Partners(w, a).Count);
        Assert.Equal(new[] { a }, ForkMindLink.Partners(w, b));
        Assert.True(ForkMindLink.Linked(b, a));
        Assert.True(ForkMindLink.Set(b, a, false));                                  // leaves the aura
        Assert.False(ForkMindLink.Linked(a, b));
        Assert.Equal(new[] { d }, ForkMindLink.Partners(w, a));
        Assert.True(ForkMindLink.Set(a, b, true));                                   // comes back
        Assert.Equal(2, ForkMindLink.Partners(w, a).Count);
    }
}
