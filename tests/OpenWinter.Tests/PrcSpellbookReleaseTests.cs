using OpenWinter.Aurora.Resources;
using OpenWinter.Game;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Scripting.Compiler;
using OpenWinter.Game.Spells;
using Xunit;

namespace OpenWinter.Tests;

/// <summary>
/// PRC's spellbooks cast in two steps: the radial spell (script prc_*_sp_gen) conjures and spends the use, then
/// orders the real spell as a cheat cast. That second step is released at once, so the cast animates and queues once.
/// </summary>
public class PrcSpellbookReleaseTests
{
    [DataTheory]
    [InlineData("prc_archv_sp_gen", true, false, true)]
    [InlineData("prc_FAVSO_sp_gen", true, false, true)]
    [InlineData("inv_war_generic", true, false, true)]   // PRC invocations: UseInvocation's cast (player report 12-07)
    [InlineData("inv_DFA_generic", true, false, true)]
    [InlineData("inv_drg_generic", true, false, true)]
    [InlineData("inv_war_generic", false, false, false)]
    [InlineData("prc_antip_ex_gen", true, false, true)]   // the spellbook's metamagic radials
    [InlineData("prc_SORC_qu_gen", true, false, true)]
    [InlineData("prc_cults_st_gen", true, false, true)]
    [InlineData("prc_cults_xx_gen", true, false, false)]
    [InlineData("true_utr_generic", true, false, true)]   // utterances and mysteries
    [InlineData("shd_shd_generic", true, false, true)]
    [InlineData("psi_psi_generic", true, false, false)]   // powers ask for instant themselves
    [InlineData("prc_domain_cast", true, false, true)]    // other radial spells with times of their own
    [InlineData("prc_cbtmed_spnhl", true, false, true)]
    [InlineData("sla_script1", true, false, false)]       // no times of its own: the real cast is the only one
    [InlineData("prc_archv_sp_gen", false, false, false)] // not a cheat cast: left as the script asked
    [InlineData("some_other_script", true, false, false)]
    [InlineData("prc_other", true, false, false)]
    [InlineData("some_other_script", true, true, true)] // an instant cast stays instant
    public void OnlyTheSpellbooksReleaseStepIsForcedInstant(string script, bool cheat, bool askInstant, bool instant)
    {
        var rm = new ResMan(TestData.Paths);
        rm.AddBaseGame(includeUserOverride: false);
        var w = new World(rm);
        w.EnableScripts();
        w.Register(w.Module);
        w.Scripts!.VM.JitThreshold = -1;
        var area = new Area { ResRef = "spellbook", Tag = "spellbook" };
        w.Register(area);
        w.Areas.Add(area);
        var caster = w.Creatures.FromTemplate(new OpenWinter.Aurora.Formats.GffStruct());
        w.Register(caster);
        w.AddToArea(caster, area, new System.Numerics.Vector3(5, 5, 0), 0);
        string flag = cheat ? "TRUE" : "FALSE", now = askInstant ? "TRUE" : "FALSE";
        var source = "void main() { "
            + $"ActionCastSpellAtObject(100, OBJECT_SELF, METAMAGIC_NONE, {flag}, 0, PROJECTILE_PATH_TYPE_DEFAULT, {now}); "
            + $"ActionCastSpellAtLocation(100, GetLocation(OBJECT_SELF), METAMAGIC_NONE, {flag}, PROJECTILE_PATH_TYPE_DEFAULT, {now}); }}";
        var code = NssCompiler.Compile(source, script, w.Scripts.Definitions, _ => null, out var error);
        Assert.True(code != null, error);
        w.Scripts.VM.Run(new NcsProgram(script, code!), caster.Id);
        var casts = caster.Actions.OfType<CastSpellAction>().ToList();
        Assert.Equal(2, casts.Count);
        Assert.All(casts, c => Assert.Equal(instant, c.Instant));
        // Only a release step the engine forced is marked (and so left off the queue display).
        bool forced = cheat && instant && !askInstant;
        Assert.All(casts, c => Assert.Equal(forced, c.BookRelease));
    }

    /// <summary>The queue the player sees leaves out the spellbook's release step; other casts stay on it.</summary>
    [Fact]
    public void TheQueueDisplayLeavesOutTheReleaseStep()
    {
        var pc = new Creature();
        var shell = new OpenWinter.Game.Scripting.Functions.UseFeatAction { Feat = 1 };
        var release = new CastSpellAction { Spell = 100, Cheat = true, Instant = true, BookRelease = true };
        var scripted = new CastSpellAction { Spell = 100, Cheat = true, Instant = true };
        pc.Actions.Add(shell);
        pc.Actions.Add(release);
        pc.Actions.Add(scripted);
        var visible = typeof(OpenWinter.Game.Players.HudFeed)
            .GetMethod("Visible", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var shown = Assert.IsAssignableFrom<System.Collections.Generic.IEnumerable<GameAction>>(visible.Invoke(null, new object[] { pc })).ToList();
        Assert.Equal(new GameAction[] { shell, scripted }, shown);
    }
}
