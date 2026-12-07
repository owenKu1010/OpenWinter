using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

/// <summary>Voice mimicry (request 695): <c>mimic-list</c> and <c>mimic-set {target}</c> (0: own voice), both answered by <c>mimic-list</c>.</summary>
public static class MimicRequests
{
    static void Answer(Request r)
    {
        var voices = r.World.System<ForkVoiceMimicry>();
        uint wearing = voices.Wearing(r.Player);
        r.World.Output?.Notify("mimic-list", r.Player, new
        {
            able = ForkVoiceMimicry.Able(r.Player),
            wearing,
            heard = voices.Heard(r.Player).Select(x => new { id = x.Id, name = x.Name }).ToArray(),
        }, r.Player);
    }

    [ClientRequest("mimic-list")]
    static void List(Request r) => Answer(r);

    [ClientRequest("mimic-set")]
    static void Set(Request r)
    {
        if (r.Element("target") is { ValueKind: System.Text.Json.JsonValueKind.Number })
            r.World.System<ForkVoiceMimicry>().Wear(r.Player, r.Id("target"));
        Answer(r);
    }
}
