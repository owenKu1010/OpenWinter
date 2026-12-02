using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 259: a script casts a spell for a creature once, as a copy (reality revision copying a power, a wish copying a
/// spell): no slot, no power points, nothing known, no casting time. It goes off at once, outside the action queue,
/// at the caster level given. Its save DC is the caster's own: 10 + the level (given, else the spell's level in the class
/// given, else innate) + the class's casting ability (Charisma with no class).
/// </summary>
public static class ForkCastAs
{
    /// <summary>Starts the copy. False: no spell, or nothing to aim at.</summary>
    public static bool Cast(World w, GameObject caster, int spell, GameObject? target, Location at, int casterLevel,
        int cls = NwRules.ClassInvalid, int spellLevel = -1)
    {
        if (spell < 0 || caster.IsDestroyed || SpellTable.Get(w, spell, "ImpactScript").Length == 0) return false;
        if (target == null && w.Get(at.Area) == null) return false;
        var action = new CastSpellAction
        {
            Spell = spell, Cheat = true, Instant = true, Copy = true,
            CopyClass = cls < 0 ? NwRules.ClassInvalid : cls, CopyLevel = Math.Min(9, spellLevel),
            CasterLevel = Math.Max(1, casterLevel),
        };
        if (target != null) action.Target = target.Id; else action.TargetLocation = at;
        if (caster is Creature c) CastSpellAction.RunAtOnce(w, c, action);
        else caster.Actions.Add(action);
        return true;
    }
}
