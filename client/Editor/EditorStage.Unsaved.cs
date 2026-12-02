using System.Collections.Concurrent;
using OpenWinter.Aurora.Resources;

namespace OpenWinter.Client.Editor;

/// <summary>
/// Area files as the editor has them now, read before the module file's: an area that was
/// added or resized and not saved yet is not in the file as it is to be shown.
/// </summary>
public partial class EditorStage
{
    sealed class UnsavedFiles : IResourceSource
    {
        public readonly ConcurrentDictionary<ResKey, byte[]> Files = new();
        public string Description => "editor: unsaved area files";
        public bool Contains(ResKey key) => Files.ContainsKey(key);
        public byte[]? Read(ResKey key) => Files.GetValueOrDefault(key);
        public IEnumerable<ResKey> Keys => Files.Keys;
    }

    readonly UnsavedFiles _unsaved = new();

    /// <summary>Gives the view a file's present content, to be read in place of what the module file holds.</summary>
    public void SetUnsaved(string resref, ushort type, byte[] data) => _unsaved.Files[ResKey.Of(resref, type)] = data;

    /// <summary>How many tiles wide and deep the area on show is; null when none is.</summary>
    public (int Width, int Height)? ShownSize => _plan == null ? null : (_plan.Area.Width, _plan.Area.Height);

    /// <summary>Moves what the camera looks at with ground that moved: metres east and north.</summary>
    public void Shift(float east, float north)
    {
        _target += new Godot.Vector3(east, 0, -north);
        Place();
    }
}
