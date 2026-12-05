using OpenWinter.Game.Areas;
using OpenWinter.Game.Objects;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>What a spell that changes the ground or throws a voice needs (request 415).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>TerrainMark (push the area; pops the mark number of the tiles as they are now, 0 for no area).</summary>
    [NwnxFunc("OpenWinter", "TerrainMark")]
    static void TerrainMark(NwnxCall n) => n.Push(n.PopObject<Area>() is { } area ? AreaInstancing.MarkTerrain(area) : 0);

    /// <summary>TerrainRevert (push the area, then the mark; pops 1 the tiles are back as the mark had them and the mark is gone, -1 no such mark, 2 not an area).</summary>
    [NwnxFunc("OpenWinter", "TerrainRevert")]
    static void TerrainRevert(NwnxCall n)
    {
        int mark = n.PopInt();
        n.Push(n.PopObject<Area>() is { } area ? AreaInstancing.RevertTerrain(n.World, area, mark) : 2);
    }

    /// <summary>TerrainForget (push the area, then the mark; pops 1 forgotten without changing the area, -1 no such mark, 2 not an area).</summary>
    [NwnxFunc("OpenWinter", "TerrainForget")]
    static void TerrainForget(NwnxCall n)
    {
        int mark = n.PopInt();
        n.Push(n.PopObject<Area>() is { } area ? AreaInstancing.ForgetTerrain(area, mark) : 2);
    }

    /// <summary>
    /// SpeakFrom (push the speaker, a location, the text, the volume TALKVOLUME_*; pops 1 spoken, 2 not an object or not a
    /// place in its area, 0 the text is empty). The line is the speaker's own (its name, the chat's scripts and
    /// languages), heard by whoever is in range of the place instead of the speaker, and an area "speech-at" notify
    /// {speaker, x, y, z, text, volume} goes first so that a client can put the bubble there (request 415, ventriloquism).
    /// </summary>
    [NwnxFunc("OpenWinter", "SpeakFrom")]
    static void SpeakFrom(NwnxCall n)
    {
        int volume = n.PopInt();
        string text = n.PopString();
        var at = n.PopLocation();
        var speaker = n.PopObject<GameObject>();
        if (speaker == null || speaker.Area == null || at.Area != speaker.Area.Id) { n.Push(2); return; }
        if (text.Length == 0) { n.Push(0); return; }
        n.World.Output?.Notify("speech-at", speaker, new { speaker = speaker.Id, x = at.Position.X, y = at.Position.Y, z = at.Position.Z, text, volume });
        var home = speaker.Position;
        speaker.Position = at.Position;
        try { n.World.Speak(speaker, text, volume); }
        finally { speaker.Position = home; }
        n.Push(1);
    }
}
