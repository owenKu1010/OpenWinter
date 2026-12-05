using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>One-way messages (request 455 (3), Sending and Mass Sending): a line only the one it is for sees.</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>
    /// SendWhisper (push the speaker, the listener, the text and whether any distance will do; pops 1 delivered, 2 a bad argument,
    /// 3 the listener has no player to read it, 4 too far: without "any distance" both have to be in the same area). Nobody else
    /// sees the line, no link between the two is opened; the sender gets nothing back.
    /// </summary>
    [NwnxFunc("OpenWinter", "SendWhisper")]
    static void SendWhisper(NwnxCall n)
    {
        bool any = n.PopInt() != 0;
        string text = n.PopString();
        var to = n.PopObject<Creature>();
        var from = n.PopObject<Creature>();
        if (from == null || to == null || text.Length == 0) { n.Push(2); return; }
        var player = Players.FamiliarPossession.Told(to)?.Creature;
        if (player == null) { n.Push(3); return; }
        if (!any && (from.Area == null || from.Area != to.Area)) { n.Push(4); return; }
        n.World.Output?.SendMessage(player, $"{(from.DisplayName(n.World.Resources.Talk) is { Length: > 0 } name ? name : from.Tag)}：{text}");
        n.Push(1);
    }
}
