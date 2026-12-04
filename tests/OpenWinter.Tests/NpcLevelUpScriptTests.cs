using OpenWinter.Aurora.Formats;
using OpenWinter.Game;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>Request 361: a non-player's finished level-up runs the module's OW_NPC_LVLUP_SCRIPT.</summary>
public class NpcLevelUpScriptTests
{
    static World NewWorld()
    {
        var w = new World(TestData.Module);
        w.EnableScripts();
        w.Register(w.Module);
        var src = "void main(){object m=GetModule();SetLocalInt(m,\"runs\",GetLocalInt(m,\"runs\")+1);"
                + "SetLocalInt(m,\"self_is_levelling\",OBJECT_SELF==GetPCLevellingUp());"
                + "SetLocalInt(m,\"level\",GetHitDice(OBJECT_SELF));SetLocalInt(m,\"pc\",GetIsPC(GetPCLevellingUp()));}";
        var bytes = NssCompiler.Compile(src, "npc_lvl", w.Scripts!.Definitions, _ => null, out var error);
        Assert.True(bytes != null, error);
        w.Scripts.Register("npc_lvl", new NcsProgram("npc_lvl", bytes!));
        return w;
    }

    static Creature Npc(World w)
    {
        var result = CharacterFactory.Build(w, ProgressionTests.Spec(w, 6, 4));
        var npc = w.Creatures.FromTemplate(Gff.Read(Gff.Write(result.Bic!, "BIC ")));
        w.Register(npc);
        npc.Experience = CreatureRules.XPForLevel(w, 2);
        return npc;
    }

    static int Runs(World w) => w.Module.Locals.Ints.GetValueOrDefault("runs");

    [DataFact]
    public void AnAutomaticLevelRunsTheModulesScriptOnTheCreature()
    {
        var w = NewWorld();
        w.Module.Locals.Strings[ForkNpcLevelUp.ScriptVariable] = "npc_lvl";
        var npc = Npc(w);
        Assert.Equal(2, OpenWinter.Game.Society.HenchmanLevels.LevelUp(w, npc, 255, true, 255));
        Assert.Equal(1, Runs(w));
        var m = w.Module.Locals.Ints;
        Assert.Equal(1, m["self_is_levelling"]);
        Assert.Equal(2, m["level"]);
        Assert.Equal(0, m["pc"]);
        // Another level, if the rules give one (a creature that isn't a player's may need no experience): the script runs once per level, none without one.
        int again = OpenWinter.Game.Society.HenchmanLevels.LevelUp(w, npc, 255, true, 255);
        Assert.Equal(again == 0 ? 1 : 2, Runs(w));
    }

    [DataFact]
    public void AManualLevelRunsItToo()
    {
        var w = NewWorld();
        w.Module.Locals.Strings[ForkNpcLevelUp.ScriptVariable] = "npc_lvl";
        var npc = Npc(w);
        var ch = PackageBuilder.Complete(w, npc, new LevelChoice { Class = 4 }, player: false);
        Assert.Empty(LevelUpRequests.LevelUp(w, npc, ch));
        Assert.Equal(1, Runs(w));
        Assert.Equal(2, w.Module.Locals.Ints["level"]);
    }

    [DataFact]
    public void NothingHappensWithoutTheVariableTheScriptOrUnderClassicRules()
    {
        var w = NewWorld();
        var npc = Npc(w);
        OpenWinter.Game.Society.HenchmanLevels.LevelUp(w, npc, 255, true, 255);
        Assert.Equal(0, Runs(w));                                           // no variable

        w = NewWorld();
        w.Module.Locals.Strings[ForkNpcLevelUp.ScriptVariable] = "no_such_script";
        npc = Npc(w);
        Assert.Equal(2, OpenWinter.Game.Society.HenchmanLevels.LevelUp(w, npc, 255, true, 255));   // no script: silent

        w = NewWorld();
        w.Module.Locals.Strings[ForkNpcLevelUp.ScriptVariable] = "npc_lvl";
        w.Module.Locals.Ints[OpenWinter.Game.Skills.SkillSystem.ClassicRulesVariable] = 1;
        npc = Npc(w);
        Assert.Equal(2, OpenWinter.Game.Society.HenchmanLevels.LevelUp(w, npc, 255, true, 255));
        Assert.Equal(0, Runs(w));                                           // classic rules
    }
}
