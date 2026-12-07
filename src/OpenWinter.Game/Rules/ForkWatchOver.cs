using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 780 (BoED sacred watcher, "ward"): a watcher always knows where its ward is and how it fares: whole, wounded,
/// unable to act, unconscious or dead. The watcher's object local <see cref="Local"/> names the ward; it is told when that
/// changes. Going to the ward and scrying on it are abilities of the template's own. Tabletop rules.
/// </summary>
public sealed class ForkWatchOver(World world) : IWorldSystem
{
    public const string Local = "OW_WATCHED";
    public const int Whole = 0, Wounded = 1, Unable = 2, Unconscious = 3, Dead = 4;
    static readonly string[] Words = ["安然无恙", "受了伤", "无法行动", "失去意识", "已经死亡"];

    float _wait;
    readonly Dictionary<uint, (uint Ward, int State)> _last = new();

    public static int StateOf(Creature ward) =>
        ward.IsDead ? Dead
        : ward.CurrentHitPoints <= 0 || CombatVision.Has(ward, CombatK.EffectSleep) ? Unconscious
        : CombatVision.Helpless(ward) ? Unable
        : ward.CurrentHitPoints < ward.MaxHitPoints ? Wounded : Whole;

    public void Step(float dt)
    {
        if ((_wait += dt) < 1f) return;
        _wait = 0;
        if (!ForkClassRules.Pnp(world)) return;
        foreach (var watcher in world.AllObjects.OfType<Creature>().Where(c => c.HasPlayer).ToList()) Look(watcher);
    }

    /// <summary>Tells the watcher how its ward fares if that has changed since last told; the state, -1 with no ward.</summary>
    public int Look(Creature watcher)
    {
        if (!watcher.Locals.Objects.TryGetValue(Local, out uint id) || world.Get<Creature>(id) is not { } ward) { _last.Remove(watcher.Id); return -1; }
        int state = StateOf(ward);
        if (_last.TryGetValue(watcher.Id, out var was) && was == (id, state)) return state;
        _last[watcher.Id] = (id, state);
        string where = ward.Area is { } area ? area.Name.Resolve(world.Resources.Talk) is { Length: > 0 } n ? n : area.Tag : "";
        world.Output?.SendMessage(watcher, $"你守护的{ward.Name.Resolve(world.Resources.Talk)}：{Words[state]}{(where.Length > 0 ? "（" + where + "）" : "")}。");
        return state;
    }
}
