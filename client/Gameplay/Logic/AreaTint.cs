namespace OpenWinter.Client.Gameplay;

/// <summary>Whom a spell's area indicator warns about, from the TargetFlags of spells.2da (SPELL_TARGETING_FLAGS_*).</summary>
public enum AreaTint { Neutral, HarmsEveryone, HarmsEnemies, HelpsAllies }

public static class AreaTints
{
    const int HarmsEnemies = 1, HarmsAllies = 2, HelpsAllies = 4;

    /// <summary>
    /// Spells that spare friends (Firebrand, Slow, Isaac's storms) have "harms allies" alone in older tables, PRC8's
    /// among them, and "harms enemies" in the game's current one: only both together mean friendly fire.
    /// </summary>
    public static AreaTint For(int targetFlags) => (targetFlags & (HarmsEnemies | HarmsAllies)) switch
    {
        HarmsEnemies | HarmsAllies => AreaTint.HarmsEveryone,
        not 0 => AreaTint.HarmsEnemies,
        _ => (targetFlags & HelpsAllies) != 0 ? AreaTint.HelpsAllies : AreaTint.Neutral,
    };
}
