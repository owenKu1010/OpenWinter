using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The net (a fork addition; baseitems label "zh_net", a thrown weapon that does no damage): a hit entangles the target, who
/// frees itself with Escape Artist against <see cref="EscapeDc"/> (the entangle effect carries the DC; see SkillSystem.EscapeBonds).
/// Tabletop: Large or smaller targets only (not larger than one size above the thrower); the net is thrown at up to 10 ft.
/// The fork lets the net rot after <see cref="HoldSeconds"/> (ten rounds) since nothing else makes a monster work free.
/// </summary>
public static class NetWeapon
{
    public const string Label = "zh_net", Tag = "OW_NET";
    public const int EscapeDc = 20;
    public const float HoldSeconds = 60f;

    public static bool IsNet(World w, int baseItem) =>
        baseItem >= 0 && w.Resources.TwoDA("baseitems").Get(baseItem, "label").Equals(Label, StringComparison.OrdinalIgnoreCase);

    /// <summary>Entangles the target of a net that hit. False when the target is too big, immune or already netted.</summary>
    public static bool Entangle(World w, Creature thrower, Creature target)
    {
        if (target.IsDead || target.Effects.Any(e => e.Tag == Tag)) return false;
        if (CreatureRules.CreatureSize(w, target) > CreatureRules.CreatureSize(w, thrower) + 1) return false;
        if (CreatureRules.IsImmune(w, target, NwRules.ImmunityEntangle, thrower)) return false;
        var k = EffectConstants.Of(w);
        w.System<EffectSystem>().Apply(new Effect { Type = NwRules.EffectEntangle, SubType = k.Extraordinary, Tag = Tag, Creator = thrower.Id, Ints = new[] { EscapeDc } },
            k.Temporary, target, HoldSeconds);
        w.Output?.SendMessage(target, "You are caught in the net!");
        return true;
    }
}
