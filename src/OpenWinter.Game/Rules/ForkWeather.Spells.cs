using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What spells do to the weather's harm. A heal or hydrate spell (Sandstorm p.117) that lands on a dehydrated creature ends
/// the dehydration at once, as OW_REHYDRATE does (spells.2da Label Heal, Mass_Heal or one ending so, Spontaneous_Heal, or
/// holding Hydrat; <see cref="RehydrateLabels"/>). Snow blindness is blindness: the creature loses its Dexterity bonus to AC
/// (<see cref="ForkDeniedDex"/>).
/// </summary>
public sealed partial class ForkWeatherSystem
{
    /// <summary>Tests on a spells.2da Label: whether the spell ends dehydration.</summary>
    public static readonly List<Func<string, bool>> RehydrateLabels =
    [
        l => l.Equals("Heal", StringComparison.OrdinalIgnoreCase) || l.EndsWith("Mass_Heal", StringComparison.OrdinalIgnoreCase),
        l => l.Equals("Spontaneous_Heal", StringComparison.OrdinalIgnoreCase),
        l => l.Contains("Hydrat", StringComparison.OrdinalIgnoreCase),
    ];

    bool _hooked;

    static ForkWeatherSystem() =>
        ForkDeniedDex.Hooks.Add((_, c) => c.Effects.Any(e => e.Tag == SnowBlindTag));

    /// <summary>Listens for spells landing, once the spell system is there.</summary>
    void Hook()
    {
        if (_hooked || !_world.Systems.OfType<SpellSystem>().Any()) return;
        _hooked = true;
        _world.System<SpellSystem>().SpellLanded += (target, _, spell, _) => Landed(target, spell);
    }

    /// <summary>A spell has landed on something: a heal or hydrate spell rehydrates a dehydrated creature.</summary>
    public void Landed(GameObject target, int spell)
    {
        if (target is not Creature c || c.IsDead || !_world.Pnp(PnpRule.HungerAndThirst) || !Dehydrated(c) || spell < 0) return;
        string label = _world.Resources.TwoDA("spells").Get(spell, "Label");
        if (string.IsNullOrEmpty(label) || !RehydrateLabels.Any(t => t(label))) return;
        c.Locals.Ints[RehydrateLocal] = 1;
        c.Locals.Touch(RehydrateLocal);
    }
}
