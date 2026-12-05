using System.Runtime.CompilerServices;
using System.Text.Json;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Players;

/// <summary>
/// The languages a player's character can speak, for the client's chat bar (request 405). A "speech" notify to each player:
/// sent when the player joins and on entering an area, then whenever it changes (a language learnt or lost, the usual one
/// changed, tongues beginning or ending, the language rules switched). <c>on</c> false (classic rules, or the language
/// sub-rule off) means no menu: <c>usual</c> -1, no languages, <c>lie</c> false. Nothing is sent without an output.
/// </summary>
public sealed class SpeechFeed : IWorldSystem
{
    const float Interval = 0.5f;

    readonly World _world;
    readonly ConditionalWeakTable<PlayerSession, Last> _last = new();
    float _timer;
    sealed class Last { public string Key = ""; }

    public SpeechFeed(World world) { _world = world; }

    public int Order => 100;

    /// <summary>Sends the payload again at the next update: the session has a fresh area.</summary>
    public void Resend(PlayerSession session, bool now = true)
    {
        if (_last.TryGetValue(session, out var last)) last.Key = "";
        if (now) _timer = 0;
    }

    /// <summary>The payload: <c>{ on, usual, languages: [{row, name}], lie }</c>; only the languages the creature can speak.</summary>
    public static object Data(World w, Objects.Creature c)
    {
        if (!w.Pnp(PnpRule.Languages)) return new { on = false, usual = -1, languages = new List<object>(), lie = false };
        var table = w.Resources.TwoDA("fork_language");
        var languages = new List<object>();
        for (int row = 0; row < Math.Min(table.RowCount, ForkLanguages.MaxLanguages); row++)
            if (ForkLanguages.CanSpeak(w, c, row)) languages.Add(new { row, name = ForkLanguages.Name(w, row) });
        return new { on = true, usual = ForkLanguages.Speaking(w, c), languages, lie = !ForkTruthZones.CannotLie(w, c) };
    }

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0 || _world.Output == null) return;
        _timer = Interval;
        foreach (var pc in _world.ConnectedPCs.ToList())
        {
            if (FamiliarPossession.SessionOf(pc) is not { } session) continue;
            var json = JsonSerializer.Serialize(Data(_world, pc));
            var last = _last.GetOrCreateValue(session);
            if (last.Key == json) continue;
            last.Key = json;
            _world.Output.Notify("speech", pc, JsonDocument.Parse(json).RootElement, pc);
        }
    }
}
