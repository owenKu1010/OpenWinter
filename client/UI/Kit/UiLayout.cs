using System.Text.Json;
using OpenWinter.Client.Gameplay;
using Godot;

namespace OpenWinter.Client.UI.Kit;

/// <summary>
/// Where the player has put the in-game interface, saved in user://ui-layout.json. Windows keep a screen position;
/// HUD pieces keep how far they were moved from their default place, so they stay by their screen anchor at other
/// resolutions. HUD pieces move only in the arrange mode (game menu): normally they take clicks themselves.
/// </summary>
public static class UiLayout
{
    const string FilePath = "user://ui-layout.json";

    /// <summary>A HUD piece: its node and the place it was built at.</summary>
    public sealed class Piece
    {
        public required string Key, Title;
        public required Control Node;
        public Vector2 Min, Max;   // default offsets: (left, top) and (right, bottom)

        /// <summary>What the player sees of it: a holder is often larger (or smaller) than what is in it.</summary>
        public Rect2 Bounds()
        {
            Rect2? union = null;
            if (Node is Container)
                foreach (var child in Node.GetChildren().OfType<Control>())
                    if (child.Visible && child.Size.X > 1 && child.Size.Y > 1) union = union?.Merge(child.GetGlobalRect()) ?? child.GetGlobalRect();
            var r = union ?? Node.GetGlobalRect();
            // Something empty just now (no target, no messages) still has to be grabbable.
            return new Rect2(r.Position, new Vector2(Math.Max(r.Size.X, 160), Math.Max(r.Size.Y, 36)));
        }

        public Vector2 Moved => new(Node.OffsetLeft - Min.X, Node.OffsetTop - Min.Y);

        public void Place(Vector2 moved)
        {
            Node.OffsetLeft = Min.X + moved.X; Node.OffsetRight = Max.X + moved.X;
            Node.OffsetTop = Min.Y + moved.Y; Node.OffsetBottom = Max.Y + moved.Y;
        }
    }

    static readonly List<Piece> Pieces_ = new();
    static Dictionary<string, float[]>? _saved;

    /// <summary>Opens the arrange mode (set by the HUD).</summary>
    public static Action? Arrange;

    public static IReadOnlyList<Piece> Pieces
    {
        get
        {
            Pieces_.RemoveAll(p => !GodotObject.IsInstanceValid(p.Node));
            return Pieces_;
        }
    }

    static Dictionary<string, float[]> Saved => _saved ??= Load();

    static Dictionary<string, float[]> Load()
    {
        try
        {
            if (!Settings.Locked && Godot.FileAccess.FileExists(FilePath)
                && JsonSerializer.Deserialize<Dictionary<string, float[]>>(Godot.FileAccess.GetFileAsString(FilePath)) is { } read) return read;
        }
        catch (JsonException) { GD.PrintErr("[ui] ui-layout.json is not valid; using the default layout"); }
        return new();
    }

    public static Vector2? Get(string key) => Saved.GetValueOrDefault(key) is { Length: 2 } v ? new Vector2(v[0], v[1]) : null;

    public static void Set(string key, Vector2 value)
    {
        Saved[key] = [value.X, value.Y];
        Write();
    }

    static void Write()
    {
        if (Settings.Locked) return;
        using var f = Godot.FileAccess.Open(FilePath, Godot.FileAccess.ModeFlags.Write);
        f?.StoreString(JsonSerializer.Serialize(Saved));
    }

    /// <summary>Makes a HUD piece movable; call once it has its default anchors and offsets.</summary>
    public static void Register(string key, string title, Control node)
    {
        Pieces_.RemoveAll(p => p.Key == key);
        var piece = new Piece { Key = key, Title = title, Node = node, Min = new(node.OffsetLeft, node.OffsetTop), Max = new(node.OffsetRight, node.OffsetBottom) };
        Pieces_.Add(piece);
        if (Get("hud:" + key) is { } moved) piece.Place(moved);
    }

    /// <summary>Puts every HUD piece back where it was built and forgets the windows' places and sizes.</summary>
    public static void ResetAll()
    {
        foreach (var p in Pieces) p.Place(Vector2.Zero);
        Saved.Clear();
        Write();
        foreach (var w in WindowStack.Windows.ToArray()) w.ResetZoom();
        foreach (var w in Classic.ClassicWindow.OpenWindows.ToArray()) w.ResetZoom();
    }

    /// <summary>Where a panel of this size lands when dragged to <paramref name="at"/>; Shift turns snapping off.</summary>
    public static SnapResult Snap(Rect2 moving, Vector2 at, IEnumerable<Rect2> others, Vector2 screen) =>
        PanelSnap.Move(Box(new Rect2(at, moving.Size)), others.Select(Box).ToList(), screen.X, screen.Y, snap: !Input.IsKeyPressed(Key.Shift));

    static PanelBox Box(Rect2 r) => new(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y);
}
