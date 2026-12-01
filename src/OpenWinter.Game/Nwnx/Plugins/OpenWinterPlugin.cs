using System.Numerics;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>
/// OpenWinter's own script functions (NWNXCall "NWNX_OpenWinter"). An engine without them pushes nothing, so a script
/// that pops 0 falls back to what it did before. So 0 always means "an engine without this function": one that answers no
/// pushes something else (2, as HearsVoice does). Names don't start with Set or Get: an engine without the function would
/// store what SetX was given and hand it back from GetX. docs/FORK_API.md lists the functions, variables and tables;
/// ForkApiTests checks that it is complete.
/// </summary>
public static partial class OpenWinterPlugin
{
    /// <summary>Raised by one whenever docs/FORK_API.md gains something scripts may rely on; never lowered.</summary>
    public const int ApiLevel = 5;

    /// <summary>ApiLevel (pops the level, at least 1).</summary>
    [NwnxFunc("OpenWinter", "ApiLevel")]
    static void Level(NwnxCall n) => n.Push(ApiLevel);

    /// <summary>
    /// Supports (push a name; pops 1 supported, 2 not): "HearsVoice" is a function of this plugin, "NWNX_Creature.SetBaseAC"
    /// one of another. A function whose engine behaviour is missing isn't supported.
    /// </summary>
    [NwnxFunc("OpenWinter", "Supports")]
    static void Supports(NwnxCall n) => n.Push(IsSupported(n.PopString()) ? 1 : 2);

    static bool IsSupported(string name)
    {
        int dot = name.IndexOf('.');
        if (dot < 0) return NwnxRegistry.IsImplemented("OpenWinter", name);
        string plugin = "NWNX_" + NwnxRegistry.PluginKey(name[..dot]);
        return CorePlugin.PluginExists(plugin) && NwnxRegistry.IsImplemented(plugin, name[(dot + 1)..]);
    }

    /// <summary>
    /// JumpArc (push the destination location, then the creature; pops the flight time in seconds, 0 if refused):
    /// clients draw the creature flying there in an arc, and it moves there when the flight ends. The creature's
    /// position for the rules changes only then. The destination must be in the creature's area.
    /// </summary>
    [NwnxFunc("OpenWinter", "JumpArc")]
    static void JumpArc(NwnxCall n)
    {
        var o = n.PopObject();
        var dest = n.PopLocation();
        var w = n.World;
        if (o is not Creature { Area: { } area } c || dest.Area != area.Id) { n.Push(0f); return; }
        var from = c.Position;
        var to = dest.Position;
        var flat = new Vector2(to.X - from.X, to.Y - from.Y);
        float distance = flat.Length();
        float duration = Math.Clamp(0.4f + distance * 0.05f, 0.5f, 1.2f);
        float height = Math.Clamp(0.6f + distance * 0.12f, 0.8f, 2.5f);
        float facing = distance > 0.01f ? MathF.Atan2(flat.Y, flat.X) * 180f / MathF.PI : c.FacingDegrees;
        c.FacingDegrees = facing < 0 ? facing + 360f : facing;
        w.Output?.Notify("jump-arc", c, new { to = new[] { to.X, to.Y, to.Z }, duration, height });
        uint id = c.Id;
        var landing = new Location(dest.Area, to, c.FacingDegrees);
        w.After(duration, () =>
        {
            // Gone, dead or taken elsewhere in flight: it does not land.
            if (w.Get(id) is Creature { IsDead: false } flyer && flyer.Area == area) w.Jump(flyer, landing);
        });
        n.Push(duration);
    }
}
