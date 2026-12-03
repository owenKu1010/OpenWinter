using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

public sealed partial class EffectSystem
{
    /// <summary>
    /// 接口 256 (<see cref="ForkTimeRewind"/>): puts back an effect the target had, the same effect (its id and link), with
    /// <paramref name="left"/> seconds to go if it is temporary. It is applied again (its visuals, an area of effect it
    /// made), without the immunity checks it passed when it first landed. A summoning whose creature is gone isn't.
    /// </summary>
    public bool Restore(GameObject target, Effect leaf, double left)
    {
        if (target.IsDestroyed || target.Effects.Contains(leaf) || !leaf.IsValid) return false;
        if (leaf.SummonedObject != GameObject.InvalidId && _world.Get(leaf.SummonedObject) == null) return false;
        var k = K;
        leaf.Target = target.Id;
        if (leaf.DurationType == k.Temporary) leaf.ExpiresAt = _world.RuleTime + Math.Max(0.05, left);
        target.Effects.Insert(EffectOrder.InsertAt(target.Effects, leaf.Type), leaf);
        _tracked.Add(target);
        _world.MarkChanged(target);
        Applying(leaf, target, () => WhileApplying(leaf, () => OnApplied(leaf, target)));
        if (!leaf.Hidden) Notify("effect-applied", target, Describe(k, leaf));
        return true;
    }
}
