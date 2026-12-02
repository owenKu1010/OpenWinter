using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// 接口 264: hidden signs of life (XPH suspend life: powers that detect life or thoughts can't tell the creature is
/// alive) and a script that runs when a tagged effect ends. A creature with the local int OW_HIDE_LIFE, or an effect
/// tagged OW_HIDE_LIFE, reads as not alive and without thoughts to whatever asks <see cref="Hidden"/> (the scripts
/// of detect powers ask it; the engine has no such sense of its own). And any object's local string
/// OW_EFFECT_END_&lt;tag&gt; names a script that runs on it when its last effect with that tag goes, however it goes
/// (it ran out, dispel magic took it, a script removed it); the local int OW_EFFECT_END_EARLY on it is then 1 when
/// the effect went before its time, 0 when it ran out. Both rule sets alike.
/// </summary>
public static class ForkLifeSigns
{
    public const string Name = "OW_HIDE_LIFE", EndPrefix = "OW_EFFECT_END_", EarlyLocal = "OW_EFFECT_END_EARLY";

    /// <summary>Test hook: an end script is about to run (the object, the script, whether the effect went early).</summary>
    public static Action<GameObject, string, bool>? Ended;

    static readonly ConditionalWeakTable<World, HashSet<(uint, string)>> _pending = new();

    /// <summary>Whether the creature's signs of life and thoughts are hidden.</summary>
    public static bool Hidden(Creature c) => ForkSenses.Named(c, Name) > 0;

    /// <summary>An effect left the object: its tag's end script runs once the last effect with that tag is gone.</summary>
    public static void Removed(World w, Effect e, GameObject target)
    {
        if (e.Tag.Length == 0 || target.IsDestroyed || target.Locals.Strings.Count == 0
            || !target.Locals.Strings.TryGetValue(EndPrefix + e.Tag, out var script) || script.Length == 0) return;
        string tag = e.Tag;
        if (!_pending.GetValue(w, _ => new()).Add((target.Id, tag))) return;   // the parts of one link: once
        bool early = !(e.ExpiresAt > 0 && w.RuleTime >= e.ExpiresAt);
        w.After(0, () =>
        {
            _pending.GetValue(w, _ => new()).Remove((target.Id, tag));
            if (target.IsDestroyed) return;
            foreach (var x in target.Effects) if (x.Tag == tag) return;   // another one with the tag is still on it
            target.Locals.Ints[EarlyLocal] = early ? 1 : 0;
            Ended?.Invoke(target, script, early);
            w.Scripts?.Run(script, target.Id);
        }, persist: false);
    }
}
