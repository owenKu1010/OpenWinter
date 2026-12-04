using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 104: See Invisibility and True Seeing against a caster's subtle magic (ForkNondetection.Sees).</summary>
[Collection("ForkDivination")]
public class ForkSubtleSeeingTests
{
    static (World W, Creature A, Creature B) Make()
    {
        var w = new World(ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm")));
        w.Register(w.Module);
        w.EnableScripts();
        var area = new OpenWinter.Game.Areas.AreaLoader(w).Load("m0q1b");
        w.Areas.Add(area);
        Creature At(float x)
        {
            var c = new Creature { RulesInitialised = true, CurrentHitPoints = 10, MaxHitPoints = 10 };
            for (int i = 0; i < 6; i++) c.Abilities[i] = 10;
            c.Classes.Add(new CreatureClass { Class = 10, Level = 5 });
            w.AddToArea(c, area, new(x, 15, 0), 0, exact: true, enterEvent: false);
            return c;
        }
        return (w, At(45), At(47));
    }

    [DataFact]
    public void SeeInvisibilityMustBeatSubtleMagicToSeeAnInvisibilityOfTheCaster()
    {
        var (w, seer, hidden) = Make();
        var rogue = new Creature { RulesInitialised = true };
        w.Register(rogue);
        rogue.Locals.Ints[ForkDivination.SubtleLocal] = 1;
        const int See = CombatK.EffectSeeInvisible, True = CombatK.EffectTrueSeeing;
        seer.Effects.Add(new Effect { Type = See, Creator = seer.Id, SpellId = 3, CasterLevel = 5 });
        hidden.Effects.Add(new Effect { Type = CombatK.EffectInvisibility, Creator = rogue.Id, SpellId = 4, CasterLevel = 10 });   // DC 25
        try
        {
            ForkNondetection.Dice = () => 19;                                         // 19 + 5 = 24 < 25
            Assert.False(ForkNondetection.Sees(w, seer, hidden, See));
            ForkNondetection.Dice = () => 20;                                         // rolled once for this effect and target
            Assert.False(ForkNondetection.Sees(w, seer, hidden, See));
            seer.Effects.Clear();
            seer.Effects.Add(new Effect { Type = True, Creator = seer.Id, SpellId = 3, CasterLevel = 5 });
            Assert.True(ForkNondetection.Sees(w, seer, hidden, True));                // a new effect rolls again: 25
            // Without subtle magic it is seen as before.
            seer.Effects.Clear();
            seer.Effects.Add(new Effect { Type = See, Creator = seer.Id, SpellId = 3, CasterLevel = 5 });
            ForkNondetection.Dice = () => 1;
            Assert.False(ForkNondetection.Sees(w, seer, hidden, See));
            rogue.Locals.Ints.Remove(ForkDivination.SubtleLocal);
            Assert.True(ForkNondetection.Sees(w, seer, hidden, See));
        }
        finally { ForkNondetection.Dice = null; }
    }
}
