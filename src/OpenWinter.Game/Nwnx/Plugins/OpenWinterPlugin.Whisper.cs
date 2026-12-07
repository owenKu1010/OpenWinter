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

public static partial class OpenWinterPlugin
{
    /// <summary>
    /// CannotTarget (push the creature barred, the one it can't target, the seconds (0 or less lifts it); pops 1 when done):
    /// request 721. The wrapper pushes in reverse, so the creature pops first.
    /// </summary>
    [NwnxFunc("OpenWinter", "CannotTarget")]
    static void CannotTarget(NwnxCall n)
    {
        var who = n.PopObject<Creature>();
        var whom = n.PopObject();
        float seconds = n.PopFloat();
        n.Push(who != null && whom != null && Combat.ForkCannotTarget.Set(n.World, who, whom, seconds) ? 1 : 0);
    }

    /// <summary>
    /// QuickRecovery (push the creature; pops 0 not stunned or dazed, 1 recovered, 2 the save failed, 3 its move action is spent):
    /// request 702.
    /// </summary>
    [NwnxFunc("OpenWinter", "QuickRecovery")]
    static void QuickRecovery(NwnxCall n) =>
        n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkAberrantFeats.QuickRecovery(n.World, c) : 0);

    /// <summary>
    /// MimicVoice (push the creature and the one to imitate; OBJECT_INVALID for its own voice; pops 1 done, 0 no such power or never
    /// heard): request 695, for monsters' scripts. Players use /mimic.
    /// </summary>
    [NwnxFunc("OpenWinter", "MimicVoice")]
    static void MimicVoice(NwnxCall n)
    {
        var target = n.PopObject<Creature>();
        var speaker = n.PopObject<Creature>();
        n.Push(speaker != null && n.World.System<Rules.ForkVoiceMimicry>().Wear(speaker, target?.Id ?? 0) ? 1 : 0);
    }

    /// <summary>
    /// MessageLink (push the caster, the target, the seconds and the most it may have linked; pops 1 linked, 4 the time started over,
    /// 2 it has that many already, 3 a bad argument, 5 classic rules): the Message spell (request 457). While it lasts a line the
    /// caster whispers goes to those linked and to nobody else, and theirs back to the caster.
    /// </summary>
    [NwnxFunc("OpenWinter", "MessageLink")]
    static void MessageLink(NwnxCall n)
    {
        int max = n.PopInt();
        float seconds = n.PopFloat();
        var target = n.PopObject<Creature>();
        var caster = n.PopObject<Creature>();
        n.Push(caster == null || target == null ? Rules.ForkMessageLink.Bad : Rules.ForkMessageLink.Link(n.World, caster, target, seconds, max));
    }

    /// <summary>MessageLinked (push the creature; pops how many it is linked to now).</summary>
    [NwnxFunc("OpenWinter", "MessageLinked")]
    static void MessageLinked(NwnxCall n) => n.Push(n.PopObject<Creature>() is { } c ? Rules.ForkMessageLink.Linked(n.World, c).Count : 0);
}
