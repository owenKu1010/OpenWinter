using System.Collections.Concurrent;
using OpenWinter.Aurora.Formats;

namespace OpenWinter.Aurora.Resources;

/// <summary>
/// Replacing resources while running (a fork addition, for the built-in toolset's "try it" and for editing a script,
/// a conversation or a table without loading the module again). A replacement is held in memory ahead of every
/// source, the engine's TEMP: templates included. What is replaced is read anew the next time it is asked for:
/// a 2DA or tileset from this manager, a script the next time it runs (the world's script host listens to
/// <see cref="Changed"/>), a conversation or a blueprint the next time one is opened or made. What was already built
/// from the old bytes stays as it is: creatures in play, loaded areas, rule data worked out from a table.
/// Call these on the world's thread; <see cref="Changed"/> is raised on the caller's.
/// </summary>
public sealed partial class ResMan
{
    readonly ConcurrentDictionary<ResKey, byte[]> _replaced = new();

    /// <summary>A resource was replaced, put back, or reported changed with <see cref="Invalidate"/>.</summary>
    public event Action<ResKey>? Changed;

    /// <summary>The resources that have a replacement now.</summary>
    public IReadOnlyCollection<ResKey> Replaced => _replaced.Keys.ToList();

    /// <summary>
    /// Every lookup of this resource reads <paramref name="bytes"/> from now on; null takes the replacement away, and
    /// the sources are read again. Raises <see cref="Changed"/>.
    /// </summary>
    public void Replace(string resref, ushort type, byte[]? bytes)
    {
        if (resref.Length == 0) return;
        var key = ResKey.Of(resref, type);
        if (bytes == null) { if (!_replaced.TryRemove(key, out _)) return; }
        else _replaced[key] = bytes;
        Invalidate(key);
    }

    /// <summary>
    /// A source changed this resource by itself (a file written into a module folder, say): the cached table of that
    /// name is dropped and <see cref="Changed"/> is raised.
    /// </summary>
    public void Invalidate(ResKey key)
    {
        if (key.Type == ResType.TwoDA) _twoDAs.TryRemove(key.ResRef, out _);
        if (key.Type == ResType.Set) _tilesets.TryRemove(key.ResRef, out _);
        Changed?.Invoke(key);
    }

    /// <summary>
    /// Puts another custom talk table (the bytes of a .tlk; null for none) beside the base one. Strings overridden
    /// with SetTlkOverride stay overridden.
    /// </summary>
    public void SetTalk(byte[]? customTlk)
    {
        var talk = new TalkTable(File.Exists(Paths.BaseTlk) ? File.ReadAllBytes(Paths.BaseTlk) : null, customTlk);
        foreach (var (strref, text) in Talk.Overrides) talk.SetOverride(strref, text);
        Talk = talk;
    }
}
