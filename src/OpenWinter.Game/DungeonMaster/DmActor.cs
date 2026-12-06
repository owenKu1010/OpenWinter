using OpenWinter.Game.Objects;

namespace OpenWinter.Game.DungeonMaster;

/// <summary>
/// Request 486: who a DM action acts for. A DM's connection (<see cref="PlayerSession"/>, which converts to one on its own, so every caller that
/// has a session keeps working) or a server-side system without any connection (an AI dungeon master): a name for the log and a
/// <see cref="Body"/>, a creature of the world it acts through (jumps and "summon" go to it, taken items go into its inventory), or none.
/// The NWNX_ON_DM_* events it raises have the acting creature as OBJECT_SELF, the module when there is none; a skip cancels the action as always.
/// Called on the game thread.
/// </summary>
public sealed class DmActor
{
    public string Name { get; }
    /// <summary>The DM's connection, or null for a server-side system.</summary>
    public PlayerSession? Session { get; }
    /// <summary>The creature a server-side system acts through (null: it acts with no body; actions that need one say no).</summary>
    public Creature? Body { get; set; }

    /// <summary>A server-side system's actor.</summary>
    public DmActor(string name, Creature? body = null) { Name = name; Body = body; }
    public DmActor(PlayerSession session) { Session = session; Name = session.PlayerName; }

    public static implicit operator DmActor(PlayerSession session) => new(session);

    /// <summary>The creature the DM controls now (a connection: what it possesses or its avatar; a system: its body).</summary>
    public Creature? Creature => Session != null ? Session.Creature : Body;
}
