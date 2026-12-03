using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Pacified (request 221; Complete Psionic "Serenity"): a creature with an effect tagged <see cref="Tag"/> can't attack
/// and casts no hostile spell, power or ability (spells.2da HostileSetting 1), but moves, defends and keeps its
/// Dexterity bonus to AC. While it lasts its fear and confusion are suppressed: frightened and confused effects stay
/// on it (and come back into force when it ends) but don't make it flee, don't roll confusion's table, don't run their
/// statescripts and fear gives no -2 on saves. Morale bonuses are not suppressed (the engine doesn't know an effect's
/// bonus type). The script that applies it removes it again (when the creature is harmed, or concentration ends).
/// Both rule sets.
/// </summary>
public static class ForkPacified
{
    public const string Tag = "OW_PACIFIED";

    /// <summary>
    /// The milder tag (request 294; Expanded Psionics Handbook powers that leave only the mind free): no weapon or natural
    /// attacks, no attacks of opportunity and no maneuvers made with the body, but hostile spells and powers go on, and
    /// fear and confusion are not held off. Parrying and deflecting arrows still work.
    /// </summary>
    public const string NoPhysicalTag = "OW_NO_PHYSICAL";

    public static bool Is(Creature c) => Tagged(c, Tag);

    public static bool NoPhysical(Creature c) => Tagged(c, NoPhysicalTag);

    static bool Tagged(Creature c, string tag)
    {
        foreach (var e in c.Effects)
            if (e.Tag == tag) return true;
        return false;
    }

    /// <summary>Fear and confusion, held off while the creature is pacified.</summary>
    public static bool Suppresses(int effectType) => effectType is CombatK.EffectConfused or CombatK.EffectFrightened;
}
