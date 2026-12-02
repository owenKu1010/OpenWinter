using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The negative levels a bow of the mind's own abilities lay on the archer who holds it (DMG p.225 anarchic and axiomatic,
/// XPH p.166 psibane): one for a lawful archer with anarchic arrows, one for a chaotic archer with axiomatic ones, one for a
/// psionic archer (every Soulbow is one) with psibane ones. They last while the bow is in hand and never become lost levels;
/// restoration can't end them while it is (they come back on the next scan). A bow in a null psionics field has no
/// abilities and lays none. The effect is tagged <see cref="Tag"/>, supernatural, with no save tag, so
/// <see cref="ForkNegativeLevelSystem"/> leaves it alone.
/// </summary>
public sealed class SoulbowWieldingSystem : IWorldSystem
{
    public const string Tag = "OW_SB_WIELD";
    const float ScanSeconds = 1f;

    readonly World _world;
    float _scan;

    public SoulbowWieldingSystem(World world) { _world = world; }
    public int Order => 58;

    /// <summary>Brings <paramref name="c"/>'s wielding negative levels in line with what it holds now.</summary>
    public void Sync(Creature c)
    {
        int want = c.IsDead || c.IsDestroyed ? 0 : SoulbowRules.WieldPenalty(_world, c);
        if (want > 0 && CreatureRules.IsImmune(_world, c, NwRules.ImmunityNegativeLevel, null)) want = 0;
        var have = c.Effects.FirstOrDefault(e => e.Tag == Tag && e.Type == NwRules.EffectNegativeLevel);
        if ((have?.Ints[0] ?? 0) == want) return;
        var effects = _world.System<EffectSystem>();
        if (have != null) effects.RemoveWhere(c, x => x.Tag == Tag);
        if (want <= 0) return;
        var k = EffectConstants.Of(_world);
        var e = new Effect { Type = NwRules.EffectNegativeLevel, SubType = k.Supernatural, Creator = c.Id, Tag = Tag };
        e.Ints[0] = want;
        effects.Apply(e, k.Permanent, c, 0);
    }

    public void Step(float dt)
    {
        if ((_scan -= dt) > 0) return;
        _scan = ScanSeconds;
        foreach (var o in _world.AllObjects.ToList())
            if (o is Creature c && (c.Effects.Any(e => e.Tag == Tag) || SoulbowRules.Dissipates(c.Equipment.GetValueOrDefault(EquipSlot.RightHand))))
                Sync(c);
    }
}
