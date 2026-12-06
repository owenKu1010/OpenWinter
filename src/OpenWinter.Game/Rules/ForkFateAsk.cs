using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Asking the player before a Fate's Proof is used (request 100, <see cref="ForkLuck.FateWhen"/> 3). The combat system holds the blow
/// on a player with Fate's Proof for <see cref="ForkLuck.FateAskSeconds"/> and calls <see cref="Ask"/>: the player's client gets a
/// <c>fate-ask</c> notify {attacker, name, amount, seconds} and answers with the request <c>fate-answer</c> {use}. An answer, or the
/// time running out (counted as no), calls the continuation once. A second ask on the same player while one is open is refused at once.
/// </summary>
public sealed class ForkFateAsk : IWorldSystem
{
    readonly World _w;
    readonly Dictionary<uint, Action<bool>> _open = new();
    public int Order => 103;
    public ForkFateAsk(World w) => _w = w;
    public void Step(float dt) { }

    /// <summary>Whether this player has an ask open.</summary>
    public bool IsOpen(Creature c) => _open.ContainsKey(c.Id);

    /// <summary>Asks the player; <paramref name="done"/> gets true to use Fate's Proof, false not to (declined, timed out or already asking).</summary>
    public void Ask(Creature c, Creature attacker, int amount, Action<bool> done)
    {
        if (_open.ContainsKey(c.Id) || _w.Output == null) { done(false); return; }
        _open[c.Id] = done;
        _w.Output.Notify("fate-ask", c, new { attacker = attacker.Id, name = attacker.Name.Resolve(_w.Resources.Talk), amount, seconds = ForkLuck.FateAskSeconds }, c);
        _w.After(ForkLuck.FateAskSeconds, () => Answer(c, false, timedOut: done));
    }

    /// <summary>The player's answer (what the request <c>fate-answer</c> calls).</summary>
    public void Respond(Creature c, bool use) => Answer(c, use);

    void Answer(Creature c, bool use, Action<bool>? timedOut = null)
    {
        if (!_open.TryGetValue(c.Id, out var done) || (timedOut != null && !ReferenceEquals(timedOut, done))) return;   // answered already, or a newer ask
        _open.Remove(c.Id);
        done(use);
    }

    [ClientRequest("fate-answer")]
    static void AnswerRequest(Request r)
    {
        if (r.Player is { HasPlayer: true } c) r.World.System<ForkFateAsk>().Answer(c, r.Bool("use"));
    }

    /// <summary>The standing answer for saves (a save can't wait for the player): {use} true/false, kept in <see cref="ForkLuck.FateSaveUse"/>.</summary>
    [ClientRequest("fate-save")]
    static void SaveRequest(Request r)
    {
        if (r.Player is not { HasPlayer: true } c) return;
        c.Locals.Ints[ForkLuck.FateSaveUse] = r.Bool("use") ? 1 : 0;
        c.Locals.Touch(ForkLuck.FateSaveUse);
        foreach (var (name, field) in new[] { (ForkLuck.FateSaveMaxMiss, "maxMiss"), (ForkLuck.FateSaveMinDc, "minDc") })
            if (r.Element(field) != null) { c.Locals.Ints[name] = Math.Clamp(r.Int(field), 0, 100); c.Locals.Touch(name); }
    }
}
