using System.Text;
using OpenWinter.Aurora.Formats;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 367: class variants that replace a skill, casting or script slot.</summary>
public class ForkVariantEffectsTests
{
    const int Human = 6, Fighter = 4;
    const int Tumble = 27, Search = 14, Lore = 9;

    static (World, Creature) Make()
    {
        var rm = ResMan.ForModule(TestData.Paths, Path.Combine(TestData.Config!.GameRoot, "data/nwm/Prelude.nwm"));
        var src = new MemorySource("variant effects");
        void Set(string name, string text) => src.Set(ResKey.Of(name, ResType.TwoDA), Encoding.UTF8.GetBytes("2DA V2.0\n\n" + text));
        Set(ForkVariants.SlotTable,
            $"    Class Slot Name Kind Feats Levels\n" +
            $"0   {Fighter} SKILLS **** SKILL **** 1\n" +
            $"1   {Fighter} CASTING **** CASTING **** 1\n" +
            $"2   {Fighter} HOOK **** SCRIPT **** 1\n" +
            $"3   {Fighter} PLAIN **** FEAT 100 1\n");
        Set(ForkVariants.VariantTable,
            "    Label Name Desc Class Kind Replaces Gives Races Excludes System Level Align Max Domain SkillTable SkillAdd SkillDrop GainTable KnownTable\n" +
            $"0   Scout **** **** {Fighter} ALT SKILLS **** **** **** **** 0 **** 0 **** vx_skill {Search} **** **** ****\n" +
            $"1   Dropper **** **** {Fighter} ALT SKILLS **** **** **** **** 0 **** 0 **** **** **** {Tumble} **** ****\n" +
            $"2   Caster **** **** {Fighter} ALT CASTING **** **** **** **** 0 **** 0 **** **** **** **** vx_gain vx_known\n" +
            $"3   Hooked **** **** {Fighter} ALT HOOK **** **** **** **** 0 **** 0 **** **** **** **** **** ****\n" +
            $"4   Plain **** **** {Fighter} ALT PLAIN **** **** **** **** 0 **** 0 **** vx_skill **** **** vx_gain vx_known\n");
        Set("vx_skill", $"    SkillIndex ClassSkill\n0 {Tumble} 1\n1 {Lore} 0\n");
        Set("vx_gain", "    Level NumSpellLevels SpellLevel0 SpellLevel1 SpellLevel2\n0 1 1 2 **** ****\n1 2 2 3 1 ****\n2 3 3 3 2 1\n");
        Set("vx_known", "    Level SpellLevel0 SpellLevel1 SpellLevel2\n0 1 4 **** ****\n1 2 4 2 ****\n2 3 5 3 1\n");
        rm.AddFirst(src);
        rm.ClearCaches();
        var w = new World(rm);
        w.EnableScripts();
        w.Register(w.Module);
        var bytes = NssCompiler.Compile("void main(){object m=GetModule();SetLocalInt(m,\"runs\",GetLocalInt(m,\"runs\")+1);}", "vx_script", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        w.Scripts.Register("vx_script", new NcsProgram("vx_script", bytes!));
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, Human, Fighter));
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        var c = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(c);
        c.Classes.Clear();                                                          // before the first level
        return (w, c);
    }

    [DataFact]
    public void ASkillVariantReplacesTheClassSkillTableAndAddsOrDropsSkills()
    {
        var (w, c) = Make();
        Assert.Null(ForkVariantEffects.ClassSkill(w, c, Fighter, Tumble));            // no variant yet
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Scout"));
        Assert.True(ForkVariantEffects.ClassSkill(w, c, Fighter, Tumble) == true);    // in the replacement table
        Assert.True(ForkVariantEffects.ClassSkill(w, c, Fighter, Search) == true);    // added
        Assert.True(ForkVariantEffects.ClassSkill(w, c, Fighter, Lore) == false);     // listed as cross-class
        Assert.True(ForkVariantEffects.ClassSkill(w, c, Fighter, 3) == false);        // not in the table
        Assert.True(ForkVariantEffects.Buyable(w, c, Fighter, Lore) == true);
        Assert.True(ProgressionRules.IsClassSkill(w, c, Fighter, Search));
    }

    [DataFact]
    public void ASkillCanBeDroppedFromTheClassTable()
    {
        var (w, c) = Make();
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Dropper"));
        Assert.True(ForkVariantEffects.ClassSkill(w, c, Fighter, Tumble) == false);
        Assert.Null(ForkVariantEffects.ClassSkill(w, c, Fighter, Search));
    }

    [DataFact]
    public void ACastingVariantReplacesTheSpellProgressionOfTheCreatureOnly()
    {
        var (w, c) = Make();
        Assert.Equal(0, ProgressionRules.KnownCount(w, Fighter, 2, 1, c));
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Caster"));
        Assert.Equal(2, ProgressionRules.KnownCount(w, Fighter, 2, 1, c));
        Assert.Equal(3, ProgressionRules.KnownCount(w, Fighter, 3, 1, c));
        Assert.Equal(2, ProgressionRules.MaxSpellLevel(w, Fighter, 3, c));
        Assert.Equal(0, ProgressionRules.KnownCount(w, Fighter, 2, 1));               // the class's own table, for anyone else
    }

    [DataFact]
    public void AVariantThatReplacesNoSuchSlotChangesNothing()
    {
        var (w, c) = Make();
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Plain"));
        Assert.Null(ForkVariantEffects.ClassSkill(w, c, Fighter, Tumble));
        Assert.Equal(0, ProgressionRules.KnownCount(w, Fighter, 2, 1, c));
    }

    [DataFact]
    public void TakingAVariantRunsItsModuleScript()
    {
        var (w, c) = Make();
        w.Module.Locals.Strings[ForkVariantEffects.ScriptPrefix + "HOOKED"] = "vx_script";
        ForkVariantEffects.Taken(w, c, Fighter, ["Hooked"]);                           // not taken: nothing
        Assert.Equal(0, w.Module.Locals.Ints.GetValueOrDefault("runs"));
        Assert.Equal(ForkVariants.Done, ForkVariants.Choose(w, c, Fighter, "Hooked"));
        ForkVariantEffects.Taken(w, c, Fighter, ["Hooked"]);
        Assert.Equal(1, w.Module.Locals.Ints["runs"]);
    }
}
