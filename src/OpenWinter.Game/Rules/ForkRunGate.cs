using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A fatigued or exhausted creature can't run (request 177; PHB p.308): <see cref="Movement.MaxSpeed"/> asks here and
/// the creature walks. Under classic rules <see cref="ForkFatigue.Level"/> is 0 and nothing changes.
/// </summary>
public static class ForkRunGate
{
    public const string Message = "You are too tired to run.";
    /// <summary>Seconds between two tellings of <see cref="Message"/> to the same player.</summary>
    public const float TellEvery = 30f;
    /// <summary>Creature local int: the game second (+1) the player was last told.</summary>
    const string ToldLocal = "OW_TIRED_TOLD";

    /// <summary>The creature must walk because it is tired. A player moving and not asking to walk is told so, now and then.</summary>
    public static bool Walks(World w, Creature c)
    {
        if (ForkFatigue.Level(w, c) <= 0) return false;
        if (c.HasPlayer && !c.WalkRequested && !c.AlwaysWalk && c.MoveDirection != System.Numerics.Vector3.Zero)
        {
            int told = c.Locals.Ints.GetValueOrDefault(ToldLocal);
            if (told == 0 || w.GameTime - (told - 1) >= TellEvery || w.GameTime < told - 1)
            {
                c.Locals.Ints[ToldLocal] = (int)w.GameTime + 1;
                w.Output?.SendMessage(c, Message);
            }
        }
        return true;
    }
}
