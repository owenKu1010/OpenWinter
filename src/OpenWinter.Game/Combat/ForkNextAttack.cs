using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Bonuses for the next attack only (both rule sets; smite, Power Strike): an EffectAttackIncrease or
/// EffectDamageIncrease tagged (TagEffect) OW_NEXT_ATTACK counts for its bearer's next attack roll and that attack's
/// damage, and is removed once that attack is over, hit or miss. Tagged OW_NEXT_ATTACK:&lt;ObjectToString(target)&gt;
/// it counts only against that target, and is spent only by an attack on it. Request 345: a tag may end in |NOT:Good (or
/// Evil, Lawful, Chaotic, ";" between several): then it counts only against a target that is none of those, and an attack on
/// one that is neither uses it nor spends it (OW_NEXT_ATTACK|NOT:Evil, OW_NEXT_ATTACK:&lt;ObjectToString&gt;|NOT:Good).
/// Request 675: |ONLY:Evil (only against those alignments) and |RACE:24 (only against those racialtypes rows), |TYPE:Undead;Outsider (only against those creature types); energy dice are the EffectDamageIncrease's own
/// DAMAGE_BONUS_* and DAMAGE_TYPE_*.
/// </summary>
public static class ForkNextAttack
{
    public const string Tag = "OW_NEXT_ATTACK";

    public static bool Is(Effect e) => e.Tag.StartsWith(Tag, StringComparison.Ordinal);

    /// <summary>The effect counts against <paramref name="target"/>: any effect not for the next attack, or one for it on anyone or on this target.</summary>
    public static bool Fits(Effect e, GameObject? target, World? w = null)
    {
        if (!Is(e) || e.Tag.Length == Tag.Length) return true;
        string rest = e.Tag[Tag.Length..];
        int bar = rest.IndexOf('|');
        if (bar >= 0)
        {
            foreach (var cond in rest[(bar + 1)..].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (cond.StartsWith("NOT:", StringComparison.OrdinalIgnoreCase) && Excluded(cond[4..], target)) return false;
                // request 675 item 5 (smite this kind or that): only against a target of one of these alignments, or racialtypes rows
                if (cond.StartsWith("ONLY:", StringComparison.OrdinalIgnoreCase) && !Excluded(cond[5..], target)) return false;
                if (cond.StartsWith("RACE:", StringComparison.OrdinalIgnoreCase) && !OfRace(cond[5..], target)) return false;
                if (cond.StartsWith("TYPE:", StringComparison.OrdinalIgnoreCase) && !OfType(w, cond[5..], target)) return false;
            }
            rest = rest[..bar];
        }
        if (rest.Length == 0 || rest[0] != ':') return true;
        return target != null && uint.TryParse(rest.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out uint id) && id == target.Id;
    }

    /// <summary>
    /// Request 596 item 1 (psionic Hammer: "a successful melee touch attack"): a tag with the condition |TOUCH (OW_NEXT_ATTACK|TOUCH, OW_NEXT_ATTACK|TOUCH|NOT:Evil) makes
    /// the attack it is for a touch attack, which ignores armour, shield, natural armour and enhancement bonuses to AC. True when the attacker has such an effect that fits the target.
    /// </summary>
    public static bool Touches(Creature attacker, GameObject? target, World? w = null) => Says(attacker, target, "TOUCH", w);

    /// <summary>
    /// Request 606 (deadeye, decisive strike): one more damage multiplier for this attack, when the attacker has an effect tagged <see cref="DoubleTag"/>
    /// (every attack while it lasts) or a next-attack effect with |DOUBLE (that attack only). It adds to a critical's multiplier as 3.5 adds doublings (PHB p.304);
    /// precision and other extra dice are not multiplied.
    /// </summary>
    public static int DoubleDamage(Creature attacker, GameObject? target, World? w = null) =>
        Says(attacker, target, "DOUBLE", w) || attacker.Effects.Any(e => e.Tag == DoubleTag) ? 1 : 0;

    public const string DoubleTag = "OW_DOUBLE_DAMAGE";

    static bool Says(Creature attacker, GameObject? target, string word, World? w = null)
    {
        foreach (var e in attacker.Effects)
            if (Is(e) && e.Tag.IndexOf('|', Tag.Length) is var bar and >= 0 && Fits(e, target, w)
                && e.Tag[(bar + 1)..].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(c => c.Equals(word, StringComparison.OrdinalIgnoreCase)))
                return true;
        return false;
    }

    /// <summary>The target counts as one of the racialtypes.2da rows named ("24;11").</summary>
    static bool OfRace(string races, GameObject? target) =>
        target is Creature t && races.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(r => int.TryParse(r, out int race) && t.CountsAsRace(race));

    /// <summary>The target's creature type is one of those named ("Undead;Outsider").</summary>
    static bool OfType(World? w, string types, GameObject? target) =>
        w != null && target is Creature t && CreatureRules.CreatureType(w, t) is var type
        && types.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(type, StringComparer.OrdinalIgnoreCase);

    /// <summary>The target is of one of the alignments named ("Good;Lawful"): Good, Evil, Lawful, Chaotic (request 345).</summary>
    public static bool Excluded(string alignments, GameObject? target)
    {
        if (target is not Creature t) return false;
        foreach (var name in alignments.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (name.ToLowerInvariant() switch
            {
                "good" => CreatureRules.GoodEvil(t.GoodEvil) == NwRules.AlignGood,
                "evil" => CreatureRules.GoodEvil(t.GoodEvil) == NwRules.AlignEvil,
                "lawful" => CreatureRules.LawChaos(t.LawfulChaotic) == NwRules.AlignLawful,
                "chaotic" => CreatureRules.LawChaos(t.LawfulChaotic) == NwRules.AlignChaotic,
                _ => false,
            }) return true;
        return false;
    }

    /// <summary>An attack of <paramref name="attacker"/> on <paramref name="target"/> is over: its next-attack bonuses are gone.</summary>
    public static void Spend(World w, Creature attacker, GameObject? target)
    {
        if (attacker.Effects.Any(e => Is(e) && Fits(e, target, w)))
            w.System<EffectSystem>().RemoveWhere(attacker, e => Is(e) && Fits(e, target, w));
    }
}
