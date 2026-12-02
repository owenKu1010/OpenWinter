using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Bonuses for the next attack only (both rule sets; smite, Power Strike): an EffectAttackIncrease or
/// EffectDamageIncrease tagged (TagEffect) OW_NEXT_ATTACK counts for its bearer's next attack roll and that attack's
/// damage, and is removed once that attack is over, hit or miss. Tagged OW_NEXT_ATTACK:&lt;ObjectToString(target)&gt;
/// it counts only against that target, and is spent only by an attack on it.
/// </summary>
public static class ForkNextAttack
{
    public const string Tag = "OW_NEXT_ATTACK";

    public static bool Is(Effect e) => e.Tag.StartsWith(Tag, StringComparison.Ordinal);

    /// <summary>The effect counts against <paramref name="target"/>: any effect not for the next attack, or one for it on anyone or on this target.</summary>
    public static bool Fits(Effect e, GameObject? target)
    {
        if (!Is(e) || e.Tag.Length == Tag.Length) return true;
        if (e.Tag[Tag.Length] != ':') return true;
        return target != null && uint.TryParse(e.Tag.AsSpan(Tag.Length + 1), System.Globalization.NumberStyles.HexNumber, null, out uint id) && id == target.Id;
    }

    /// <summary>An attack of <paramref name="attacker"/> on <paramref name="target"/> is over: its next-attack bonuses are gone.</summary>
    public static void Spend(World w, Creature attacker, GameObject? target)
    {
        if (attacker.Effects.Any(e => Is(e) && Fits(e, target)))
            w.System<EffectSystem>().RemoveWhere(attacker, e => Is(e) && Fits(e, target));
    }
}
