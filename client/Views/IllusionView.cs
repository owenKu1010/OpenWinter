using System.Text.Json;
using Godot;
using OpenWinter.Client.Gameplay;
using OpenWinter.Net;

namespace OpenWinter.Client.Views;

/// <summary>
/// Figments with no object behind them (request 417 item 13, OpenWinter.Illusion): an image (Silent Image, Programmed
/// Image…) or a sound (Ghost Sound…) the spell script made at a place. The server keeps them and tells the area:
/// <c>illusion</c> {id, caster, kind, x, y, z, text, radius, seconds} and <c>illusion-end</c> {id}; on entering an area
/// the client asks <c>illusions</c> for those still going. An image's <c>text</c> is the blueprint (a creature .utc) or an
/// appearance.2da row to draw, standing there idle; a sound's is a sound resource, played from that place, or else the
/// words heard, shown there as speech. Seeing through one is the script's business: here it is simply drawn.
/// Lives in area space (Z up) under the session's space node.
/// </summary>
public partial class IllusionView : Node3D
{
    public required ClientSession Session;
    /// <summary>Shows words at a place (the speech layer's SayAt).</summary>
    public Action<Vector3, string>? SayAt;

    readonly Dictionary<int, Node3D> _shown = new();
    public IReadOnlyDictionary<int, Node3D> Shown => _shown;

    public override void _Ready()
    {
        Name = "Illusions";
        Session.NotifyReceived += OnNotify;
        Session.AreaLoading += _ => Clear();
        Session.AreaLoaded += () => Session.Request("illusions");
    }

    void Clear()
    {
        foreach (var n in _shown.Values) if (IsInstanceValid(n)) n.QueueFree();
        _shown.Clear();
    }

    void OnNotify(NotifyMessage m)
    {
        if (m.Kind is not ("illusion" or "illusion-end")) return;
        using var doc = JsonDocument.Parse(m.Json);
        var d = doc.RootElement;
        int id = d.TryGetProperty("id", out var i) && i.TryGetInt32(out int n) ? n : 0;
        if (_shown.Remove(id, out var old) && IsInstanceValid(old)) old.QueueFree();
        if (m.Kind == "illusion-end") return;
        static float F(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.TryGetSingle(out float f) ? f : 0;
        var at = new Vector3(F(d, "x"), F(d, "y"), F(d, "z"));
        string kind = d.TryGetProperty("kind", out var k) ? k.GetString() ?? "" : "";
        string text = d.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
        float seconds = F(d, "seconds");
        var node = kind == "sound" ? Sound(at, text) : Image(id, at, text);
        if (node == null) return;
        AddChild(node);
        _shown[id] = node;
        if (seconds > 0)
            GetTree().CreateTimer(seconds).Timeout += () => { if (_shown.GetValueOrDefault(id) == node) { _shown.Remove(id); node.QueueFree(); } };
        GD.Print($"[illusion] {id} {kind} \"{text}\" at {at}");
    }

    /// <summary>An image: the creature the text names (a blueprint, or an appearance row), idle where the caster put it.</summary>
    Node3D? Image(int id, Vector3 at, string text)
    {
        if (Session.Content is not { } content) return null;
        Appearance? look = int.TryParse(text, out int row) ? new Appearance { Type = row } : UI.DM.DmCreatureLook.FromUtc(content, text);
        if (look == null) { GD.PrintErr($"[illusion] {id}: nothing to draw for \"{text}\""); return null; }
        var spawn = new SpawnMessage
        {
            ObjectId = 0x7FFF0000u + (uint)(id & 0xFFFF), Kind = ObjectKind.Creature, Tag = "illusion", Name = "", Appearance = look,
            Position = new System.Numerics.Vector3(at.X, at.Y, at.Z), Facing = 0,
        };
        return CreatureView.Create(spawn, content);
    }

    /// <summary>A sound: the resource played from the place; or, when the text isn't one, the words shown there.</summary>
    Node3D? Sound(Vector3 at, string text)
    {
        var holder = new Node3D { Position = at, Name = "IllusionSound" };
        if (Session.Content?.Audio.Get(text) is { } stream)
        {
            var player = new AudioStreamPlayer3D { Stream = stream, Bus = Preferences.AudioBuses.Effects3D, UnitSize = 8, MaxDistance = 50, Autoplay = true };
            holder.AddChild(player);
        }
        else if (text.Length > 0) SayAt?.Invoke(at, text);
        return holder;
    }
}
