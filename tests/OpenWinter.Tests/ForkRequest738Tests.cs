using System.Text;
using OpenWinter.Aurora.Resources;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 738: a listed script's Lore means the Knowledge skills.</summary>
public class ForkRequest738Tests
{
    [DataFact]
    public void AListedScriptReadsTheBestAndRaisesEach()
    {
        using var f = new ModuleTransitionTests.Fixture();
        var w = f.Server.World;
        var pc = f.Join("Scholar").Item1.Creature!;
        var skills = w.Resources.TwoDA("skills");
        string spot = skills.Get(17, "Label"), search = skills.Get(14, "Label");
        var source = new MemorySource("r738");
        source.Set(ResKey.Of(ForkLoreAlias.Table, ResType.TwoDA), Encoding.ASCII.GetBytes(
            $"2DA V2.0\r\n\r\n    Script Kind Skills Mode\r\n0   ow_738_*  CHECK {spot};{search} BEST\r\n1   ow_738_a  BONUS {spot};{search} EACH\r\n"));
        w.Resources.AddFirst(source);
        w.Resources.ClearCaches();
        pc.Skills[17] = 5;
        void Run(string name)
        {
            var code = NssCompiler.Compile("void main(){ SetLocalInt(OBJECT_SELF, \"R\", GetSkillRank(SKILL_LORE, OBJECT_SELF, TRUE)); " +
                "ApplyEffectToObject(DURATION_TYPE_PERMANENT, EffectSkillIncrease(SKILL_LORE, 3), OBJECT_SELF); }", name, w.Scripts!.Definitions, _ => null, out var error);
            Assert.True(code != null, error);
            w.Scripts.Register(name, new NcsProgram(name, code!));
            w.Scripts.Run(name, pc.Id, new EventContext());
        }
        int spotBefore = CreatureRules.SkillRank(w, pc, 17), loreBefore = CreatureRules.SkillRank(w, pc, 7);
        int searchBefore = CreatureRules.SkillRank(w, pc, 14);
        Run("ow_738_a");
        Assert.Equal(5, pc.Locals.Ints["R"]);
        Assert.Equal(spotBefore + 3, CreatureRules.SkillRank(w, pc, 17));
        Assert.Equal(searchBefore + 3, CreatureRules.SkillRank(w, pc, 14));
        Assert.Equal(loreBefore, CreatureRules.SkillRank(w, pc, 7));
        Run("ow_other");
        Assert.Equal(loreBefore + 3, CreatureRules.SkillRank(w, pc, 7));
    }
}
