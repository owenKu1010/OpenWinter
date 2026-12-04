namespace OpenWinter.Game.Rules;

/// <summary>
/// The module hears of a full-moon night starting and ending (request 365 part 5, involuntary shapechanging of lycanthropes;
/// tabletop rules only, nothing under OW_RULES_CLASSIC). The module int <see cref="StateLocal"/> is 1 during a full-moon
/// night (<see cref="ForkMoon.IsFullNight"/>), else 0; when it changes the script named by the module string
/// <see cref="ScriptLocal"/> runs with the module as OBJECT_SELF, once, after the int has its new value, so the script
/// reads OW_IsFullMoonNight() or the int to tell entering from leaving. The script goes through the creatures it cares about
/// itself (the shift and the Control Shape check are the module's rules). The state lives in the module, so a saved game
/// loaded in the middle of a night does not fire again; one that was saved on the other side of a change fires once.
/// </summary>
public sealed class ForkMoonEvents : IWorldSystem
{
    public const string StateLocal = "OW_MOON_NIGHT", ScriptLocal = "OW_ON_MOON_NIGHT";
    const float Interval = 0.5f;

    readonly World _world;
    float _timer;

    public ForkMoonEvents(World world) { _world = world; }

    public int Order => 101;

    public void Step(float dt)
    {
        _timer -= dt;
        if (_timer > 0) return;
        _timer = Interval;
        if (_world.ClassicRules) return;
        int now = ForkMoon.IsFullNight(_world) ? 1 : 0;
        var ints = _world.Module.Locals.Ints;
        if (ints.GetValueOrDefault(StateLocal) == now) return;
        ints[StateLocal] = now;
        if (_world.Scripts != null && _world.Module.Locals.Strings.GetValueOrDefault(ScriptLocal) is { Length: > 0 } script)
            _world.Scripts.Run(script, _world.Module.Id);
    }
}
