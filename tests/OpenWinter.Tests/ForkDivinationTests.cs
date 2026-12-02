using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Skills;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>接口 104: the alignment detection sees (masks) and subtle magic against divinations (ForkDivination).</summary>
[Collection("ForkDivination")]
public class ForkDivinationTests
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

    static void Script(World w, string name, string source)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OpenWinter.slnx"))) dir = dir.Parent;
        string include = File.ReadAllText(Path.Combine(dir!.FullName, "tools", "nwscript", "ow_inc.nss"));
        var code = NssCompiler.Compile("#include \"ow_inc\"\n" + source, name, w.Scripts!.Definitions, n => n == "ow_inc" ? include : null, out var error);
        Assert.True(code != null, error);
        w.Scripts.Register(name, new NcsProgram(name, code!));
    }

    [DataFact]
    public void AMaskShowsItsAlignmentToDetectionOnlyAndOnlyInTabletopRules()
    {
        var (w, viewer, masked) = Make();
        masked.LawfulChaotic = 50; masked.GoodEvil = 0;                       // neutral evil
        Assert.Equal(NwRules.AlignEvil, ForkDivination.ShownAlignment(w, viewer, masked, 1));
        masked.Locals.Ints[ForkDivination.ShownLawChaosLocal] = NwRules.AlignLawful;
        masked.Locals.Ints[ForkDivination.ShownGoodEvilLocal] = NwRules.AlignGood;   // the angel mask
        Assert.Equal(NwRules.AlignLawful, ForkDivination.ShownAlignment(w, viewer, masked, 0));
        Assert.Equal(NwRules.AlignGood, ForkDivination.ShownAlignment(w, viewer, masked, 1));
        Assert.Equal(NwRules.AlignEvil, CreatureRules.GoodEvil(masked.GoodEvil));    // smite still sees evil

        masked.Locals.Ints[ForkDivination.ShownGoodEvilLocal] = NwRules.AlignLawful; // wrong axis: ignored
        Assert.Equal(NwRules.AlignEvil, ForkDivination.ShownAlignment(w, viewer, masked, 1));
        masked.Locals.Ints[ForkDivination.ShownGoodEvilLocal] = NwRules.AlignGood;

        Script(w, "t_detal", "void main(){ object m = GetModule(); object v = GetLocalObject(m, \"v\"); object t = GetLocalObject(m, \"t\");"
            + " SetLocalInt(m, \"lc\", OW_DetectAlignment(v, t, 0)); SetLocalInt(m, \"ge\", OW_DetectAlignment(v, t, 1)); }");
        w.Module.Locals.Objects["v"] = viewer.Id; w.Module.Locals.Objects["t"] = masked.Id;
        w.Scripts!.Run("t_detal", w.Module.Id);
        Assert.Equal(NwRules.AlignLawful, w.Module.Locals.Ints["lc"]);
        Assert.Equal(NwRules.AlignGood, w.Module.Locals.Ints["ge"]);

        w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
        Assert.Equal(NwRules.AlignEvil, ForkDivination.ShownAlignment(w, viewer, masked, 1));
    }

    [DataFact]
    public void SubtleMagicHidesTheCastersSpellsButNotTheCaster()
    {
        var (w, diviner, rogue) = Make();
        var other = new Creature { RulesInitialised = true };
        w.Register(other);
        rogue.Locals.Ints[ForkDivination.SubtleLocal] = 1;
        other.Effects.Add(new Effect { Creator = rogue.Id, SpellId = 1, CasterLevel = 10 });   // DC 15 + 10
        try
        {
            ForkDivination.Dice = () => 14;
            Assert.False(ForkDivination.CanDivine(w, diviner, other, 10, rogue));      // 24 < 25
            Assert.False(ForkDivination.SeesEffect(w, diviner, other, other.Effects[0], 10));
            ForkDivination.Dice = () => 15;
            Assert.True(ForkDivination.CanDivine(w, diviner, other, 10, rogue));       // 25
            Assert.True(ForkDivination.CanDivine(w, diviner, rogue, 1));              // the rogue itself: no subtle magic
            Assert.True(ForkDivination.CanDivine(w, rogue, other, 1, rogue));         // its own divination

            // An area of effect of the rogue's: its caster level.
            var aoe = new AreaOfEffect { Creator = rogue.Id, CasterLevel = 5, SpellId = 1 };
            w.Register(aoe);
            ForkDivination.Dice = () => 9;
            Assert.False(ForkDivination.CanDivine(w, diviner, aoe, 10));                // 19 < 20
            ForkDivination.Dice = () => 10;
            Assert.True(ForkDivination.CanDivine(w, diviner, aoe, 10));

            // Rolled once for each divination cast.
            diviner.LastSpell = new SpellCastInfo { SpellId = 2, CasterLevel = 10 };
            ForkDivination.Dice = () => 1;
            Assert.False(ForkDivination.CanDivine(w, diviner, other, 0, rogue));
            ForkDivination.Dice = () => 20;
            Assert.False(ForkDivination.CanDivine(w, diviner, other, 0, rogue));
            diviner.LastSpell = new SpellCastInfo { SpellId = 2, CasterLevel = 10 };
            Assert.True(ForkDivination.CanDivine(w, diviner, other, 0, rogue));

            // Without subtle magic the check passes; a script asks too.
            diviner.LastSpell = null;
            rogue.Locals.Ints.Remove(ForkDivination.SubtleLocal);
            ForkDivination.Dice = () => 1;
            Assert.True(ForkDivination.CanDivine(w, diviner, other, 10, rogue));
            Script(w, "t_candiv", "void main(){ object m = GetModule(); SetLocalInt(m, \"r\", OW_CanDivine(GetLocalObject(m, \"d\"), GetLocalObject(m, \"o\"), 10, GetLocalObject(m, \"c\")) + 10); }");
            w.Module.Locals.Objects["d"] = diviner.Id; w.Module.Locals.Objects["o"] = other.Id; w.Module.Locals.Objects["c"] = rogue.Id;
            w.Scripts!.Run("t_candiv", w.Module.Id);
            Assert.Equal(11, w.Module.Locals.Ints["r"]);
            rogue.Locals.Ints[ForkDivination.SubtleLocal] = 1;
            w.Scripts!.Run("t_candiv", w.Module.Id);
            Assert.Equal(10, w.Module.Locals.Ints["r"]);

            // Classic rules: no check.
            w.Module.Locals.Ints[SkillSystem.ClassicRulesVariable] = 1;
            Assert.True(ForkDivination.CanDivine(w, diviner, other, 10, rogue));
        }
        finally { ForkDivination.Dice = null; }
    }

    [DataFact]
    public void ACreatureItselfGoesThroughTheNondetectionHook()
    {
        var (w, diviner, target) = Make();
        try
        {
            ForkDivination.Dice = () => 10;
            Assert.True(ForkDivination.CanDivine(w, diviner, target, 5));
            ForkDivination.CreatureDifficulty = (_, c) => c == target ? 16 : 0;
            Assert.False(ForkDivination.CanDivine(w, diviner, target, 5));          // 15 < 16
            Assert.True(ForkDivination.CanDivine(w, diviner, target, 6));
        }
        finally { ForkDivination.Dice = null; ForkDivination.CreatureDifficulty = null; }
    }
}
