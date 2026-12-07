using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public sealed partial class EffectSystem
{
    /// <summary>The id the next effect will follow (effects put on after this call have a higher UniqueId).</summary>
    public long LastId => _nextId;

    /// <summary>
    /// Makes the temporary effects a spell cast has put on anyone since <paramref name="afterId"/> last <paramref name="seconds"/> (Persistent Spell),
    /// and the area-effect objects that were not in <paramref name="knownAreas"/> before it (their effect ids aren't always numbered when they are made).
    /// </summary>
    public void Persist(long afterId, uint creator, int spell, float seconds, ISet<uint>? knownAreas = null)
    {
        foreach (var target in _tracked.ToList())
            foreach (var e in target.Effects)
                if (e.UniqueId > afterId && e.Creator == creator && e.SpellId == spell && e.DurationType == K.Temporary && e.Duration < seconds)
                {
                    e.Duration = seconds;
                    e.ExpiresAt = e.AppliedAt + seconds;
                }
        // The area-effect objects the spell made (a Fog, a Wall) and the auras it put on someone: they were created with the
        // spell's own duration, so they last a day from now.
        double windowEnd = _world.RuleTime + DelayedEffectSeconds;
        foreach (var aoe in _world.AllObjects.OfType<AreaOfEffect>().ToList())
            if ((knownAreas != null ? !knownAreas.Contains(aoe.Id) : aoe.EffectId > afterId) && aoe.Creator == creator && aoe.SpellId == spell && aoe.ExpiresAt > 0)
            {
                if (aoe.ExpiresAt < _world.RuleTime + seconds) aoe.ExpiresAt = _world.RuleTime + seconds;
                windowEnd = Math.Max(windowEnd, aoe.ExpiresAt);   // what the area applies to those inside, for as long as it stands
            }
        // What the spell's scripts put on someone later (a DelayCommand, an area's heartbeat) is persistent too, for as long as the window lasts.
        _persistWindows.RemoveAll(x => x.Until <= _world.RuleTime);
        _persistWindows.Add((creator, spell, windowEnd, seconds));
    }

    /// <summary>How long after a Persistent Spell goes off effects it applies from delayed scripts still last a day (when it made no area).</summary>
    public const double DelayedEffectSeconds = 12;

    readonly List<(uint Creator, int Spell, double Until, float Seconds)> _persistWindows = new();

    /// <summary>Lasts <paramref name="factor"/> times as long: the temporary effects (and area-effect objects) a spell cast has put on since <paramref name="afterId"/> (Extend Spell done by the engine).</summary>
    public void Stretch(long afterId, uint creator, int spell, float factor, ISet<uint>? knownAreas)
    {
        foreach (var target in _tracked.ToList())
            foreach (var e in target.Effects)
                if (e.UniqueId > afterId && e.Creator == creator && e.SpellId == spell && e.DurationType == K.Temporary)
                {
                    e.Duration *= factor;
                    e.ExpiresAt = e.AppliedAt + e.Duration;
                }
        foreach (var aoe in _world.AllObjects.OfType<AreaOfEffect>().ToList())
            if ((knownAreas != null ? !knownAreas.Contains(aoe.Id) : aoe.EffectId > afterId) && aoe.Creator == creator && aoe.SpellId == spell && aoe.ExpiresAt > 0)
                aoe.ExpiresAt = _world.RuleTime + (aoe.ExpiresAt - _world.RuleTime) * factor;
    }

    /// <summary>
    /// Extend Spell done by the engine on what <see cref="Stretch"/> couldn't see yet: an effect the cast's script made and
    /// a delayed command applies later. What an area puts on those inside keeps its own time.
    /// </summary>
    static void StretchLanding(Scripting.Effect leaf)
    {
        if (leaf.OfArea || leaf.Cast is not { Longer: > 1f and var factor, Returned: true }) return;
        leaf.Duration *= factor;
        leaf.ExpiresAt = leaf.AppliedAt + leaf.Duration;
    }

    /// <summary>A plain cast of the same spell by the same caster ends the earlier Persistent one's window.</summary>
    public void EndPersistWindow(uint creator, int spell) => _persistWindows.RemoveAll(x => x.Creator == creator && x.Spell == spell);

    /// <summary>A temporary effect landing inside a Persistent Spell's window lasts the window's seconds.</summary>
    void PersistLanding(Scripting.Effect leaf)
    {
        if (_persistWindows.Count == 0 || leaf.SpellId < 0) return;
        foreach (var w in _persistWindows)
            if (w.Until > _world.RuleTime && w.Creator == leaf.Creator && w.Spell == leaf.SpellId && leaf.Duration < w.Seconds)
            {
                leaf.Duration = w.Seconds;
                leaf.ExpiresAt = leaf.AppliedAt + w.Seconds;
            }
    }
}
