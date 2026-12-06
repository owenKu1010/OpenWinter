using System.Numerics;
using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 417 item 13 (ghost sound, silent/minor/major image, programmed image: a picture or a sound that is not there). The
/// engine keeps a list of live illusions per area and tells the clients; what a script does to those who touch or
/// disbelieve one (a Will save, the image going pale) stays the spell's. <c>OpenWinter.Illusion</c> makes one at a place: kind
/// <c>image</c> (the text names a creature or placeable blueprint to draw there, or an appearance label) or <c>sound</c> (the text
/// names a sound resource, or says what is heard), a radius in metres it reaches, and how many seconds it lasts (0 until
/// <c>OpenWinter.IllusionEnd</c>). The area is sent an "illusion" notify <c>{id, caster, kind, x, y, z, text, radius, seconds}</c>
/// when it begins and an "illusion-end" notify <c>{id}</c> when it ends or runs out; a player who asks with an "illusions"
/// request (the client sends one on entering an area) is sent the ones still going in it (with the seconds left). An illusion that changes how a creature looks
/// is not made here: that is the per-viewer appearance (NWNX_Appearance). The client does not draw them yet. Both rule sets.
/// </summary>
public sealed class ForkIllusion : IWorldSystem
{
    public const string Begin = "illusion", End = "illusion-end", Ask = "illusions";
    public const string Image = "image", Sound = "sound";

    sealed class Live { public uint Id, Caster; public string Kind = "", Text = ""; public Vector3 At; public float Radius; public double Until; public Area Area = null!; }

    readonly World _world;
    readonly Dictionary<uint, Live> _live = new();
    uint _next = 1;

    public ForkIllusion(World world) => _world = world;

    public int Order => 106;

    static object Data(Live l, double now) => new
    {
        id = l.Id, caster = l.Caster, kind = l.Kind, x = l.At.X, y = l.At.Y, z = l.At.Z, text = l.Text, radius = l.Radius,
        seconds = l.Until <= 0 ? 0 : Math.Max(0.1, l.Until - now),
    };

    /// <summary>Starts an illusion; its id (1 up), -1 when the kind is not image or sound, 0 when the text is empty.</summary>
    public int Make(GameObject? caster, Area area, Vector3 at, string kind, string text, float radius, float seconds)
    {
        kind = kind.Trim().ToLowerInvariant();
        if (kind is not (Image or Sound)) return -1;
        text = text.Trim();
        if (text.Length == 0) return 0;
        var l = new Live
        {
            Id = _next++, Caster = caster?.Id ?? GameObject.InvalidId, Kind = kind, Text = text, At = at, Radius = Math.Clamp(radius, 0, 500),
            Until = seconds > 0 ? _world.Time + seconds : 0, Area = area,
        };
        _live[l.Id] = l;
        _world.Output?.Notify(Begin, area, Data(l, _world.Time));
        return (int)l.Id;
    }

    /// <summary>Ends one: true when it was going.</summary>
    public bool Finish(uint id)
    {
        if (!_live.Remove(id, out var l)) return false;
        _world.Output?.Notify(End, l.Area, new { id });
        return true;
    }

    /// <summary>The illusions going in an area.</summary>
    public IEnumerable<uint> In(Area area) => _live.Values.Where(l => l.Area == area).Select(l => l.Id);

    public void Step(float dt)
    {
        if (_live.Count == 0) return;
        foreach (var l in _live.Values.ToList())
            if (l.Until > 0 && _world.Time >= l.Until || !_world.Areas.Contains(l.Area)) Finish(l.Id);
    }

    [ClientRequest(Ask)]
    static void AskCall(Request r)
    {
        var sys = r.World.System<ForkIllusion>();
        if (r.Player.Area is not { } area) return;
        foreach (var l in sys._live.Values.Where(x => x.Area == area))
            r.World.Output?.Notify(Begin, area, Data(l, r.World.Time), r.Player);
    }

    /// <summary>Illusion (push the caster or the invalid object, a location, the kind "image" or "sound", the text, the radius in metres, the seconds; pops the id (1 up), 0 empty text, -1 bad kind, -2 no such place).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "Illusion")]
    static void MakeCall(Nwnx.NwnxCall n)
    {
        float seconds = n.PopFloat(), radius = n.PopFloat();
        string text = n.PopString(), kind = n.PopString();
        var at = n.PopLocation();
        var caster = n.PopObject<GameObject>();
        var area = n.World.Areas.FirstOrDefault(a => a.Id == at.Area);
        n.Push(area == null ? -2 : n.World.System<ForkIllusion>().Make(caster, area, at.Position, kind, text, radius, seconds));
    }

    /// <summary>IllusionEnd (push the id; pops 1 ended, 0 not going).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "IllusionEnd")]
    static void EndCall(Nwnx.NwnxCall n) => n.Push(n.PopInt() is > 0 and var id && n.World.System<ForkIllusion>().Finish((uint)id) ? 1 : 0);
}
