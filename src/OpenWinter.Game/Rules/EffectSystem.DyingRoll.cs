using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

public sealed partial class EffectSystem
{
    /// <summary>The d100 of the stabilising roll. Tests replace it.</summary>
    public Func<int> StabilizeDie = () => Random.Shared.Next(1, 101);

    /// <summary>
    /// Request 743-1 (DMG, dying; tabletop rules): once a round a bleeding character has a 10% chance to stop bleeding; the point it
    /// loses otherwise is the module's bleeding effect's. Luck's "stabilize" rolls a failure again. A module that sets
    /// PRC_DEATH_BLEED_TO_STABLE_CHANCE rolls for itself.
    /// </summary>
    public void StabilizeRoll(Creature c)
    {
        if (!c.IsPC || c.IsDead || !c.IsDying || !Combat.ForkClassRules.Pnp(_world) || c.Locals.Ints.GetValueOrDefault(StableLocal) != 0) return;
        if (_world.Module.Locals.Ints.GetValueOrDefault("PRC_DEATH_BLEED_TO_STABLE_CHANCE") > 0) return;
        if (!c.Effects.Any(e => e.Type == K.HitPointChangeWhenDying && e.Floats[0] < 0)) return;
        if (StabilizeDie() > 10 && !(ForkLuckFeats.Take(_world, c, "stabilize") && StabilizeDie() <= 10)) return;
        if (Stabilize(c)) _world.Output?.SendMessage(c, "你的伤势稳定了下来。");
    }
}
