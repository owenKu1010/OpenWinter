using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Progression;

/// <summary>
/// A fork addition (tabletop rules; the module local OW_RULES_CLASSIC turns it off): a creature that is not a player
/// finishes a level-up and the module is told. The script named by the module local string OW_NPC_LVLUP_SCRIPT
/// runs with that creature as OBJECT_SELF, and GetPCLevellingUp returns it, as for a player's OnPlayerLevelUp.
/// No variable or no such script: nothing happens. A call that gives several levels (NWNX Creature.LevelUp)
/// runs it once, after the last.
/// </summary>
public static class ForkNpcLevelUp
{
    public const string ScriptVariable = "OW_NPC_LVLUP_SCRIPT";

    public static void Done(World w, Creature c)
    {
        if (c.IsPC || c.IsDestroyed || w.Scripts == null) return;
        if (w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) != 0) return;
        if (w.Module.Locals.Strings.GetValueOrDefault(ScriptVariable) is not { Length: > 0 } script) return;
        w.Scripts.Run(script, c.Id, new Scripting.EventContext().Set("LevellingUp", c.Id));
    }
}
