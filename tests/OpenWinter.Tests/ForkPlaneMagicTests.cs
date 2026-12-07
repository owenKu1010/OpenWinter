using System.Numerics;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Skills;
using Xunit;
using Outcome = OpenWinter.Game.Rules.ForkPlaneMagic.Outcome;

namespace OpenWinter.Tests;

/// <summary>A plane's magic traits on spells cast there (DMG 3.5 p.149–150).</summary>
public class ForkPlaneMagicTests
{
    const int Fireball = 58;   // evocation, level 3

    static (World W, ForkPlaneMagic Magic) Make()
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        var magic = w.System<ForkPlaneSystem>().Magic;
        magic.Dice = _ => 1;
        return (w, magic);
    }

    static Creature In(World w, string plane, params (string Column, string Value)[] own)
    {
        var a = new Area { ResRef = "a" + w.Areas.Count };
        a.Locals.Strings["OW_PLANE"] = plane;
        foreach (var (column, value) in own) a.Locals.Strings["OW_PLANE_" + column.ToUpperInvariant()] = value;
        w.Register(a);
        w.Areas.Add(a);
        var c = new Creature();
        c.BaseHitPoints = c.MaxHitPoints = c.CurrentHitPoints = 50;
        w.Register(c);
        w.AddToArea(c, a, new Vector3(1, 1, 0), 0);
        return c;
    }

    static SpellCastInfo Cast(int level = 3, int cl = 5) => new() { SpellId = Fireball, SpellLevel = level, CasterLevel = cl, Target = 12345 };

    [DataFact]
    public void ListsNameSpellsBySchoolLevelOrAll()
    {
        var (w, magic) = Make();
        Assert.True(magic.Names("evocation", Fireball, 3, null));
        Assert.True(magic.Names("light; all", Fireball, 3, null));
        Assert.False(magic.Names("necromancy;level-2", Fireball, 3, null));
        Assert.True(magic.Names("level-3", Fireball, 3, null));
    }

    [DataFact]
    public void EnhancedPlanesGiveTheirMetamagicFree()
    {
        var (w, magic) = Make();
        var c = In(w, "material", ("Enhanced", "evocation"), ("EnhancedAs", "maximize;enlarge"));
        Assert.Equal(NwRules.MetaMaximize | ForkMetaMagic.Enlarge, magic.Enhancement(c, Fireball, 3));
        Assert.Equal(0, magic.Enhancement(In(w, "material", ("Enhanced", "necromancy"), ("EnhancedAs", "maximize")), Fireball, 3));
        Assert.Equal(NwRules.MetaQuicken, magic.Enhancement(In(w, "astral"), Fireball, 3));   // the Astral: all spells quickened
    }

    [DataFact]
    public void DeadLimitedAndImpededMagicStopTheSpell()
    {
        var (w, magic) = Make();
        Assert.Equal(Outcome.Lost, magic.Check(In(w, "material", ("Magic", "dead")), Cast(), false));
        var limited = In(w, "outlands", ("Allowed", "level-2"));
        Assert.Equal(Outcome.Lost, magic.Check(limited, Cast(3), false));
        Assert.Equal(Outcome.Go, magic.Check(limited, Cast(1), false));
        Assert.Equal(Outcome.Go, magic.Check(In(w, "outlands"), Cast(), false));          // limited, but nothing named
        Assert.Equal(Outcome.Lost, magic.Check(In(w, "material", ("Impeded", "evocation")), Cast(), false));   // Spellcraft DC 23 with no ranks
        Assert.Equal(Outcome.Go, magic.Check(In(w, "material", ("Impeded", "necromancy")), Cast(), false));
    }

    [DataFact]
    public void WildMagicRollsTheSurgeTableWhenTheCasterLevelCheckFails()
    {
        var (w, magic) = Make();
        var c = In(w, "limbo");
        var info = Cast();
        Assert.Equal(Outcome.Go, magic.Check(c, info, false));      // 1 + 5 < 23 (Limbo: DC 20 + level): d% 1, back on the caster
        Assert.Equal(c.Id, info.Target);
        magic.Dice = sides => sides;
        info = Cast();
        Assert.Equal(Outcome.Go, magic.Check(c, info, false));      // 20 + 5 passes 23
        Assert.Equal(12345u, info.Target);

        Assert.Equal(Outcome.Free, magic.Surge(c, Cast(), 33));
        Assert.Equal(Outcome.Lost, magic.Surge(c, Cast(), 55));
        Assert.Equal(Outcome.Kept, magic.Surge(c, Cast(), 65));
        var surge = Cast();
        Assert.Equal(Outcome.Go, magic.Surge(c, surge, 100));
        Assert.NotEqual(0, surge.MetaMagic & NwRules.MetaMaximize);
    }

    [DataFact]
    public void AWildMagicZoneMakesTheCasterInsideCastWild()
    {
        var (w, magic) = Make();
        var c = In(w, "material");
        var zone = new AreaOfEffect { Radius = 5f, Shape = 'C' };
        w.AddToArea(zone, c.Area!, new Vector3(1, 1, 0), 0);
        Assert.False(ForkPlaneMagic.InWildZone(c));
        var info = Cast();
        Assert.Equal(Outcome.Go, magic.Check(c, info, false));
        Assert.Equal(12345u, info.Target);                                                  // not a zone yet: nothing happens
        zone.Locals.Ints[ForkPlaneMagic.WildZoneLocal] = 1;
        Assert.True(ForkPlaneMagic.InWildZone(c));
        info = Cast();
        Assert.Equal(Outcome.Go, magic.Check(c, info, false));                              // 1 + 5 < 15 + 3: d% 1, back on the caster
        Assert.Equal(c.Id, info.Target);
        zone.Position = new Vector3(40, 40, 0);
        Assert.False(ForkPlaneMagic.InWildZone(c));                                          // outside it
    }

    [DataFact]
    public void ClassicRulesLeaveMagicAlone()
    {
        var (w, magic) = Make();
        var c = In(w, "material", ("Magic", "dead"));
        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(Outcome.Go, magic.Check(c, Cast(), false));
    }
}
