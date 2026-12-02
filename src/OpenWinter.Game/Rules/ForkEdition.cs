using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Which edition the tabletop rules follow where a 3.0 version was already written: 3.5, unless the module's local int
/// OW_RULES_30 is set. It means nothing under the classic rules (OW_RULES_CLASSIC), which have neither. A rule that has both
/// asks <see cref="Is30"/>; the Spell Focus feats do (<see cref="CreatureRules.SpellFocusBonus"/>).
/// </summary>
public static class ForkEdition
{
    /// <summary>Module local int: 1 = the 3.0 version of a rule that has one; unset = 3.5.</summary>
    public const string Variable = "OW_RULES_30";

    public static bool Is30(World w) => w.Module.Locals.Ints.GetValueOrDefault(Variable) != 0 && w.System<SkillSystem>().PnpRules;
}
