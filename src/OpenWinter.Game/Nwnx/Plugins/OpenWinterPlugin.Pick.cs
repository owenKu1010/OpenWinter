using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>A pick of a place or object that runs the asking script's own handler (request 190).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// PickLocation (push the player, the script, a placeables.2da row to preview or -1, the range in metres or 0; pops
    /// 1, or 2 when it is not a player's creature or no script is named). The player's cursor goes into targeting mode;
    /// the pick, or the cancel, runs the script on the player with GetTargetingModeSelectedObject / Position and
    /// PickFacing answering, and the module's OnPlayerTarget is not run. A pick farther than the range counts as a cancel.
    /// </summary>
    [NwnxFunc("OpenWinter", "PickLocation")]
    static void PickLocation(NwnxCall n)
    {
        float range = n.PopFloat();
        int appearance = n.PopInt();
        string script = n.PopString();
        if (n.PopObject<Creature>() is not { HasPlayer: true } pc || script.Length == 0) { n.Push(2); return; }
        pc.PendingTargetingData = null;
        pc.AwaitingTarget = true;
        pc.PickScript = script;
        pc.PickRange = MathF.Max(0, range);
        n.World.Output?.Notify("targeting-mode", pc, new
        {
            types = Scripting.Functions.ObjectFunctions.TypeAll, cursor = 29, badCursor = 31,
            shape = 0, sizeX = 0f, sizeY = 0f, flags = 0, range = pc.PickRange, spell = -1, feat = -1,
            preview = appearance, facing = pc.FacingDegrees,
        }, pc);
        n.Push(1);
    }

    /// <summary>
    /// PlaceableBlocks (push the placeable, 1 to block or 0 not to; pops 1, or 2 when it is not a placeable). Sets or
    /// clears its <see cref="WorldObjects.WalkmeshBuilder.NoWalkmesh"/> local and puts its footprint in or takes it out
    /// of the area's walkmesh at once.
    /// </summary>
    [NwnxFunc("OpenWinter", "PlaceableBlocks")]
    static void PlaceableBlocks(NwnxCall n)
    {
        bool blocks = n.PopInt() != 0;
        if (n.PopObject<Placeable>() is not { } p) { n.Push(2); return; }
        if (blocks) p.Locals.Ints.Remove(WorldObjects.WalkmeshBuilder.NoWalkmesh);
        else p.Locals.Ints[WorldObjects.WalkmeshBuilder.NoWalkmesh] = 1;
        WorldObjects.WalkmeshBuilder.Refresh(n.World, p);
        n.Push(1);
    }

    /// <summary>PickFacing (pops the facing of the last pick in degrees: what the client sent, else the picker's own).</summary>
    [NwnxFunc("OpenWinter", "PickFacing")]
    static void PickFacing(NwnxCall n) => n.Push(n.World.LastPickFacing);
}
