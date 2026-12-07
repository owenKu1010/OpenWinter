using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Spell turning (PHB 3.5 p.292): the pool, what it turns, turning in part and two turnings resonating.</summary>
public class ForkSpellTurningTests
{
    const int Bolt = 0, Touch = 1, Burst = 2, Great = 3;

    const string Spells = """
        2DA V2.0

            Label Range TargetType Innate HostileSetting
        0   Bolt  S     0x2A       3      1
        1   Touch T     0x2A       3      1
        2   Burst L     0x2E       3      1
        3   Great M     0x2A       8      1
        """;

    sealed class Rolls(params int[] rolls) : IDice
    {
        int _at;
        public int Roll(int sides) => rolls[_at++];
    }

    static (World, Creature Caster, Creature Target) Make()
    {
        var rm = new ResMan(new GamePaths("", ""));
        var src = new MemorySource("turning");
        src.Set(ResKey.Of("spells", ResType.TwoDA), Encoding.UTF8.GetBytes(Spells.Replace("\r", "")));
        rm.AddFirst(src);
        var w = new World(rm);
        var caster = new Creature { Tag = "caster" };
        var target = new Creature { Tag = "target" };
        w.Register(caster);
        w.Register(target);
        return (w, caster, target);
    }

    static SpellCastInfo Cast(Creature target, int spell) => new() { SpellId = spell, Target = target.Id, CasterLevel = 9, SaveDC = 17 };

    [Fact]
    public void ASpellAimedAtTheCreatureComesBackOnItsCaster()
    {
        var (w, caster, target) = Make();
        ForkSpellTurning.Give(w, target, 7, 12, "mind", oneSpell: false, seconds: 0);
        var landed = ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls());
        var back = Assert.Single(landed).Info;
        Assert.Equal(caster.Id, back.Target);
        Assert.True(back.Turned);
        Assert.Equal(9, back.CasterLevel);       // the caster's own
        Assert.Equal(17, back.SaveDC);
        Assert.Equal(4, ForkSpellTurning.Left(w, target));

        // Touch spells and areas are not turned, nor a spell the creature casts on itself.
        Assert.Equal(target.Id, Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Touch), new Rolls())).Info.Target);
        Assert.Equal(target.Id, Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Burst), new Rolls())).Info.Target);
        Assert.False(ForkSpellTurning.Turnable(w, target, Cast(target, Bolt)));
        Assert.Equal(4, ForkSpellTurning.Left(w, target));
    }

    [Fact]
    public void OneThatTakesASingleSpellEndsWithIt()
    {
        var (w, caster, target) = Make();
        ForkSpellTurning.Give(w, target, 9, 10, "reflect", oneSpell: true, seconds: 0);
        Assert.True(Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls())).Info.Turned);
        Assert.Equal(0, ForkSpellTurning.Left(w, target));
        Assert.False(Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls())).Info.Turned);
    }

    [Fact]
    public void ASpellOfMoreLevelsThanAreLeftIsTurnedInPart()
    {
        var (w, caster, target) = Make();
        ForkSpellTurning.Give(w, target, 2, 10, "", oneSpell: false, seconds: 0);
        // 6 of 8 levels get through: 75% it lands on the target, who takes three quarters of the damage.
        var onTarget = Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Great), new Rolls(75)));
        Assert.Equal(target.Id, onTarget.Info.Target);
        Assert.Equal(0.75f, onTarget.DamageShare, 3);
        Assert.Equal(caster.Id, onTarget.Other);
        Assert.Equal(0, ForkSpellTurning.Left(w, target));

        ForkSpellTurning.Give(w, target, 2, 10, "", oneSpell: false, seconds: 0);
        var onCaster = Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Great), new Rolls(76)));
        Assert.Equal(caster.Id, onCaster.Info.Target);
        Assert.Equal(0.25f, onCaster.DamageShare, 3);
        Assert.Equal(target.Id, onCaster.Other);
    }

    [Fact]
    public void TwoTurningsResonate()
    {
        var (w, caster, target) = Make();
        void Both()
        {
            ForkSpellTurning.Give(w, target, 9, 10, "", false, 0);
            ForkSpellTurning.Give(w, caster, 9, 10, "", false, 0);
            target.Locals.Ints.Remove(ForkSpellTurning.LocalOff);
            caster.Locals.Ints.Remove(ForkSpellTurning.LocalOff);
        }
        Both();
        Assert.Empty(ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls(70)));        // drained away
        Assert.Equal(9, ForkSpellTurning.Left(w, target));
        var both = ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls(80));           // on both
        Assert.Equal(new[] { target.Id, caster.Id }, both.Select(l => l.Info.Target));
        // Both stop working for 1d4 minutes: the spell lands as cast, and so does the next.
        Assert.Equal(target.Id, Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls(97, 2))).Info.Target);
        Assert.False(Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls())).Info.Turned);
        Both();
        Assert.Empty(ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls(98)));
        Assert.Equal(0, ForkSpellTurning.Left(w, target));
        Assert.Equal(0, ForkSpellTurning.Left(w, caster));
    }

    [Fact]
    public void ItCanBeEndedByTagAndRunsOutOfTime()
    {
        var (w, _, target) = Make();
        ForkSpellTurning.Give(w, target, 9, 10, "ring", false, 0);
        Assert.False(ForkSpellTurning.Clear(target, "other"));
        Assert.True(ForkSpellTurning.Clear(target, "ring"));
        Assert.Equal(0, ForkSpellTurning.Left(w, target));
        ForkSpellTurning.Give(w, target, 9, 10, "ring", false, 30);
        Assert.Equal(9, ForkSpellTurning.Left(w, target));
        target.Locals.Ints[ForkSpellTurning.LocalUntil] = (int)w.GameTime - 1;
        Assert.Equal(0, ForkSpellTurning.Left(w, target));
    }

    [Fact]
    public void AFeatInFork_ReflectSendsASpellBackAndSpendsAUse()
    {
        var (w, caster, target) = Make();
        var src = new MemorySource("reflect");
        src.Set(ResKey.Of("fork_reflect", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    Feat Chance\n0   800 100\n"));
        src.Set(ResKey.Of("feat", ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n    LABEL SUCCESSOR USESPERDAY\n" + string.Concat(Enumerable.Range(0, 801).Select(i => i + "   f" + i + " **** " + (i == 800 ? "1" : "0") + "\n"))));
        w.Resources.AddFirst(src);
        w.Resources.ClearCaches();
        // no feat: the spell stays aimed at the target
        Assert.Equal(target.Id, Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls())).Info.Target);
        target.Feats.Add(800);
        var back = Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls())).Info;
        Assert.Equal(caster.Id, back.Target);
        Assert.True(back.Turned);
        Assert.Equal(0, CreatureRules.RemainingFeatUses(w, target, 800));
        // the one use is spent: the next spell is not reflected
        Assert.Equal(target.Id, Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Bolt), new Rolls())).Info.Target);
        // a touch spell is not reflected
        target.FeatUses.Clear();
        Assert.Equal(target.Id, Assert.Single(ForkSpellTurning.Divert(w, caster, Cast(target, Touch), new Rolls())).Info.Target);
    }
}

