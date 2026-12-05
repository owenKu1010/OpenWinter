using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// A rest stands for eight hours (request 159; PHB p.146 and p.178): under the tabletop rules
/// (<see cref="PnpRule.RestHours"/>) a player character's finished rest moves the calendar on. With several players
/// the hours pass once every living one of them has finished a rest, so that one player's rest doesn't take the
/// others' day; a rest that waits for the others is forgotten after <see cref="Window"/> seconds. Only the calendar
/// moves: what is timed in seconds (effects, cooldowns) is left as it is.
/// </summary>
public static class ForkRestTime
{
    /// <summary>Module local int: the hours a rest stands for. Not set: 8. Below 0: none.</summary>
    public const string HoursVariable = "OW_REST_HOURS";
    /// <summary>Creature local int: the game second (+1) its rest finished at while it waits for the other players.</summary>
    public const string WaitLocal = "OW_REST_WAIT";
    /// <summary>How long (seconds) a finished rest waits for the other players' rests.</summary>
    public const float Window = 600f;
    public const string PassedMessage = "Hours pass while you rest.";
    public const string WaitingMessage = "The hours will pass once every player has rested.";

    /// <summary>Creature local int: the game hours its last full rest stood for (request 177); not set: it never rested, or classic rules.</summary>
    public const string LengthLocal = "OW_REST_LENGTH";

    /// <summary>
    /// The hours a full rest stands for, whether or not the calendar moves by them: <see cref="HoursVariable"/>, or 8;
    /// 0 under classic rules, where a rest has no length.
    /// </summary>
    public static int Length(World w)
    {
        if (!ForkRaceGaps.Tabletop(w)) return 0;
        return w.Module.Locals.Ints.TryGetValue(HoursVariable, out int hours) && hours > 0 ? hours : 8;
    }

    /// <summary>The hours the creature's last full rest stood for (0: none, or classic rules).</summary>
    public static int LastHours(Creature c) => c.Locals.Ints.GetValueOrDefault(LengthLocal);

    /// <summary>Writes down how long the rest that is finishing stood for (<see cref="CreatureRules.Rest"/> calls it).</summary>
    internal static void Mark(World w, Creature c)
    {
        int hours = Length(w);
        if (hours > 0) c.Locals.Ints[LengthLocal] = hours; else c.Locals.Ints.Remove(LengthLocal);
    }

    public static int Hours(World w)
    {
        if (!w.Pnp(PnpRule.RestHours)) return 0;
        return w.Module.Locals.Ints.TryGetValue(HoursVariable, out int hours) ? Math.Max(0, hours) : 8;
    }

    static bool Waiting(World w, Creature c) =>
        c.Locals.Ints.TryGetValue(WaitLocal, out int at) && w.GameTime - (at - 1) <= Window;

    /// <summary>A player character finished a rest. True: the calendar moved on.</summary>
    public static bool Finished(World w, Creature c)
    {
        int hours = Hours(w);
        if (hours <= 0 || !c.IsPC || !c.HasPlayer) return false;
        c.Locals.Ints[WaitLocal] = (int)w.GameTime + 1;
        var players = w.AllObjects.OfType<Creature>().Where(p => p is { IsPC: true, HasPlayer: true, IsDead: false, IsDestroyed: false } && !p.IsDMAvatar && !p.IsDMPossessed).ToList();
        if (players.Any(p => p != c && !Waiting(w, p)))
        {
            w.Output?.SendMessage(c, WaitingMessage);
            return false;
        }
        foreach (var p in players)
        {
            p.Locals.Ints.Remove(WaitLocal);
            w.Output?.SendMessage(p, PassedMessage);
        }
        c.Locals.Ints.Remove(WaitLocal);
        w.Clock.AddHours(hours);
        ForkDragonRite.Slept(players, hours);
        return true;
    }
}
