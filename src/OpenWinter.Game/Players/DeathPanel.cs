using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Players;

/// <summary>
/// The death panel a script has open for a player. What it offers is kept on the character, so a game saved while
/// dead shows the same panel when it is loaded: without it there is no way back to the module's respawn.
/// </summary>
public static class DeathPanel
{
    const string Options = "OW_DEATH_PANEL", Help = "OW_DEATH_PANEL_HELP";
    const int Open = 1, Respawn = 2, Wait = 4;

    /// <summary>A script opened the panel.</summary>
    public static void Opened(Creature c, bool respawn, bool waitForHelp, string help)
    {
        if (c.Player is not { } session) return;
        session.DeathPanelRespawn = respawn;
        c.Locals.Ints[Options] = Open | (respawn ? Respawn : 0) | (waitForHelp ? Wait : 0);
        if (help.Length > 0) c.Locals.Strings[Help] = help; else c.Locals.Strings.Remove(Help);
    }

    /// <summary>The player was raised, or chose to respawn.</summary>
    public static void Close(Creature c)
    {
        if (c.Player is { } session) session.DeathPanelRespawn = false;
        c.Locals.Ints.Remove(Options);
        c.Locals.Strings.Remove(Help);
    }

    /// <summary>Shows the panel again for a player loaded dead; a dying one, or one that had no panel, gets none.</summary>
    public static bool Reshow(World w, Creature c)
    {
        int options = c.Locals.Ints.GetValueOrDefault(Options);
        if (!c.IsDead || c.Player is not { } session || (options & Open) == 0) return false;
        session.DeathPanelRespawn = (options & Respawn) != 0;
        w.Output?.Notify("gui-death", c, new
        {
            respawn = session.DeathPanelRespawn, waitForHelp = (options & Wait) != 0, help = c.Locals.Strings.GetValueOrDefault(Help) ?? "",
        }, c);
        return true;
    }
}
