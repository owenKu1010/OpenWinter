using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Combat;

/// <summary>
/// Shield bash (tabletop rules; PHB "Two-Weapon Fighting", "Shield Bash Attacks"): while it is on, a light or heavy shield
/// in the off hand is an off-hand weapon, with the penalties of fighting with two weapons (a heavy shield a one-handed
/// weapon, a light one a light weapon). A martial bludgeoning weapon, x2; the shield's bonuses as a shield add nothing to
/// the attack. Having attacked with it, its wielder has no AC from it until its next round of attacks is over, unless it
/// has Improved Shield Bash. fork_weaponuse.2da gives the shields: Bash is a Medium wielder's die (3 light, 4 heavy;
/// one step for each size from Medium), BashLight 1 for a light weapon. Shields without a row (tower shields) can't.
/// </summary>
public static class ForkShieldBash
{
    public const string Local = "OW_SHIELD_BASH";
    public const int WieldShield = 7, FeatMartialWeapons = 45;

    /// <summary>The shield's row of fork_weaponuse.2da when it can bash, else -1.</summary>
    public static int Row(World w, int baseItem)
    {
        if (baseItem < 0) return -1;
        var t = w.Resources.TwoDA("fork_weaponuse");
        for (int i = 0; i < t.RowCount; i++)
            if (t.GetInt(i, "BaseItem", -1) == baseItem) return t.GetInt(i, "Bash", 0) > 0 ? i : -1;
        return -1;
    }

    public static bool Light(World w, int baseItem) => Row(w, baseItem) is >= 0 and var row && w.Resources.TwoDA("fork_weaponuse").GetInt(row, "BashLight", 0) == 1;

    /// <summary>
    /// Bashing is on: the creature's <see cref="Local"/> is 1 (the toggle, or a script), or it is a creature nobody plays
    /// that bashes on its own (<see cref="NpcBashes"/>). -1 keeps an NPC from it.
    /// </summary>
    public static bool On(World w, Creature c) => ForkManeuvers.Replaces(w, ForkManeuvers.Kind.ShieldBash) && (c.Locals.Ints.GetValueOrDefault(Local) > 0 || NpcBashes(w, c));

    /// <summary>Intelligence at or under this never thinks of bashing on its own.</summary>
    public const int NpcBashMind = 3;

    /// <summary>
    /// A creature nobody plays, nor follows a player, with a weapon in its main hand and Improved Shield Bash (its shield
    /// keeps its AC) or Two-Weapon Fighting (the bash is a fair off-hand attack) bashes with its shield every round,
    /// unless its <see cref="Local"/> is -1. The witless don't.
    /// </summary>
    public static bool NpcBashes(World w, Creature c)
    {
        if (c.IsPC || c.Player != null || c.Locals.Ints.GetValueOrDefault(Local) < 0 || c.Equipment.GetValueOrDefault(EquipSlot.RightHand) == null) return false;
        if (Society.AssociateService.PlayerMaster(w, c) != null || CreatureRules.AbilityScore(w, c, NwRules.AbilityInt) <= NpcBashMind) return false;
        return ForkManeuvers.Has(w, c, ForkManeuvers.Kind.ImprovedShieldBash) || CreatureRules.HasFeat(w, c, CombatK.FeatTwoWeaponFighting, ignoreUses: true);
    }

    /// <summary>Whether this item in the off hand attacks this round: bashing is on, and it is a shield that can.</summary>
    public static bool Bashing(World w, Creature c, Item? left) => left != null && On(w, c) && Row(w, left.BaseItem) >= 0;

    /// <summary>A shield's stats as a weapon; anything else as it is.</summary>
    public static WeaponStats Stats(World w, WeaponStats s)
    {
        if (s.Wield != WieldShield || Row(w, s.BaseItem) is not (>= 0 and var row)) return s;
        return s with
        {
            NumDice = 1, Die = w.Resources.TwoDA("fork_weaponuse").GetInt(row, "Bash", 3), Type = 2, CritThreat = 1, CritMult = 2,
            ProficiencyFeats = new[] { FeatMartialWeapons },
        };
    }

    /// <summary>Spikes on this shield (request 555, PHB p.116; tabletop rules only): the xSpikes switch or a fork_gear row with ShieldSpikes 1.</summary>
    public static bool Spiked(World w, Item? shield) => shield != null && !w.ClassicRules && (ForkGear.Spiked(shield) || ForkGear.ShieldSpikes(w, shield));

    /// <summary>The shield's bash stats for this very shield: spikes lift its die one step (1d3 to 1d4, 1d4 to 1d6) and make it piercing; the critical stays x2.</summary>
    public static WeaponStats Stats(World w, WeaponStats s, Item shield)
    {
        if (s.Wield != WieldShield || !Spiked(w, shield)) return s;
        int at = Array.FindIndex(Steps, x => x.Count == 1 && x.Die == s.Die);
        return s with { Die = at >= 0 && at + 1 < Steps.Length ? Steps[at + 1].Die : s.Die, Type = 1 };
    }

    static readonly (int Count, int Die)[] Steps = { (1, 1), (1, 2), (1, 3), (1, 4), (1, 6), (1, 8), (2, 6), (3, 6), (4, 6) };

    /// <summary>The dice of a Medium wielder's die for a wielder of this size.</summary>
    public static (int Count, int Die) Dice(int mediumDie, int size)
    {
        int at = Array.FindIndex(Steps, s => s.Count == 1 && s.Die == mediumDie);
        return at < 0 ? (1, mediumDie) : Steps[Math.Clamp(at + size - 3, 0, Steps.Length - 1)];
    }

    public static bool Toggle(World w, Creature c)
    {
        bool on = c.Locals.Ints.GetValueOrDefault(Local) <= 0;
        if (on) c.Locals.Ints[Local] = 1;
        else c.Locals.Ints.Remove(Local);
        c.Locals.Touch(Local);
        w.MarkChanged(c);
        ForkManeuvers.Tell(w, c, on ? "Shield bash: on" : "Shield bash: off");
        if (on && !(c.Equipment.GetValueOrDefault(EquipSlot.LeftHand) is { } left && Row(w, left.BaseItem) >= 0))
            ForkManeuvers.Tell(w, c, "Shield bash: it takes a light or heavy shield.");
        return on;
    }

    /// <summary>Its shield gives no AC: it bashed with it within the last round.</summary>
    public static bool Lowered(World w, Creature c) =>
        On(w, c) && w.Systems.OfType<CombatSystem>().FirstOrDefault() is { } combat && combat.ShieldLowered(c);
}
