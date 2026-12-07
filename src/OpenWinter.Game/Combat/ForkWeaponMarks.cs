using System.Text.RegularExpressions;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Marks a script puts on a weapon (requests 563 items 6 and 7, 564 item 9; tabletop rules only):
/// <list type="bullet">
/// <item>item int <see cref="MagicLocal"/> ≠ 0: the weapon counts as a magic weapon against damage reduction (a summoned weapon, which the book treats as a magic weapon) without the item having any enhancement;</item>
/// <item>item int <see cref="PsionicLocal"/> ≠ 0: the weapon counts as a psionic one (<see cref="Rules.BlowTraits.Psionic"/>; a reduction "10/psionic" is overcome by it);</item>
/// <item>item string <see cref="ExtraNonlethalLocal"/> such as "1d6": every hit with the weapon also deals that much nonlethal damage (a creature's natural weapon: put it
/// on the creature's local string instead; the item's wins). It adds to the target's nonlethal damage and is not lessened by damage reduction.</item>
/// </list>
/// </summary>
public static class ForkWeaponMarks
{
    /// <summary>Item int: percent of the weapon's own rolled dice (not Strength, enhancement or extra damage) a hit heals its wielder by (a vampiric blade: 50).</summary>
    /// <summary>Item int on ammunition: loosed, its damage is force (magical) instead of piercing (request 565 item 4, Ethereal Volley, CPsi).</summary>
    public const string ForceAmmoLocal = "OW_FORCE_AMMO";
    public const string VampiricLocal = "OW_VAMPIRIC";
    /// <summary>Item int: the weapon deals only this physical type whatever it is made to deal (1 bludgeoning, 2 piercing, 3 slashing; Blackstone Hammer, request 597 item 19).</summary>
    public const string DamageTypeLocal = "OW_DAMAGE_TYPE";

    /// <summary>The physical damage type the weapon is made to deal by <see cref="DamageTypeLocal"/>, or 0 for none (tabletop rules only).</summary>
    public static int ForcedPhysicalType(World w, Item? weapon) =>
        weapon != null && ForkClassRules.Pnp(w) ? weapon.Locals.Ints.GetValueOrDefault(DamageTypeLocal) switch { 1 => CombatK.DamageBludgeoning, 2 => CombatK.DamagePiercing, 3 => CombatK.DamageSlashing, _ => 0 } : 0;
    public const string MagicLocal = "OW_MAGIC_WEAPON", PsionicLocal = "OW_PSIONIC_WEAPON", ExtraNonlethalLocal = "OW_EXTRA_NONLETHAL";

    /// <summary>
    /// Request 617 (Swift and Deadly): a creature with the local int <see cref="SwiftDeadlyLocal"/> ≠ 0 that hits the same target with its main-hand and its off-hand weapon in one round
    /// may take a 5-foot step as a swift action (<see cref="FiveFootStep.GrantSwift"/>), once a round. Tabletop rules only. Called after every attack is resolved.
    /// </summary>
    public const string SwiftDeadlyLocal = "OW_SWIFT_DEADLY";
    const string DeadlyRoundLocal = "OW_DEADLY_ROUND", DeadlyMainLocal = "OW_DEADLY_MAIN", DeadlyOffLocal = "OW_DEADLY_OFF";

    public static void SwiftAndDeadly(World w, Creature att, AttackContext a, bool hit)
    {
        if (!hit || a.Ranged || a.Weapon == null || a.Target == null || att.Locals.Ints.GetValueOrDefault(SwiftDeadlyLocal) == 0 || !ForkClassRules.Pnp(w)) return;
        var ints = att.Locals.Ints;
        int round = (int)(w.Time / 6.0);
        if (ints.GetValueOrDefault(DeadlyRoundLocal, -1) != round) { ints[DeadlyRoundLocal] = round; ints.Remove(DeadlyMainLocal); ints.Remove(DeadlyOffLocal); }
        int target = unchecked((int)a.Target.Id);
        ints[a.OffHand ? DeadlyOffLocal : DeadlyMainLocal] = target;
        if (ints.GetValueOrDefault(DeadlyMainLocal, 0) == target && ints.GetValueOrDefault(DeadlyOffLocal, 0) == target)
        {
            ints.Remove(DeadlyMainLocal); ints.Remove(DeadlyOffLocal);
            FiveFootStep.GrantSwift(w, att);
        }
    }

    static readonly Regex Dice = new(@"^\s*(\d+)\s*d\s*(\d+)\s*([+-]\s*\d+)?\s*$", RegexOptions.IgnoreCase);

    /// <summary>A roll such as 1d6 or 2d4+1; 0 for text that is not one.</summary>
    public static int Roll(string text, IDice dice)
    {
        if (Dice.Match(text) is not { Success: true } m) return int.TryParse(text, out int flat) ? Math.Max(0, flat) : 0;
        int total = m.Groups[3].Success ? int.Parse(m.Groups[3].Value.Replace(" ", "")) : 0;
        for (int i = 0; i < Math.Min(100, int.Parse(m.Groups[1].Value)); i++) total += dice.Roll(Math.Max(1, int.Parse(m.Groups[2].Value)));
        return Math.Max(0, total);
    }

    public static bool Magic(Item? weapon) => weapon != null && weapon.Locals.Ints.GetValueOrDefault(MagicLocal) != 0;
    public static bool Psionic(Item? weapon) => weapon != null && weapon.Locals.Ints.GetValueOrDefault(PsionicLocal) != 0;

    /// <summary>
    /// A vampiric weapon (request 563 item 5; XPH vampiric blade): a hit that deals damage heals the wielder by <see cref="VampiricLocal"/> percent of the weapon's own
    /// dice, once for the blow. Nothing for a blow that kills, one that is nonlethal, or one that hurt nothing. Tabletop rules only.
    /// </summary>
    public static void Vampiric(World w, AttackContext a, AttackOutcome o)
    {
        if (a.Weapon == null || o.Dealt <= 0 || o.Killed || o.Damage == null || !ForkClassRules.Pnp(w)) return;
        int percent = a.Weapon.Locals.Ints.GetValueOrDefault(VampiricLocal);
        if (percent <= 0 || CombatSystem.NonlethalWeapon(w, a) || a.Attacker.IsDead) return;
        int heal = Math.Min(o.Dealt, o.Damage.WeaponRoll) * percent / 100;
        if (heal > 0) Rules.HitPoints.Heal(w, a.Attacker, heal);
    }

    /// <summary>The extra nonlethal damage a hit deals, rolled (0: none).</summary>
    public static int ExtraNonlethal(World w, AttackContext a)
    {
        if (!ForkClassRules.Pnp(w)) return 0;
        string? text = null;
        if (a.Weapon != null && a.Weapon.Locals.Strings.TryGetValue(ExtraNonlethalLocal, out var own)) text = own;
        else if ((a.CreatureWeapon || a.Weapon == null) && a.Attacker.Locals.Strings.TryGetValue(ExtraNonlethalLocal, out var mine)) text = mine;
        return string.IsNullOrWhiteSpace(text) ? 0 : Roll(text, a.Dice);
    }
}
