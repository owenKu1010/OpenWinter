using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Players;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 417 item 12 (arcane eye, clairaudience/clairvoyance, a familiar's or sensor's eyes): a second viewpoint for a player.
/// What the eyes perceive is already shown to the player while their local object OW_SEES_WITH names them (see
/// <see cref="ForkSeesWith"/>); this tells the client where the eyes are, so it can draw a second view or move the camera
/// there. The "viewpoint" notify goes to that player only: <c>{eye, x, y, z, facing}</c> (the eye's id, its place with the
/// height it hangs at, the way it faces in degrees) when the eyes are set, when they move more than a quarter of a metre or
/// turn, and <c>{eye: 0}</c> once they are not any more (set no more, dead, in another area). It is also sent in answer to a
/// "viewpoint" request. The client does not draw it yet. Both rule sets.
/// </summary>
public sealed class ForkViewpoint : IWorldSystem
{
    public const string NotifyKind = "viewpoint";
    const float Interval = 0.5f, Moved = 0.25f, Turned = 5f;
    readonly World _world;
    readonly Dictionary<uint, (uint Eye, Vector3 At, float Facing)> _sent = new();
    float _timer;

    public ForkViewpoint(World world) => _world = world;

    public int Order => 105;

    /// <summary>The notify's data for a player now: where the eyes are (<c>eye</c> 0 when it has none).</summary>
    public static object Describe(World w, Creature pc)
    {
        if (ForkSeesWith.Eyes(w, pc) is not { } eye) return new { eye = 0u };
        var at = eye.Position + new Vector3(0, 0, eye.FlightAltitude);
        return new { eye = eye.Id, x = at.X, y = at.Y, z = at.Z, facing = eye.FacingDegrees };
    }

    void Send(Creature pc, bool always)
    {
        var eye = ForkSeesWith.Eyes(_world, pc);
        var now = eye == null ? (0u, Vector3.Zero, 0f) : (eye.Id, eye.Position + new Vector3(0, 0, eye.FlightAltitude), eye.FacingDegrees);
        bool had = _sent.TryGetValue(pc.Id, out var was);
        if (!always)
        {
            if (!had && eye == null) return;
            if (had && was.Eye == now.Item1 && Vector3.Distance(was.At, now.Item2) < Moved && MathF.Abs(was.Facing - now.Item3) < Turned) return;
        }
        if (eye == null) _sent.Remove(pc.Id); else _sent[pc.Id] = now;
        _world.Output?.Notify(NotifyKind, pc, Describe(_world, pc), pc);
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0 || _world.Output == null) return;
        _timer = Interval;
        var live = new HashSet<uint>();
        foreach (var pc in _world.ConnectedPCs.ToList())
        {
            if (pc.IsDestroyed || pc.IsDMAvatar || !pc.HasPlayer) continue;
            live.Add(pc.Id);
            Send(pc, false);
        }
        foreach (var id in _sent.Keys.ToList()) if (!live.Contains(id)) _sent.Remove(id);
    }

    [ClientRequest(NotifyKind)]
    static void Ask(Request r) => r.World.System<ForkViewpoint>().Send(r.Player, true);
}
